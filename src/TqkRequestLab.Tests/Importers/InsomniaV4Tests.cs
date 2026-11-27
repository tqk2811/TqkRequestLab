using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Insomnia;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Tests.Importers;

public class InsomniaV4Tests
{
    private const string Sample = """
        {
          "_type": "export",
          "__export_format": 4,
          "__export_source": "insomnia.desktop.app:v2023.5.8",
          "resources": [
            { "_id": "req_2", "_type": "request", "parentId": "fld_1", "name": "Create user", "method": "POST",
              "url": "{{ _.baseUrl }}/users", "metaSortKey": -5,
              "body": { "mimeType": "application/json", "text": "{\"name\":\"{{ _.userName }}\"}" },
              "headers": [ { "name": "Content-Type", "value": "application/json" }, { "name": "X-Off", "value": "1", "disabled": true } ],
              "authentication": { "type": "none" } },
            { "_id": "wrk_1", "_type": "workspace", "parentId": null, "name": "Users API" },
            { "_id": "env_base", "_type": "environment", "parentId": "wrk_1", "name": "Base Environment", "data": { "baseUrl": "https://u.test" } },
            { "_id": "env_dev", "_type": "environment", "parentId": "env_base", "name": "Dev", "data": { "token": "dev-token", "port": 8080 } },
            { "_id": "fld_1", "_type": "request_group", "parentId": "wrk_1", "name": "Users", "metaSortKey": 1,
              "environment": { "userName": "A" },
              "authentication": { "type": "bearer", "token": "{{ _.token }}" } },
            { "_id": "req_1", "_type": "request", "parentId": "fld_1", "name": "List users", "method": "GET",
              "url": "{{baseUrl}}/users", "metaSortKey": -10,
              "parameters": [ { "name": "page", "value": "1" }, { "name": "x", "value": "2", "disabled": true } ],
              "body": {}, "headers": [], "authentication": {} },
            { "_id": "req_3", "_type": "request", "parentId": "wrk_1", "name": "Login", "method": "POST", "url": "https://u.test/login",
              "body": { "mimeType": "application/x-www-form-urlencoded", "params": [ { "name": "user", "value": "a" } ] },
              "authentication": { "type": "apikey", "key": "X-Key", "value": "k", "addTo": "queryParams" } },
            { "_id": "greq_1", "_type": "grpc_request", "parentId": "wrk_1", "name": "Grpc" }
          ]
        }
        """;

    private readonly InsomniaV4Importer _importer = new();

    [Fact]
    public void Read_Export()
    {
        Assert.True(_importer.CanRead(Sample));
        ImportedCollection c = _importer.Read(Sample);
        Assert.Equal("Users API", c.Name);
        Assert.Equal("https://u.test", c.Root.Settings.Variables["baseUrl"]);
        EnvironmentSettings dev = Assert.Single(c.Environments);
        Assert.Equal("Dev", dev.Name);
        Assert.Equal("8080", dev.Variables["port"]);

        ImportedFolder users = Assert.Single(c.Root.Folders);
        Assert.Equal("A", users.Settings.Variables["userName"]);
        Assert.Equal(AuthType.Bearer, users.Settings.Auth.Type);
        Assert.Equal("{{token}}", users.Settings.Auth.Token);
        Assert.Equal(["List users", "Create user"], users.Requests.Select(r => r.Name));

        HttpRequestItem list = users.Requests[0];
        Assert.Equal("{{baseUrl}}/users?page=1", list.Url);
        Assert.Equal(AuthType.Inherit, list.Auth.Type);
        Assert.Equal(BodyType.None, list.Body.Type);

        HttpRequestItem create = users.Requests[1];
        Assert.Equal(AuthType.None, create.Auth.Type);
        Assert.Equal("{\"name\":\"{{userName}}\"}", create.Body.Content);
        Assert.Equal(["Content-Type"], create.Headers.Keys);

        HttpRequestItem login = Assert.Single(c.Root.Requests);
        Assert.Equal(BodyType.FormUrlEncoded, login.Body.Type);
        Assert.Equal("user=a", login.Body.Content);
        Assert.Equal(ApiKeyLocation.Query, login.Auth.In);
        Assert.Contains(c.Warnings, w => w.Contains("grpc_request"));
    }

    [Fact]
    public void Export_ThenImport_RoundTrip()
    {
        ImportedCollection original = _importer.Read(Sample);
        original.Root.Settings.Headers["X-Root"] = "r";
        string json = new InsomniaV4Exporter().Write(original);
        Assert.Contains("{{ _.baseUrl }}", json);
        Assert.True(_importer.CanRead(json));

        ImportedCollection back = _importer.Read(json);
        Assert.Equal(original.Name, back.Name);
        Assert.Equal(original.Root.Settings.Variables, back.Root.Settings.Variables);
        Assert.Equal(original.Environments.Single().Variables, back.Environments.Single().Variables);

        // Header cấp gốc làm exporter bọc thêm một folder cùng tên.
        ImportedFolder wrapper = Assert.Single(back.Root.Folders);
        Assert.Equal("r", wrapper.Settings.Headers["X-Root"]);
        List<HttpRequestItem> a = original.Root.EnumerateRequests().ToList();
        List<HttpRequestItem> b = wrapper.EnumerateRequests().ToList();
        Assert.Equal(a.Select(x => (x.Name, x.Method, x.Url, x.Body.Type, x.Body.Content, x.Auth.Type)),
            b.Select(x => (x.Name, x.Method, x.Url, x.Body.Type, x.Body.Content, x.Auth.Type)));
    }

    [Fact]
    public void Registry_DetectsInsomniaV4() => Assert.Equal("insomnia4", new ImportFormatRegistry().Detect(Sample)?.FormatId);
}
