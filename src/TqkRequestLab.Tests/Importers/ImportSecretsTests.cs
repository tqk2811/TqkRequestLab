using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Curl;
using TqkRequestLab.Importers.Har;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Importers.Postman;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Importers;

/// <summary>Giá trị nhạy cảm từ file nhập phải vào <c>.secrets.local.yaml</c>, không vào YAML được git theo dõi.</summary>
public class ImportSecretsTests
{
    [Fact]
    public void Har_CookieAndAuthorization_BecomeSecrets()
    {
        const string har = """
            { "log": { "version": "1.2", "creator": { "name": "x" }, "entries": [ { "request": {
              "method": "GET", "url": "https://api.test/me",
              "headers": [ { "name": "Cookie", "value": "sid=abc" }, { "name": "Authorization", "value": "Basic dTpw" } ] } } ] } }
            """;
        ImportedCollection c = new HarImporter().Read(har);

        HttpRequestItem r = Assert.Single(c.Root.Requests);
        Assert.Equal("{{cookie}}", r.Headers["Cookie"]);
        Assert.Equal("{{authorization}}", r.Headers["Authorization"]);
        Assert.Equal("sid=abc", c.Secrets["cookie"]);
        Assert.Equal("Basic dTpw", c.Secrets["authorization"]);
    }

    [Fact]
    public void Curl_UserBearerAndCookie_BecomeSecrets()
    {
        ImportedCollection basic = new CurlImporter().Read("curl -u alice:s3cret -b 'sid=1' https://api.test/a");
        HttpRequestItem a = Assert.Single(basic.Root.Requests);
        Assert.Equal("alice", a.Auth.Username);
        Assert.Equal("{{password}}", a.Auth.Password);
        Assert.Equal("s3cret", basic.Secrets["password"]);
        Assert.Equal("{{cookie}}", a.Headers["Cookie"]);

        ImportedCollection bearer = new CurlImporter().Read("curl -H 'Authorization: Bearer tok' https://api.test/b");
        HttpRequestItem b = Assert.Single(bearer.Root.Requests);
        Assert.Equal(AuthType.Bearer, b.Auth.Type);
        Assert.Equal("{{token}}", b.Auth.Token);
        Assert.Equal("tok", bearer.Secrets["token"]);
    }

    [Fact]
    public void Curl_VariableValues_AreLeftAlone()
    {
        ImportedCollection c = new CurlImporter().Read("curl -H 'Authorization: Bearer {{token}}' https://api.test/b");
        Assert.Equal("{{token}}", Assert.Single(c.Root.Requests).Auth.Token);
        Assert.Empty(c.Secrets);
    }

    [Fact]
    public void Postman_LiteralAuthAndSecretEnvValues_BecomeSecrets()
    {
        const string collection = """
            { "info": { "name": "P", "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json" },
              "item": [ { "name": "Me", "request": { "method": "GET", "url": "https://api.test/me",
                "auth": { "type": "bearer", "bearer": [ { "key": "token", "value": "live-token" } ] } } },
                { "name": "Key", "request": { "method": "GET", "url": "https://api.test/k",
                "auth": { "type": "apikey", "apikey": [ { "key": "key", "value": "X-Key" }, { "key": "value", "value": "k-123" } ] } } } ] }
            """;
        ImportedCollection c = new PostmanImporter().Read(collection);
        Assert.Equal("{{token}}", c.Root.Requests[0].Auth.Token);
        Assert.Equal("live-token", c.Secrets["token"]);
        Assert.Equal("{{apiKey}}", c.Root.Requests[1].Auth.Value);

        const string env = """
            { "name": "dev", "_postman_variable_scope": "environment", "values": [
              { "key": "baseUrl", "value": "https://dev", "enabled": true },
              { "key": "password", "value": "p@ss", "type": "secret", "enabled": true } ] }
            """;
        ImportedCollection e = new PostmanImporter().Read(env);
        EnvironmentSettings dev = Assert.Single(e.Environments);
        Assert.Equal("https://dev", dev.Variables["baseUrl"]);
        Assert.False(dev.Variables.ContainsKey("password"));
        Assert.Equal("p@ss", e.EnvironmentSecrets["dev"]["password"]);
    }

    [Fact]
    public void Import_WritesSecretsToLocalFile_NotToTrackedYaml()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        store.SaveSecrets(new SecretSettings { Variables = { ["token"] = "other" } });
        Workspace ws = store.Load();

        ImportedCollection c = new CurlImporter().Read("curl -H 'Authorization: Bearer tok' https://api.test/b");
        c.EnvironmentSecrets["dev"] = new() { ["password"] = "p@ss" };
        c.Environments.Add(new EnvironmentSettings { Name = "dev" });
        new WorkspaceImporter(store).Import(ws, ws.Requests, c);

