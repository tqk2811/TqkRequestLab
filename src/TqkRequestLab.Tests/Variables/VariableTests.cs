using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;

namespace TqkRequestLab.Tests.Variables;

public class VariableTests
{
    private static VariableResolver Resolver(params Dictionary<string, string>[] scopes) => new(scopes);

    [Fact]
    public void Resolve_ReplacesAndKeepsUnknown()
    {
        VariableResolver r = Resolver(new Dictionary<string, string>() { ["host"] = "example.com" });
        Assert.Equal("https://example.com/{{missing}}", r.Resolve("https://{{ host }}/{{missing}}"));
        Assert.Equal(["missing"], r.FindUnresolved("{{host}}/{{missing}}"));
    }

    [Fact]
    public void Resolve_FirstScopeWins()
    {
        VariableResolver r = Resolver(new Dictionary<string, string>() { ["a"] = "high" }, new Dictionary<string, string> { ["a"] = "low", ["b"] = "only-low" });
        Assert.Equal("high only-low", r.Resolve("{{a}} {{b}}"));
    }

    [Fact]
    public void Resolve_NestedValues_AndStopsOnCycle()
    {
        VariableResolver r = Resolver(new Dictionary<string, string>()
        {
            ["base"] = "{{scheme}}://{{host}}",
            ["scheme"] = "https",
            ["host"] = "x.io",
            ["loop1"] = "{{loop2}}",
            ["loop2"] = "{{loop1}}",
        });
        Assert.Equal("https://x.io/api", r.Resolve("{{base}}/api"));
        Assert.Equal("{{loop1}}", r.Resolve("{{loop1}}"));
    }

    [Fact]
    public void Resolve_IsCaseSensitive()
    {
        Assert.Equal("{{Name}}", Resolver(new Dictionary<string, string>() { ["name"] = "x" }).Resolve("{{Name}}"));
    }

    private static (Workspace ws, WorkspaceFolder leaf, EnvironmentSettings env) BuildWorkspace()
    {
        WorkspaceFolder root = new() { DirectoryPath = "requests" };
        WorkspaceFolder parent = new()
        {
            DirectoryPath = "requests/api",
            Parent = root,
            Settings = new FolderSettings
            {
                Variables = { ["v"] = "parent", ["p"] = "parent" },
                Headers = { ["X-Parent"] = "1", ["accept"] = "text/plain" },
                Auth = new AuthSettings { Type = AuthType.Bearer, Token = "{{token}}" },
            },
        };
        WorkspaceFolder leaf = new()
        {
            DirectoryPath = "requests/api/users",
            Parent = parent,
            Settings = new FolderSettings { Variables = { ["v"] = "leaf" } },
        };
        root.Folders.Add(parent);
        parent.Folders.Add(leaf);

        EnvironmentSettings env = new() { Name = "dev", Variables = { ["v"] = "env", ["e"] = "env", ["token"] = "env-token" } };
        Workspace ws = new()
        {
            RootPath = ".",
            Settings = new WorkspaceSettings { Name = "W", Variables = { ["v"] = "ws", ["e"] = "ws", ["w"] = "ws" } },
            Requests = root,
        };
        ws.Environments.Add(env);
        ws.Secrets.Variables["s"] = "secret";
        ws.Secrets.Variables["w"] = "secret-loses";
        ws.Secrets.Environments["dev"] = new() { ["s"] = "dev-secret" };
        return (ws, leaf, env);
    }

    [Fact]
    public void ContextBuilder_PriorityRequestFolderEnvironmentWorkspaceSecrets()
    {
        (Workspace ws, WorkspaceFolder leaf, EnvironmentSettings env) = BuildWorkspace();
        RequestContextBuilder builder = new(ws);

        HttpRequestItem withVar = new() { Name = "r", Variables = { ["v"] = "request" } };
        Assert.Equal("request", builder.Build(withVar, leaf, env).Variables.Resolve("{{v}}"));

        HttpRequestItem plain = new() { Name = "r" };
        var vars = builder.Build(plain, leaf, env).Variables;
        Assert.Equal("leaf", vars.Resolve("{{v}}"));
        Assert.Equal("parent", vars.Resolve("{{p}}"));
        Assert.Equal("env", vars.Resolve("{{e}}"));
        Assert.Equal("ws", vars.Resolve("{{w}}"));
        Assert.Equal("dev-secret", vars.Resolve("{{s}}"));

        var noEnv = builder.Build(plain, leaf, null).Variables;
        Assert.Equal("ws", noEnv.Resolve("{{e}}"));
        Assert.Equal("secret", noEnv.Resolve("{{s}}"));
    }

    [Fact]
    public void ContextBuilder_MergesHeadersAndInheritsAuth_WithoutMutatingRequest()
    {
        (Workspace ws, WorkspaceFolder leaf, EnvironmentSettings env) = BuildWorkspace();
        HttpRequestItem req = new() { Name = "r", Headers = { ["Accept"] = "application/json" } };

        HttpRequestItem effective = Assert.IsType<HttpRequestItem>(new RequestContextBuilder(ws).Build(req, leaf, env).Request);

        Assert.Equal("1", effective.Headers["X-Parent"]);
        Assert.Equal("application/json", effective.Headers["Accept"]);
        Assert.False(effective.Headers.ContainsKey("accept"));
        Assert.Equal(AuthType.Bearer, effective.Auth.Type);
        Assert.Single(req.Headers);
        Assert.Equal(AuthType.Inherit, req.Auth.Type);
    }

    [Fact]
    public void ContextBuilder_RequestAuthNone_OverridesFolder_AndNoAuthAnywhereIsNone()
    {
        (Workspace ws, WorkspaceFolder leaf, _) = BuildWorkspace();
        RequestContextBuilder builder = new(ws);

        HttpRequestItem none = new() { Name = "r", Auth = new AuthSettings { Type = AuthType.None } };
        Assert.Equal(AuthType.None, ((HttpRequestItem)builder.Build(none, leaf, null).Request).Auth.Type);

        HttpRequestItem inherit = new() { Name = "r" };
        Assert.Equal(AuthType.None, ((HttpRequestItem)builder.Build(inherit, ws.Requests, null).Request).Auth.Type);
    }
}
