using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Importers.Postman;

namespace TqkRequestLab.Tests.Importers;

public class PostmanTests
{
    private const string Sample = """
        {
          "info": {
            "_postman_id": "1",
            "name": "Shop API",
            "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json"
          },
          "auth": { "type": "bearer", "bearer": [ { "key": "token", "value": "{{token}}", "type": "string" } ] },
          "variable": [ { "key": "baseUrl", "value": "https://shop.test" } ],
          "item": [
            {
              "name": "Products",
              "item": [
                {
                  "name": "List products",
                  "request": {
                    "method": "GET",
                    "header": [
                      { "key": "Accept", "value": "application/json" },
                      { "key": "X-Off", "value": "1", "disabled": true }
                    ],
                    "url": { "raw": "{{baseUrl}}/products?page=1", "host": ["{{baseUrl}}"], "path": ["products"] }
                  }
                },
                {
                  "name": "Create product",
                  "event": [ { "listen": "test", "script": { "exec": ["pm.test()"] } } ],
                  "request": {
                    "auth": { "type": "noauth" },
                    "method": "POST",
                    "header": [],
                    "body": { "mode": "raw", "raw": "{\"name\":\"A\"}", "options": { "raw": { "language": "json" } } },
                    "url": "{{baseUrl}}/products"
                  }
                }
              ]
            },
            {
              "name": "Login",
              "request": {
                "method": "post",
                "auth": { "type": "basic", "basic": [ { "key": "username", "value": "u" }, { "key": "password", "value": "p" } ] },
                "body": { "mode": "urlencoded", "urlencoded": [ { "key": "a", "value": "1" }, { "key": "b", "value": "x y", "disabled": true } ] },
                "url": { "protocol": "https", "host": ["auth", "test"], "path": ["login"], "query": [ { "key": "v", "value": "2" } ] }
              }
            },
            {
              "name": "Key",
              "request": {
                "method": "GET",
                "auth": { "type": "apikey", "apikey": [ { "key": "key", "value": "X-Key" }, { "key": "value", "value": "k" }, { "key": "in", "value": "query" } ] },
                "url": "https://k.test"
              }
            }
          ]
        }
        """;

    private readonly PostmanImporter _importer = new();

    [Fact]
    public void Read_Collection()
    {
        Assert.True(_importer.CanRead(Sample));
        ImportedCollection c = _importer.Read(Sample);

        Assert.Equal("Shop API", c.Name);
        Assert.Equal(AuthType.Bearer, c.Root.Settings.Auth.Type);
        Assert.Equal("{{token}}", c.Root.Settings.Auth.Token);
        Assert.Equal("https://shop.test", c.Root.Settings.Variables["baseUrl"]);

        ImportedFolder products = Assert.Single(c.Root.Folders);
        HttpRequestItem list = products.Requests[0];
        Assert.Equal("{{baseUrl}}/products?page=1", list.Url);
        Assert.Equal(AuthType.Inherit, list.Auth.Type);
        Assert.Equal(["Accept"], list.Headers.Keys);

        HttpRequestItem create = products.Requests[1];
        Assert.Equal(AuthType.None, create.Auth.Type);
        Assert.Equal(BodyType.Json, create.Body.Type);
        Assert.Equal("{\"name\":\"A\"}", create.Body.Content);
        Assert.Contains(c.Warnings, w => w.Contains("Create product"));

        HttpRequestItem login = c.Root.Requests[0];
        Assert.Equal("POST", login.Method);
        Assert.Equal("https://auth.test/login?v=2", login.Url);
        Assert.Equal(BodyType.FormUrlEncoded, login.Body.Type);
        Assert.Equal("a=1", login.Body.Content);
        Assert.Equal("u", login.Auth.Username);

        HttpRequestItem key = c.Root.Requests[1];
        Assert.Equal(AuthType.ApiKey, key.Auth.Type);
        Assert.Equal(ApiKeyLocation.Query, key.Auth.In);
        Assert.Equal("X-Key", key.Auth.Key);
    }

    [Fact]
    public void Read_Environment()
    {
        const string env = """
            { "name": "Staging", "values": [ { "key": "baseUrl", "value": "https://stg", "enabled": true }, { "key": "off", "value": "1", "enabled": false } ],
              "_postman_variable_scope": "environment" }
            """;
        Assert.True(_importer.CanRead(env));
        ImportedCollection c = _importer.Read(env);
        EnvironmentSettings e = Assert.Single(c.Environments);
        Assert.Equal("Staging", e.Name);
        Assert.Equal(["baseUrl"], e.Variables.Keys);
    }

    [Fact]
    public void CanRead_RejectsOtherJson()
    {
        Assert.False(_importer.CanRead("{\"log\":{}}"));
        Assert.False(_importer.CanRead("not json"));
    }

    [Fact]
    public void Export_ThenImport_RoundTrip()
    {
        ImportedCollection original = _importer.Read(Sample);
        original.Root.Folders[0].Settings.Headers["X-Folder"] = "f";
        string json = new PostmanExporter().Write(original);
        Assert.Contains(PostmanExporter.SchemaUrl, json);

        ImportedCollection back = _importer.Read(json);
        Assert.Equal(original.Name, back.Name);
        Assert.Equal(original.Root.Settings.Variables, back.Root.Settings.Variables);
        Assert.Equal(AuthType.Bearer, back.Root.Settings.Auth.Type);

        List<HttpRequestItem> a = original.Root.EnumerateRequests().ToList();
        List<HttpRequestItem> b = back.Root.EnumerateRequests().ToList();
        Assert.Equal(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i].Name, b[i].Name);
            Assert.Equal(a[i].Method, b[i].Method);
            Assert.Equal(a[i].Url, b[i].Url);
            Assert.Equal(a[i].Body.Type, b[i].Body.Type);
            Assert.Equal(a[i].Body.Content, b[i].Body.Content);
            Assert.Equal(a[i].Auth.Type, b[i].Auth.Type);
        }
        // Header folder được gộp vào request vì Postman không có header cấp folder.
        Assert.Equal("f", back.Root.Folders[0].Requests[0].Headers["X-Folder"]);
    }

    [Fact]
    public void Registry_DetectsPostman() => Assert.Equal("postman", new ImportFormatRegistry().Detect(Sample)?.FormatId);
}
