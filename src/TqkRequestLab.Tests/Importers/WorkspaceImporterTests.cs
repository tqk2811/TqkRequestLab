using System.Xml.Linq;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Importers;

public class WorkspaceImporterTests
{
    [Fact]
    public void Import_WritesFoldersRequestsAndMergesEnvironments()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("T");
        Workspace ws = store.Load();
        store.SaveEnvironment(new EnvironmentSettings { Name = "dev", Variables = new() { ["baseUrl"] = "keep" } });
        ws = store.Load();

        ImportedCollection c = ImportedCollection.Create("My API");
        c.Root.Settings.Headers["X-Api"] = "1";
        c.Root.Settings.Auth = new AuthSettings { Type = AuthType.Bearer, Token = "{{token}}" };
        c.Root.Requests.Add(new HttpRequestItem { Name = "List", Url = "{{baseUrl}}/a" });
        ImportedFolder sub = new() { Name = "Users" };
        sub.Requests.Add(new HttpRequestItem { Name = "Get", Method = "GET", Url = "{{baseUrl}}/u/1" });
        sub.Requests.Add(new HttpRequestItem { Name = "Get", Method = "DELETE", Url = "{{baseUrl}}/u/1" });
        c.Root.Folders.Add(sub);
        c.Environments.Add(new EnvironmentSettings { Name = "dev", Variables = new() { ["baseUrl"] = "new", ["token"] = "t" } });
        c.Environments.Add(new EnvironmentSettings { Name = "prod", Variables = new() { ["baseUrl"] = "p" } });

        new WorkspaceImporter(store).Import(ws, ws.Requests, c);

        Workspace loaded = store.Load();
        Assert.Empty(store.LoadErrors);
        WorkspaceFolder api = Assert.Single(loaded.Requests.Folders);
        Assert.Equal("My API", api.DisplayName);
        Assert.Equal("1", api.Settings.Headers["X-Api"]);
        Assert.Equal(AuthType.Bearer, api.Settings.Auth.Type);
        Assert.Single(api.Requests);
        WorkspaceFolder users = Assert.Single(api.Folders);
        Assert.Equal(2, users.Requests.Count);
        Assert.Equal(["GET", "DELETE"], users.Requests.Select(r => ((HttpRequestItem)r.Request).Method));

        EnvironmentSettings dev = loaded.Environments.Single(e => e.Name == "dev");
        Assert.Equal("keep", dev.Variables["baseUrl"]);
        Assert.Equal("t", dev.Variables["token"]);
        Assert.Contains(loaded.Environments, e => e.Name == "prod");

        ImportedCollection back = WorkspaceImporter.Export(api, loaded.Environments);
        Assert.Equal("My API", back.Name);
        Assert.Equal(3, back.Root.EnumerateRequests().Count());
        Assert.Equal(2, back.Environments.Count);
    }

    [Fact]
    public void EveryFormat_HasLocalizedLabel()
    {
        HashSet<string> keys = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "WpfResources", "Strings.resx"))
            .Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet();
        ImportFormatRegistry registry = new();
        foreach (string id in registry.Importers.Select(i => i.FormatId).Concat(registry.Exporters.Select(e => e.FormatId)))
            Assert.Contains("Format." + id, keys);
    }

    [Fact]
    public void Registry_DetectsCurl()
    {
        ImportFormatRegistry registry = new();
        Assert.Equal("curl", registry.Detect("  curl https://x.test")?.FormatId);
        Assert.Null(registry.Detect("hello"));
    }

    [Fact]
    public void Export_MapsGraphQlAndSseToHttp_AndSkipsWebSocket()
    {
        WorkspaceFolder folder = new() { DirectoryPath = "x" };
        folder.Requests.Add(new WorkspaceRequest { FilePath = "a", Parent = folder, Request = new GraphQlRequestItem
        {
            Name = "Q", Url = "{{u}}/graphql", Query = "{ me { id } }", VariablesJson = "{\"a\":1}", OperationName = "Me",
        } });
        folder.Requests.Add(new WorkspaceRequest { FilePath = "b", Parent = folder, Request = new SseRequestItem { Name = "S", Url = "{{u}}/sse" } });
        folder.Requests.Add(new WorkspaceRequest { FilePath = "c", Parent = folder, Request = new WebSocketRequestItem { Name = "W", Url = "ws://x" } });

        List<HttpRequestItem> exported = WorkspaceImporter.Export(folder, []).Root.Requests;

        Assert.Equal(["Q", "S"], exported.Select(r => r.Name));
        Assert.Equal("POST", exported[0].Method);
        Assert.Equal(BodyType.Json, exported[0].Body.Type);
        Assert.Equal("{\"query\":\"{ me { id } }\",\"variables\":{\"a\":1},\"operationName\":\"Me\"}", exported[0].Body.Content);
        Assert.Equal("GET", exported[1].Method);
    }
}
