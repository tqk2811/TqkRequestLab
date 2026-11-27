using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Storage;

public class WorkspaceStoreTests
{
    [Fact]
    public void Load_ReadsPlanExampleRequest()
    {
        using TempDirectory dir = new();
        dir.Write("workspace.yaml", "name: My API\nformatVersion: 1\nvariables:\n  baseUrl: http://localhost\n");
        dir.Write("requests/users/get-user.req.yaml",
            "kind: http\nname: Get user\norder: 10\nmethod: GET\nurl: \"{{baseUrl}}/users/{{userId}}\"\nheaders:\n  Accept: application/json\nauth:\n  type: bearer\n  token: \"{{token}}\"\n");

        Workspace ws = new WorkspaceStore(dir.Path).Load();

        Assert.Equal("My API", ws.Settings.Name);
        Assert.Equal("http://localhost", ws.Settings.Variables["baseUrl"]);
        WorkspaceFolder users = Assert.Single(ws.Requests.Folders);
        HttpRequestItem req = Assert.IsType<HttpRequestItem>(Assert.Single(users.Requests).Request);
        Assert.Equal("Get user", req.Name);
        Assert.Equal(10, req.Order);
        Assert.Equal("{{baseUrl}}/users/{{userId}}", req.Url);
        Assert.Equal("application/json", req.Headers["Accept"]);
        Assert.Equal(AuthType.Bearer, req.Auth.Type);
        Assert.Equal("{{token}}", req.Auth.Token);
    }

    [Fact]
    public void SaveRequest_WritesKeysInFixedOrder_AndOmitsEmpty()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("Demo");
        Workspace ws = store.Load();

        WorkspaceRequest created = store.CreateRequest(ws.Requests, new HttpRequestItem
        {
            Name = "Get user",
            Method = "GET",
            Url = "{{baseUrl}}/users",
            Variables = { ["userId"] = "1" },
            Headers = { ["Accept"] = "application/json" },
            Auth = new AuthSettings { Type = AuthType.Bearer, Token = "{{token}}" },
        });

        string[] keys = File.ReadAllLines(created.FilePath)
            .Where(l => l.Length > 0 && !char.IsWhiteSpace(l[0]))
            .Select(l => l[..l.IndexOf(':')])
            .ToArray();
        Assert.Equal(["kind", "name", "order", "method", "url", "headers", "auth", "variables"], keys);
        Assert.DoesNotContain("body:", File.ReadAllText(created.FilePath));
        Assert.EndsWith("get-user.req.yaml", created.FilePath);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        Workspace ws = store.Load();
        HttpRequestItem original = new()
        {
            Name = "Create",
            Method = "POST",
            Url = "{{baseUrl}}/items?x=1",
            Headers = { ["X-A"] = "1", ["Content-Type"] = "application/json" },
            Body = new RequestBody { Type = BodyType.Json, Content = "{\n  \"a\": 1\n}\n" },
            Auth = new AuthSettings { Type = AuthType.ApiKey, Key = "X-Key", Value = "{{key}}", In = ApiKeyLocation.Query },
        };
        store.CreateRequest(ws.Requests, original);

