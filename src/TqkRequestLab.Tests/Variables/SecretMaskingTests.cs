using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;

namespace TqkRequestLab.Tests.Variables;

/// <summary>Copy as cURL mặc định không đưa giá trị secret ra clipboard: biến chỉ có trong secret giữ nguyên <c>{{tên}}</c>.</summary>
public class SecretMaskingTests
{
    private static Workspace Sample()
    {
        Workspace ws = new()
        {
            RootPath = "x",
            Settings = new WorkspaceSettings { Name = "W", Variables = { ["baseUrl"] = "https://api" } },
            Requests = new WorkspaceFolder { DirectoryPath = "x" },
        };
        ws.Secrets.Variables["token"] = "real-token";
        ws.Secrets.Environments["dev"] = new() { ["password"] = "real-pass" };
        return ws;
    }

    [Fact]
    public void ExcludeSecrets_LeavesSecretOnlyVariablesUnresolved()
    {
        Workspace ws = Sample();
        EnvironmentSettings dev = new() { Name = "dev" };
        HttpRequestItem req = new() { Name = "r", Url = "{{baseUrl}}/a?t={{token}}&p={{password}}" };

        RequestExecutionContext masked = new RequestContextBuilder(ws).Build(req, ws.Requests, dev, includeSecrets: false);
        Assert.Equal("https://api/a?t={{token}}&p={{password}}", masked.Variables.Resolve(req.Url));

        RequestExecutionContext full = new RequestContextBuilder(ws).Build(req, ws.Requests, dev);
        Assert.Equal("https://api/a?t=real-token&p=real-pass", full.Variables.Resolve(req.Url));
    }
}