        Workspace loaded = store.Load();
        // "token" đã có giá trị khác nên đổi tên biến, request trỏ theo tên mới.
        HttpRequestItem r = Assert.Single(loaded.EnumerateRequests()).Request as HttpRequestItem ?? throw new InvalidOperationException();
        string var = r.Auth.Token!.Trim('{', '}');
        Assert.NotEqual("token", var);
        Assert.Equal("tok", loaded.Secrets.Variables[var]);
        Assert.Equal("other", loaded.Secrets.Variables["token"]);
        Assert.Equal("p@ss", loaded.Secrets.Environments["dev"]["password"]);
        foreach (string file in Directory.EnumerateFiles(dir.Path, "*.yaml", SearchOption.AllDirectories))
            if (!file.EndsWith(WorkspaceLayout.SecretsFile)) Assert.DoesNotContain("tok\n", File.ReadAllText(file).Replace("\r", ""));
    }

    [Fact]
    public void Import_Insomnia_LiteralTokens_GoToSecretsFile()
    {
        const string export = """
            { "_type": "export", "__export_format": 4, "resources": [
              { "_id": "wrk_1", "_type": "workspace", "parentId": null, "name": "W" },
              { "_id": "req_1", "_type": "request", "parentId": "wrk_1", "name": "Me", "method": "GET", "url": "https://api.test/me",
                "headers": [ { "name": "Cookie", "value": "sid=zzz" } ],
                "authentication": { "type": "bearer", "token": "insomnia-live-token" } } ] }
            """;
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        Workspace ws = store.Load();

        new WorkspaceImporter(store).Import(ws, ws.Requests, new TqkRequestLab.Importers.Insomnia.InsomniaV4Importer().Read(export));

        Workspace loaded = store.Load();
        HttpRequestItem r = (HttpRequestItem)Assert.Single(loaded.EnumerateRequests()).Request;
        Assert.Equal("{{token}}", r.Auth.Token);
        Assert.Equal("{{cookie}}", r.Headers["Cookie"]);
        Assert.Equal("insomnia-live-token", loaded.Secrets.Variables["token"]);
        foreach (string file in Directory.EnumerateFiles(dir.Path, "*.yaml", SearchOption.AllDirectories))
            if (!file.EndsWith(WorkspaceLayout.SecretsFile)) Assert.DoesNotContain("insomnia-live-token", File.ReadAllText(file));
    }

    [Fact]
    public void Import_SecretName_NeverShadowedByPublicVariable()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        Workspace ws = store.Load();
        ws.Settings.Variables["password"] = "workspace-public";
        store.SaveSettings(ws.Settings);
        store.SaveEnvironment(new EnvironmentSettings { Name = "dev", Variables = { ["cookie"] = "env-public" } });
        ws = store.Load();

        ImportedCollection c = new CurlImporter().Read("curl -b 'sid=1' -u bob:pw https://api.test/b");
        c.Root.Settings.Variables["password2"] = "folder-public";
        new WorkspaceImporter(store).Import(ws, ws.Requests, c);

        Workspace loaded = store.Load();
        WorkspaceRequest wr = Assert.Single(loaded.EnumerateRequests());
        HttpRequestItem r = (HttpRequestItem)wr.Request;
        EnvironmentSettings dev = loaded.Environments.Single();
        Core.Variables.VariableResolver resolver = new Core.Variables.RequestContextBuilder(loaded).CreateResolver(r, wr.Parent.GetAncestorsFromRoot(), dev);
        Assert.Equal("sid=1", resolver.Resolve(r.Headers["Cookie"]));
        Assert.Equal("pw", resolver.Resolve(r.Auth.Password!));
    }

    [Fact]
    public void Import_EnvironmentSecrets_FollowExistingEnvironmentName_IgnoringCase()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        store.SaveEnvironment(new EnvironmentSettings { Name = "dev", Variables = { ["baseUrl"] = "x" } });
        Workspace ws = store.Load();

        ImportedCollection c = ImportedCollection.Create("P");
        c.Environments.Add(new EnvironmentSettings { Name = "Dev" });
        c.EnvironmentSecrets["Dev"] = new() { ["password"] = "p@ss" };
        new WorkspaceImporter(store).Import(ws, ws.Requests, c);

        Workspace loaded = store.Load();
        EnvironmentSettings dev = Assert.Single(loaded.Environments);
        Core.Variables.VariableResolver resolver = new Core.Variables.RequestContextBuilder(loaded).CreateResolver(null, [], dev);
        Assert.Equal("p@ss", resolver.Resolve("{{password}}"));
    }

    [Fact]
    public void QueryTokens_AndPostmanSecretCollectionVariables_BecomeSecrets()
    {
        ImportedCollection curl = new CurlImporter().Read("curl 'https://api.test/a?page=2&api_key=K123&access_token={{t}}&Token=abc#frag'");
        HttpRequestItem a = Assert.Single(curl.Root.Requests);
        Assert.Equal("https://api.test/a?page=2&api_key={{api_key}}&access_token={{t}}&Token={{Token}}#frag", a.Url);
        Assert.Equal("K123", curl.Secrets["api_key"]);
        Assert.Equal("abc", curl.Secrets["Token"]);

        const string collection = """
            { "info": { "name": "P", "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json" },
              "variable": [ { "key": "baseUrl", "value": "https://x" }, { "key": "clientSecret", "value": "cs-1", "type": "secret" } ],
              "item": [ { "name": "A", "request": { "method": "GET", "url": "{{baseUrl}}/a?s={{clientSecret}}" } } ] }
            """;
        ImportedCollection p = new PostmanImporter().Read(collection);
        Assert.Equal("https://x", p.Root.Settings.Variables["baseUrl"]);
        Assert.False(p.Root.Settings.Variables.ContainsKey("clientSecret"));
        Assert.Equal("cs-1", p.Secrets["clientSecret"]);
    }

    [Fact]
    public void Import_RenamedSecret_IsRenamedInUrlAndBodyToo()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        Workspace ws = store.Load();
        ws.Settings.Variables["clientSecret"] = "public";
        store.SaveSettings(ws.Settings);
        ws = store.Load();

        ImportedCollection c = ImportedCollection.Create("P");
        c.Root.Requests.Add(new HttpRequestItem
        {
            Name = "A",
            Url = "https://x/a?s={{clientSecret}}",
            Body = new RequestBody { Type = BodyType.Json, Content = "{\"s\":\"{{clientSecret}}\"}" },
        });
        c.Secrets["clientSecret"] = "cs-1";
        new WorkspaceImporter(store).Import(ws, ws.Requests, c);

        Workspace loaded = store.Load();
        HttpRequestItem r = (HttpRequestItem)Assert.Single(loaded.EnumerateRequests()).Request;
        Assert.DoesNotContain("{{clientSecret}}", r.Url);
        Assert.DoesNotContain("{{clientSecret}}", r.Body.Content);
        string name = r.Url[(r.Url.IndexOf("{{", StringComparison.Ordinal) + 2)..^2];
        Assert.Equal("cs-1", loaded.Secrets.Variables[name]);
        Assert.Contains("{{" + name + "}}", r.Body.Content);
    }

    [Fact]
    public void OAuth2ClientSecret_BecomesSecret()
    {
        ImportedCollection c = ImportedCollection.Create("P");
        c.Root.Settings.Auth = new AuthSettings { Type = AuthType.OAuth2, ClientId = "id", ClientSecret = "cs-literal" };
        c.Root.Requests.Add(new HttpRequestItem { Name = "A", Url = "https://x/a", Auth = new AuthSettings { Type = AuthType.OAuth2, ClientSecret = "{{mine}}" } });

        new TqkRequestLab.Importers.Helpers.SecretExtractor(c).Apply();

        Assert.Equal("{{clientSecret}}", c.Root.Settings.Auth.ClientSecret);
        Assert.Equal("cs-literal", c.Secrets["clientSecret"]);
        Assert.Equal("{{mine}}", c.Root.Requests[0].Auth.ClientSecret);
    }

    [Fact]
    public void Import_RenamedSecret_IsRenamedInFolderAndRequestVariables()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("W");
        Workspace ws = store.Load();
        ws.Settings.Variables["token"] = "public";
        store.SaveSettings(ws.Settings);
        ws = store.Load();

        ImportedCollection c = ImportedCollection.Create("P");
        c.Root.Settings.Variables["authHeader"] = "Bearer {{token}}";
        c.Root.Requests.Add(new HttpRequestItem { Name = "A", Url = "https://x/a", Variables = { ["t"] = "{{token}}" } });
        c.Secrets["token"] = "tok-1";
        new WorkspaceImporter(store).Import(ws, ws.Requests, c);

        Workspace loaded = store.Load();
        WorkspaceRequest entry = loaded.EnumerateRequests().Single();
        WorkspaceFolder folder = entry.Parent;
        RequestItem request = entry.Request;
        string name = request.Variables["t"].Trim('{', '}');
        Assert.NotEqual("token", name);
        Assert.Equal("tok-1", loaded.Secrets.Variables[name]);
        Assert.Equal("Bearer {{" + name + "}}", folder.Settings.Variables["authHeader"]);
    }
}
