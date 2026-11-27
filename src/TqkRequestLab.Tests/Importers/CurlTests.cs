using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Curl;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Tests.Importers;

public class CurlTests
{
    private readonly CurlImporter _importer = new();
    private readonly CurlExporter _exporter = new();

    [Fact]
    public void Parse_BashStyle_WithContinuationsAndJson()
    {
        const string text = """
            curl -X PUT 'https://api.example.com/users/42?x=1' \
              -H 'Content-Type: application/json' \
              -H "X-Trace: a\"b" \
              --data-raw '{"name":"O'\''Neil"}'
            """;
        HttpRequestItem r = _importer.ParseSingle(text);
        Assert.Equal("PUT", r.Method);
        Assert.Equal("https://api.example.com/users/42?x=1", r.Url);
        Assert.Equal("a\"b", r.Headers["X-Trace"]);
        Assert.Equal(BodyType.Json, r.Body.Type);
        Assert.Equal("{\"name\":\"O'Neil\"}", r.Body.Content);
        Assert.Equal("PUT /users/42", r.Name);
    }

    [Fact]
    public void Parse_CmdStyle_FromBrowser()
    {
        const string text = "curl ^\"https://example.com/a^\" ^\n  -H ^\"accept: */*^\" ^\n  --data-raw ^\"^{^\\^\"k^\\^\":1^}^\"";
        HttpRequestItem r = _importer.ParseSingle(text);
        Assert.Equal("https://example.com/a", r.Url);
        Assert.Equal("*/*", r.Headers["accept"]);
        Assert.Equal("POST", r.Method);
        Assert.Equal("{\"k\":1}", r.Body.Content);
    }

    [Fact]
    public void Parse_FormData_UserAndBearer()
    {
        HttpRequestItem r = _importer.ParseSingle("curl https://x.test/login -d 'user=a%20b' -d pass=2 -u admin:secret");
        Assert.Equal("POST", r.Method);
        Assert.Equal(BodyType.FormUrlEncoded, r.Body.Type);
        Assert.Equal("user=a b\npass=2", r.Body.Content);
        Assert.Equal(AuthType.Basic, r.Auth.Type);
        Assert.Equal("admin", r.Auth.Username);
        Assert.Equal("secret", r.Auth.Password);

        HttpRequestItem b = _importer.ParseSingle("curl -H 'Authorization: Bearer abc' https://x.test");
        Assert.Equal(AuthType.Bearer, b.Auth.Type);
        Assert.Equal("abc", b.Auth.Token);
        Assert.Empty(b.Headers);
    }

    [Fact]
    public void Parse_GetMode_MovesDataToQuery()
    {
        HttpRequestItem r = _importer.ParseSingle("curl -G https://x.test/s -d q=1 -d p=2");
        Assert.Equal("GET", r.Method);
        Assert.Equal("https://x.test/s?q=1&p=2", r.Url);
        Assert.Equal(BodyType.None, r.Body.Type);
    }

    [Fact]
    public void Read_MultipleCommands()
    {
        ImportedCollection c = _importer.Read("curl https://a.test\ncurl -I https://b.test");
        Assert.Equal(2, c.Root.Requests.Count);
        Assert.Equal("HEAD", c.Root.Requests[1].Method);
    }

    [Fact]
    public void Read_NoUrl_Throws()
        => Assert.Throws<TqkRequestLab.Importers.ImportException>(() => _importer.ParseSingle("curl -X GET"));

    [Fact]
    public void Export_RoundTrip()
    {
        HttpRequestItem original = new()
        {
            Name = "x",
            Method = "PATCH",
            Url = "https://x.test/a?b=1&c=2",
            Headers = new() { ["X-Q"] = "it's" },
            Body = new RequestBody { Type = BodyType.Json, Content = "{\"a\":'1'}" },
            Auth = new AuthSettings { Type = AuthType.Basic, Username = "u", Password = "p w" },
        };
        string curl = _exporter.ToCurl(original);
        Assert.Contains("-X PATCH", curl);
        HttpRequestItem back = _importer.ParseSingle(curl);
        Assert.Equal(original.Method, back.Method);
        Assert.Equal(original.Url, back.Url);
        Assert.Equal("it's", back.Headers["X-Q"]);
        Assert.Equal(original.Body.Content, back.Body.Content);
        Assert.Equal(BodyType.Json, back.Body.Type);
        Assert.Equal("p w", back.Auth.Password);
    }

    [Fact]
    public void Export_FormBody_And_BearerHeader()
    {
        HttpRequestItem r = new()
        {
            Name = "f",
            Method = "POST",
            Url = "https://x.test",
            Body = new RequestBody { Type = BodyType.FormUrlEncoded, Content = "a=1 2\nb=&" },
            Auth = new AuthSettings { Type = AuthType.Bearer, Token = "t" },
        };
        string curl = _exporter.ToCurl(r);
        Assert.DoesNotContain("-X", curl);
        Assert.Contains("'Authorization: Bearer t'", curl);
        HttpRequestItem back = _importer.ParseSingle(curl);
        Assert.Equal(BodyType.FormUrlEncoded, back.Body.Type);
        Assert.Equal("a=1 2\nb=&", back.Body.Content);
    }
}
