using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.HttpFile;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Tests.Importers;

public class HttpFileTests
{
    private const string Sample = """
        @baseUrl = https://api.test
        @token = abc

        ### Get user
        GET {{baseUrl}}/users/1 HTTP/1.1
        Accept: application/json

        ###
        # @name createUser
        POST {{baseUrl}}/users
        Content-Type: application/json
        Authorization: Bearer {{token}}

        {
          "name": "A",

          "age": 3
        }

        ###
        // comment
        POST {{baseUrl}}/login
            ?debug=1
            &v=2
        Content-Type: application/x-www-form-urlencoded

        user=a%20b&pass=1

        ###
        {{baseUrl}}/health
        """;

    private readonly HttpFileImporter _importer = new();

    [Fact]
    public void Read_Requests()
    {
        Assert.True(_importer.CanRead(Sample));
        ImportedCollection c = _importer.Read(Sample, "api");
        Assert.Equal("https://api.test", c.Root.Settings.Variables["baseUrl"]);
        Assert.Equal("abc", c.Root.Settings.Variables["token"]);
        Assert.Equal(4, c.Root.Requests.Count);

        HttpRequestItem get = c.Root.Requests[0];
        Assert.Equal("Get user", get.Name);
        Assert.Equal("GET", get.Method);
        Assert.Equal("{{baseUrl}}/users/1", get.Url);
        Assert.Equal("application/json", get.Headers["Accept"]);
        Assert.Equal(BodyType.None, get.Body.Type);

        HttpRequestItem create = c.Root.Requests[1];
        Assert.Equal("createUser", create.Name);
        Assert.Equal(BodyType.Json, create.Body.Type);
        Assert.Equal("{\n  \"name\": \"A\",\n\n  \"age\": 3\n}", create.Body.Content);
        Assert.Equal("Bearer {{token}}", create.Headers["Authorization"]);

        HttpRequestItem login = c.Root.Requests[2];
        Assert.Equal("{{baseUrl}}/login?debug=1&v=2", login.Url);
        Assert.Equal(BodyType.FormUrlEncoded, login.Body.Type);
        Assert.Equal("user=a b\npass=1", login.Body.Content);

        HttpRequestItem health = c.Root.Requests[3];
        Assert.Equal("GET", health.Method);
        Assert.Equal("{{baseUrl}}/health", health.Url);
    }

    [Fact]
    public void TrailingCommentsBeforeSeparator_AreNotPartOfBody()
    {
        const string http = "### Create\nPOST https://x.test/a\nContent-Type: application/json\n\n{\"a\": 1}\n\n# note for next request\n// another note\n\n### Next\nGET https://x.test/b\n";
        ImportedCollection c = _importer.Read(http, "api");

        Assert.Equal("{\"a\": 1}", c.Root.Requests[0].Body.Content);
        Assert.Equal(2, c.Root.Requests.Count);
    }

    [Fact]
    public void CanRead_RejectsOtherFormats()
    {
        Assert.False(_importer.CanRead("curl https://x"));
        Assert.False(_importer.CanRead("{\"a\":1}"));
        Assert.False(_importer.CanRead("openapi: 3.0.0"));
    }

    [Fact]
    public void Export_ThenImport_RoundTrip()
    {
        ImportedCollection c = ImportedCollection.Create("API");
        c.Root.Settings.Variables["baseUrl"] = "https://x.test";
        c.Root.Settings.Auth = new AuthSettings { Type = AuthType.Basic, Username = "{{u}}", Password = "p" };
        ImportedFolder sub = new() { Name = "Items" };
        sub.Settings.Headers["X-F"] = "1";
        sub.Requests.Add(new HttpRequestItem
        {
            Name = "Create",
            Method = "POST",
            Url = "{{baseUrl}}/items",
            Body = new RequestBody { Type = BodyType.Json, Content = "{\n  \"a\": 1\n}" },
        });
        sub.Requests.Add(new HttpRequestItem { Name = "List", Url = "{{baseUrl}}/items", Auth = new AuthSettings { Type = AuthType.None } });
        c.Root.Folders.Add(sub);

        string text = new HttpFileExporter().Write(c);
        Assert.StartsWith("@baseUrl = https://x.test\n", text);
        Assert.Contains("### Items / Create\n", text);

        ImportedCollection back = _importer.Read(text);
        Assert.Equal("https://x.test", back.Root.Settings.Variables["baseUrl"]);
        Assert.Equal(2, back.Root.Requests.Count);
        HttpRequestItem create = back.Root.Requests[0];
        Assert.Equal("Items / Create", create.Name);
        Assert.Equal("Basic {{u}}:p", create.Headers["Authorization"]);
        Assert.Equal("1", create.Headers["X-F"]);
        Assert.Equal(BodyType.Json, create.Body.Type);
        Assert.Equal("{\n  \"a\": 1\n}", create.Body.Content);
        Assert.False(back.Root.Requests[1].Headers.ContainsKey("Authorization"));
    }

    [Fact]
    public void Registry_DetectsHttpFile() => Assert.Equal("http", new ImportFormatRegistry().Detect(Sample)?.FormatId);
}
