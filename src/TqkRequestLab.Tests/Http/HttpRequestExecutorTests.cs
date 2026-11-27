using System.Net;
using System.Text;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Protocols.Http;

namespace TqkRequestLab.Tests.Http;

public class HttpRequestExecutorTests
{
    private sealed class CaptureHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            if (request.Content is not null) Body = await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json"),
            };
        }
    }

    private static async Task<(CaptureHandler handler, RequestResult result)> Send(HttpRequestItem request, Dictionary<string, string>? vars = null)
    {
        CaptureHandler handler = new();
        using HttpRequestExecutor executor = new(handler, false);
        RequestResult result = await executor.ExecuteAsync(new RequestExecutionContext(request, new VariableResolver([vars ?? new()])));
        return (handler, result);
    }

    [Fact]
    public async Task Bearer_ResolvesVariables_AndReturnsResponse()
    {
        HttpRequestItem req = new()
        {
            Name = "r",
            Url = "{{base}}/users",
            Auth = new AuthSettings { Type = AuthType.Bearer, Token = "{{token}}" },
        };

        (CaptureHandler h, RequestResult result) = await Send(req, new() { ["base"] = "https://api.test", ["token"] = "abc" });

        Assert.Equal("https://api.test/users", h.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer abc", h.Request.Headers.Authorization!.ToString());
        Assert.Equal(201, result.StatusCode);
        Assert.Equal("{\"ok\":true}", Encoding.UTF8.GetString(result.Body));
        Assert.Contains("json", result.ContentType);
    }

    [Fact]
    public async Task Basic_EncodesCredentials()
    {
        HttpRequestItem req = new() { Name = "r", Url = "http://h", Auth = new AuthSettings { Type = AuthType.Basic, Username = "u", Password = "p" } };
        (CaptureHandler h, _) = await Send(req);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("u:p")), h.Request!.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task ApiKey_HeaderAndQuery()
    {
        HttpRequestItem header = new() { Name = "r", Url = "http://h/x", Auth = new AuthSettings { Type = AuthType.ApiKey, Key = "X-Key", Value = "k1" } };
        (CaptureHandler h1, _) = await Send(header);
        Assert.Equal("k1", h1.Request!.Headers.GetValues("X-Key").Single());

        HttpRequestItem query = new() { Name = "r", Url = "http://h/x?a=1", Auth = new AuthSettings { Type = AuthType.ApiKey, Key = "key", Value = "a b", In = ApiKeyLocation.Query } };
        (CaptureHandler h2, _) = await Send(query);
        Assert.Equal("http://h/x?a=1&key=a%20b", h2.Request!.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task JsonBody_SetsContentType_AndCustomHeaders()
    {
        HttpRequestItem req = new()
        {
            Name = "r",
            Method = "post",
            Url = "http://h",
            Headers = { ["X-Trace"] = "{{id}}" },
            Body = new RequestBody { Type = BodyType.Json, Content = "{\"id\":\"{{id}}\"}" },
        };

        (CaptureHandler h, _) = await Send(req, new() { ["id"] = "42" });

        Assert.Equal(HttpMethod.Post, h.Request!.Method);
        Assert.Equal("42", h.Request.Headers.GetValues("X-Trace").Single());
        Assert.Equal("{\"id\":\"42\"}", h.Body);
        Assert.Equal("application/json", h.Request.Content!.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task InvalidUrl_ReturnsError_NotThrow()
    {
        (_, RequestResult result) = await Send(new HttpRequestItem { Name = "r", Url = "http://{{missing}}/x" });
        Assert.NotNull(result.Error);
        Assert.Null(result.StatusCode);
    }
}
