using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Har;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Tests.Importers;

public class HarTests
{
    private const string Sample = """
        {
          "log": {
            "version": "1.2",
            "creator": { "name": "WebInspector", "version": "537.36" },
            "entries": [
              {
                "startedDateTime": "2026-01-01T00:00:00.000Z",
                "request": {
                  "method": "GET",
                  "url": "https://api.test/items?limit=5",
                  "httpVersion": "h2",
                  "headers": [
                    { "name": ":authority", "value": "api.test" },
                    { "name": "accept", "value": "application/json" },
                    { "name": "content-length", "value": "0" }
                  ],
                  "queryString": [ { "name": "limit", "value": "5" } ]
                },
                "response": { "status": 200 }
              },
              {
                "request": {
                  "method": "POST",
                  "url": "https://api.test/items",
                  "headers": [ { "name": "Content-Type", "value": "application/json" } ],
                  "postData": { "mimeType": "application/json", "text": "{\"a\":1}" }
                }
              },
              {
                "request": {
                  "method": "POST",
                  "url": "https://api.test/form",
                  "headers": [],
                  "postData": { "mimeType": "application/x-www-form-urlencoded", "params": [ { "name": "q", "value": "a b" } ] }
                }
              }
            ]
          }
        }
        """;

    private readonly HarImporter _importer = new();

    [Fact]
    public void Read_Entries()
    {
        Assert.True(_importer.CanRead(Sample));
        ImportedCollection c = _importer.Read(Sample, "capture");
        Assert.Equal("capture", c.Name);
        Assert.Equal(3, c.Root.Requests.Count);

        HttpRequestItem get = c.Root.Requests[0];
        Assert.Equal("GET /items", get.Name);
        Assert.Equal("https://api.test/items?limit=5", get.Url);
        Assert.Equal(["accept"], get.Headers.Keys);

        HttpRequestItem post = c.Root.Requests[1];
        Assert.Equal(BodyType.Json, post.Body.Type);
        Assert.Equal("{\"a\":1}", post.Body.Content);

        HttpRequestItem form = c.Root.Requests[2];
        Assert.Equal(BodyType.FormUrlEncoded, form.Body.Type);
        Assert.Equal("q=a b", form.Body.Content);
    }

    [Fact]
    public void Export_FlattensInheritance_AndRoundTrips()
    {
        ImportedCollection c = ImportedCollection.Create("API");
        c.Root.Settings.Headers["X-Root"] = "r";
        c.Root.Settings.Auth = new AuthSettings { Type = AuthType.Bearer, Token = "tok" };
        ImportedFolder sub = new() { Name = "Sub" };
        sub.Requests.Add(new HttpRequestItem
        {
            Name = "Send form",
            Method = "POST",
            Url = "https://x.test/f?a=1",
            Body = new RequestBody { Type = BodyType.FormUrlEncoded, Content = "k=v w" },
        });
        c.Root.Folders.Add(sub);

        string har = new HarExporter().Write(c);
        Assert.True(_importer.CanRead(har));
        ImportedCollection read = _importer.Read(har);
        HttpRequestItem back = Assert.Single(read.Root.Requests);
        Assert.Equal("Send form", back.Name);
        Assert.Equal("POST", back.Method);
        Assert.Equal("https://x.test/f?a=1", back.Url);
        Assert.Equal("r", back.Headers["X-Root"]);
        // Header nhạy cảm tách sang secret khi nhập.
        Assert.Equal("{{authorization}}", back.Headers["Authorization"]);
        Assert.Equal("Bearer tok", read.Secrets["authorization"]);
        Assert.Equal(BodyType.FormUrlEncoded, back.Body.Type);
        Assert.Equal("k=v w", back.Body.Content);
    }

    [Fact]
    public void Har_FormBody_DropsOriginalContentTypeHeader()
    {
        const string har = """
            { "log": { "version": "1.2", "creator": { "name": "x" }, "entries": [
              { "request": { "method": "POST", "url": "https://api.test/f",
                "headers": [ { "name": "Content-Type", "value": "application/x-www-form-urlencoded; charset=UTF-8" } ],
                "postData": { "mimeType": "application/x-www-form-urlencoded", "params": [ { "name": "a", "value": "1" } ] } } },
              { "request": { "method": "POST", "url": "https://api.test/g",
                "headers": [ { "name": "content-type", "value": "application/x-www-form-urlencoded" } ],
                "postData": { "mimeType": "application/x-www-form-urlencoded", "text": "b=2" } } } ] } }
            """;
        ImportedCollection c = new HarImporter().Read(har);

        foreach (HttpRequestItem r in c.Root.Requests)
        {
            Assert.Equal(BodyType.FormUrlEncoded, r.Body.Type);
            Assert.DoesNotContain(r.Headers.Keys, k => k.Equals("Content-Type", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Registry_DetectsHar() => Assert.Equal("har", new ImportFormatRegistry().Detect(Sample)?.FormatId);
}
