using System.Text.Json;
using System.Xml.Linq;
using TqkRequestLab.Cli;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage;
using TqkRequestLab.Tests.OAuth2;

namespace TqkRequestLab.Tests.Cli;

public class CliApplicationTests
{
    private static void CreateWorkspace(TempDirectory dir, string address)
    {
        WorkspaceStore store = new(dir.Path);
        store.Initialize("cli");
        Workspace ws = store.Load();
        store.SaveEnvironment(new EnvironmentSettings { Name = "dev", Variables = { ["base"] = address } });
        WorkspaceFolder api = store.CreateFolder(ws.Requests, "api");
        api.Settings.Auth = new AuthSettings
        {
            Type = AuthType.OAuth2,
            TokenUrl = "{{base}}/token",
            ClientId = OAuth2TestServer.ClientId,
            ClientSecret = OAuth2TestServer.ClientSecret,
        };
        store.SaveFolderSettings(api);
        store.CreateRequest(api, new HttpRequestItem
        {
            Name = "protected",
            Url = "{{base}}/api",
            Scripts = new RequestScripts { Test = "trl.test('200', () => trl.expect(trl.response.status).toBe(200));" },
        });
        store.CreateRequest(ws.Requests, new HttpRequestItem
        {
            Name = "no auth",
            Order = 100,
            Url = "{{base}}/api",
            Scripts = new RequestScripts { Test = "trl.test('200', () => trl.expect(trl.response.status).toBe(200));" },
        });
    }

    private static async Task<(int Code, string Out, string Err)> Run(params string[] args)
    {
        StringWriter output = new(), error = new();
        int code = await new CliApplication(output, error).RunAsync(args);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Run_Folder_WithOAuth2_PassesAndWritesJUnit()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        CreateWorkspace(dir, server.Address);
        string report = dir.Combine("out", "junit.xml");

        (int code, string output, _) = await Run("run", dir.Path, "--folder", "api", "--env", "dev", "--reporter", "junit", "--output", report);

        Assert.Equal(CliApplication.ExitSuccess, code);
        Assert.Contains("PASS  protected", output); // đường tính từ folder được chạy
        XElement suite = XDocument.Load(report).Root!.Element("testsuite")!;
        Assert.Equal("1", suite.Attribute("tests")!.Value);
        Assert.Equal("0", suite.Attribute("failures")!.Value);
        Assert.True(File.Exists(dir.Combine(".trl", "oauth2-tokens.json")));
    }

    [Fact]
    public async Task Run_All_WithFailure_ReturnsExitFailed_AndJsonReport()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        CreateWorkspace(dir, server.Address);

        (int code, string output, _) = await Run("run", dir.Path, "--env", "dev", "--reporter", "json");

        Assert.Equal(CliApplication.ExitFailed, code);
        string json = output[output.IndexOf('{')..];
        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.Equal(1, doc.RootElement.GetProperty("passed").GetInt32());
        Assert.Equal(1, doc.RootElement.GetProperty("failed").GetInt32());
        JsonElement noAuth = doc.RootElement.GetProperty("requests").EnumerateArray().Single(r => r.GetProperty("path").GetString() == "no auth");
        Assert.Equal(401, noAuth.GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData("run")]
    [InlineData("run", "nowhere-dir")]
    [InlineData("bogus")]
    [InlineData("run", ".", "--reporter", "xml")]
    public async Task BadArguments_ReturnExitUsage(params string[] args)
    {
        (int code, _, _) = await Run(args);
        Assert.Equal(CliApplication.ExitUsage, code);
    }
}
