using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Insomnia;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Tests.Importers;

public class InsomniaV5Tests
{
    private const string Sample = """
        type: collection.insomnia.rest/5.0
        name: Orders API
        meta:
          id: wrk_1
          created: 1700000000000
        collection:
          - name: Orders
            meta:
              id: fld_1
              sortKey: -1
            environment:
              shop: main
            headers:
              - name: X-Shop
                value: "{{ _.shop }}"
            authentication:
              type: basic
              username: "{{ _.user }}"
              password: secret
            children:
              - url: "{{ _.baseUrl }}/orders"
                name: List orders
                meta:
                  id: req_1
                method: GET
                parameters:
                  - name: status
                    value: open
                  - name: skip
                    value: "1"
                    disabled: true
                headers:
                  - name: Accept
                    value: application/json
                authentication: {}
              - url: "{{ _.baseUrl }}/orders"
                name: Create order
                method: POST
                body:
                  mimeType: application/json
                  text: |-
                    {
                      "item": "{{ _.item }}"
                    }
                authentication:
                  type: bearer
                  token: abc
          - url: https://o.test/ping
            name: Ping
            method: HEAD
        environments:
          name: Base Environment
          data:
            baseUrl: https://o.test
          subEnvironments:
            - name: Prod
              data:
                baseUrl: https://prod.o.test
                retries: 3
        """;

    private readonly InsomniaV5Importer _importer = new();

    [Fact]
    public void Read_Collection()
    {
        Assert.True(_importer.CanRead(Sample));
        ImportedCollection c = _importer.Read(Sample);
        Assert.Equal("Orders API", c.Name);
        Assert.Equal("https://o.test", c.Root.Settings.Variables["baseUrl"]);
        EnvironmentSettings prod = Assert.Single(c.Environments);
        Assert.Equal("Prod", prod.Name);
        Assert.Equal("3", prod.Variables["retries"]);

        ImportedFolder orders = Assert.Single(c.Root.Folders);
        Assert.Equal("main", orders.Settings.Variables["shop"]);
        Assert.Equal("{{shop}}", orders.Settings.Headers["X-Shop"]);
        Assert.Equal(AuthType.Basic, orders.Settings.Auth.Type);
        Assert.Equal("{{user}}", orders.Settings.Auth.Username);

        HttpRequestItem list = orders.Requests[0];
        Assert.Equal("{{baseUrl}}/orders?status=open", list.Url);
        Assert.Equal(AuthType.Inherit, list.Auth.Type);

        HttpRequestItem create = orders.Requests[1];
        Assert.Equal(BodyType.Json, create.Body.Type);
        Assert.Equal("{\n  \"item\": \"{{item}}\"\n}", create.Body.Content!.Replace("\r\n", "\n"));
        Assert.Equal("abc", create.Auth.Token);

        Assert.Equal("HEAD", Assert.Single(c.Root.Requests).Method);
    }

    [Fact]
    public void CanRead_RejectsOthers()
    {
        Assert.False(_importer.CanRead("openapi: 3.1.0\ninfo: {}"));
        Assert.False(_importer.CanRead("type: spec.insomnia.rest/5.0"));
    }

    [Fact]
    public void Export_ThenImport_RoundTrip()
    {
        ImportedCollection original = _importer.Read(Sample);
        string yaml = new InsomniaV5Exporter().Write(original);
        Assert.True(_importer.CanRead(yaml));
        Assert.Contains("{{ _.baseUrl }}", yaml);

        ImportedCollection back = _importer.Read(yaml);
        Assert.Equal(original.Name, back.Name);
        Assert.Equal(original.Root.Settings.Variables, back.Root.Settings.Variables);
        Assert.Equal(original.Environments.Single().Variables, back.Environments.Single().Variables);
        Assert.Equal("main", back.Root.Folders[0].Settings.Variables["shop"]);
        Assert.Equal(original.Root.EnumerateRequests().Select(x => (x.Name, x.Method, x.Url, x.Body.Type, x.Body.Content, x.Auth.Type)),
            back.Root.EnumerateRequests().Select(x => (x.Name, x.Method, x.Url, x.Body.Type, x.Body.Content, x.Auth.Type)));
    }

    [Fact]
    public void DuplicateYamlKeys_ThrowImportException_NotArgumentException()
    {
        // Hai khoá phức hợp khác nhau trong YAML nhưng cùng chuỗi khi đổi sang khoá JSON.
        const string yaml = "type: collection.insomnia.rest/5.0\n? [a]\n: 1\n? [b]\n: 2\n";
        Assert.Throws<ImportException>(() => YamlJsonConverter.Parse(yaml));
        Assert.Throws<ImportException>(() => new InsomniaV5Importer().Read(yaml));
    }

    [Fact]
    public void Registry_DetectsInsomniaV5() => Assert.Equal("insomnia5", new ImportFormatRegistry().Detect(Sample)?.FormatId);
}