        HttpRequestItem loaded = Assert.IsType<HttpRequestItem>(Assert.Single(store.Load().Requests.Requests).Request);
        Assert.Equal(original.Method, loaded.Method);
        Assert.Equal(original.Url, loaded.Url);
        Assert.Equal(original.Headers, loaded.Headers);
        Assert.Equal(BodyType.Json, loaded.Body.Type);
        Assert.Equal(original.Body.Content, loaded.Body.Content);
        Assert.Equal(AuthType.ApiKey, loaded.Auth.Type);
        Assert.Equal(ApiKeyLocation.Query, loaded.Auth.In);
        Assert.Equal("{{key}}", loaded.Auth.Value);
    }

    [Fact]
    public void SaveRequest_Twice_IsStableAndSkipsUnchangedWrite()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        WorkspaceRequest created = store.CreateRequest(store.Load().Requests, new HttpRequestItem { Name = "A", Url = "http://x" });
        string first = File.ReadAllText(created.FilePath);

        Assert.False(store.SaveRequest(created));
        Assert.Equal(first, File.ReadAllText(created.FilePath));
    }

    [Fact]
    public void Load_SortsByOrderField_NotFileName()
    {
        using TempDirectory dir = new();
        dir.Write("requests/a.req.yaml", "kind: http\nname: A\norder: 30\n");
        dir.Write("requests/b.req.yaml", "kind: http\nname: B\norder: 10\n");
        dir.Write("requests/c.req.yaml", "kind: http\nname: C\norder: 20\n");
        dir.Write("requests/z/_folder.yaml", "name: Zed\norder: 1\n");
        dir.Write("requests/a-folder/_folder.yaml", "order: 2\n");

        Workspace ws = new WorkspaceStore(dir.Path).Load();

        Assert.Equal(["B", "C", "A"], ws.Requests.Requests.Select(r => r.Request.Name));
        Assert.Equal(["Zed", "a-folder"], ws.Requests.Folders.Select(f => f.DisplayName));
    }

    [Fact]
    public void Load_ReadsFolderSettings()
    {
        using TempDirectory dir = new();
        dir.Write("requests/users/_folder.yaml", "name: Users\nheaders:\n  X-Team: core\nauth:\n  type: basic\n  username: u\n  password: p\nvariables:\n  v: 1\n");

        WorkspaceFolder users = Assert.Single(new WorkspaceStore(dir.Path).Load().Requests.Folders);

        Assert.Equal("Users", users.DisplayName);
        Assert.Equal("core", users.Settings.Headers["X-Team"]);
        Assert.Equal(AuthType.Basic, users.Settings.Auth.Type);
        Assert.Equal("p", users.Settings.Auth.Password);
        Assert.Equal("1", users.Settings.Variables["v"]);
    }

    [Fact]
    public void Load_BadFile_IsReportedAndSkipped()
    {
        using TempDirectory dir = new();
        dir.Write("requests/ok.req.yaml", "kind: http\nname: OK\n");
        dir.Write("requests/bad.req.yaml", "kind: http\nname: [unclosed\n");
        dir.Write("requests/sio.req.yaml", "kind: socketio\nname: W\n");
        WorkspaceStore store = new(dir.Path);

        Workspace ws = store.Load();

        Assert.Equal("OK", Assert.Single(ws.Requests.Requests).Request.Name);
        Assert.Equal(2, store.LoadErrors.Count);
    }

    [Fact]
    public void CreateRequest_DuplicateName_GetsUniqueFile_AndNextOrder()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        WorkspaceFolder root = store.Load().Requests;

        WorkspaceRequest a = store.CreateRequest(root, new HttpRequestItem { Name = "Lấy user" });
        WorkspaceRequest b = store.CreateRequest(root, new HttpRequestItem { Name = "Lấy user" });

        Assert.EndsWith("lay-user.req.yaml", a.FilePath);
        Assert.EndsWith("lay-user-2.req.yaml", b.FilePath);
        Assert.Equal(WorkspaceStore.OrderStep, a.Request.Order);
        Assert.Equal(2 * WorkspaceStore.OrderStep, b.Request.Order);
    }

    [Fact]
    public void EnvironmentsAndSecrets_RoundTrip()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize();
        store.SaveEnvironment(new EnvironmentSettings { Name = "dev", Variables = { ["baseUrl"] = "http://dev" } });
        store.SaveEnvironment(new EnvironmentSettings { Name = "prod", Variables = { ["baseUrl"] = "http://prod" } });
        SecretSettings secrets = new() { Variables = { ["token"] = "t" } };
        secrets.Environments["prod"] = new() { ["token"] = "p" };
        store.SaveSecrets(secrets);

        Workspace ws = store.Load();

        Assert.Equal(["dev", "prod"], ws.Environments.Select(e => e.Name));
        Assert.Equal("http://prod", ws.Environments[1].Variables["baseUrl"]);
        Assert.Equal("t", ws.Secrets.Variables["token"]);
        Assert.Equal("p", ws.Secrets.Environments["prod"]["token"]);
    }

    [Fact]
    public void Write_KeepsExistingLfLineEndings()
    {
        using TempDirectory dir = new();
        dir.Write("requests/a.req.yaml", "kind: http\nname: A\norder: 10\n");
        WorkspaceStore store = new(dir.Path);
        WorkspaceRequest req = Assert.Single(store.Load().Requests.Requests);
        req.Request.Name = "B";

        store.SaveRequest(req);

        string text = File.ReadAllText(req.FilePath);
        Assert.DoesNotContain("\r\n", text);
        Assert.Contains("name: B", text);
    }
}
