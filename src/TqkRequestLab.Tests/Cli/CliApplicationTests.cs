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

    private static Task<(int Code, string Out, string Err)> Run(params string[] args) => Run(CancellationToken.None, args);

    private static async Task<(int Code, string Out, string Err)> Run(CancellationToken cancellationToken, params string[] args)
    {
        StringWriter output = new(), error = new();
        int code = await new CliApplication(output, error).RunAsync(args, cancellationToken);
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

    [Fact]
    public async Task ReporterOnStdout_KeepsProgressOnStderr()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        CreateWorkspace(dir, server.Address);

        (_, string output, string error) = await Run("run", dir.Path, "--env", "dev", "--reporter", "json");

        using JsonDocument doc = JsonDocument.Parse(output); // stdout chỉ có báo cáo
        Assert.Equal(2, doc.RootElement.GetProperty("requests").GetArrayLength());
        Assert.Contains("PASS  api/protected", error);
    }

    [Fact]
    public async Task CancelledRun_StillWritesReport()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        CreateWorkspace(dir, server.Address);
        string report = dir.Combine("report.json");
        using CancellationTokenSource cts = new();
        cts.Cancel();

        (int code, _, _) = await Run(cts.Token, "run", dir.Path, "--env", "dev", "--reporter", "json", "--output", report);

        Assert.Equal(CliApplication.ExitFailed, code);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(report));
        Assert.True(doc.RootElement.GetProperty("stopped").GetBoolean());
    }

    [Fact]
    public async Task JUnit_StripsCharactersInvalidInXml()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("cli");
        Workspace ws = store.Load();
        store.CreateRequest(ws.Requests, new HttpRequestItem
        {
            Name = "ctl",
            Url = server.Address + "/api",
            Scripts = new RequestScripts { Test = "console.log('bell\\u0007 nul\\u0000 end'); trl.test('t\\u0001', () => trl.expect(1).toBe(2));" },
        });
        string report = dir.Combine("junit.xml");

        (int code, _, string error) = await Run("run", dir.Path, "--reporter", "junit", "--output", report);

        Assert.Equal(CliApplication.ExitFailed, code);
        XElement testCase = XDocument.Load(report).Root!.Element("testsuite")!.Element("testcase")!;
        Assert.Equal("bell nul end", testCase.Element("system-out")!.Value);
        Assert.DoesNotContain("error:", error);
    }

    [Fact]
    public async Task AuthorizationCode_WithoutInteractive_FailsWithoutBrowser()
    {
        await using OAuth2TestServer server = await OAuth2TestServer.StartAsync();
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("cli");
        Workspace ws = store.Load();
        store.CreateRequest(ws.Requests, new HttpRequestItem
        {
            Name = "code",
            Url = server.Address + "/api",
            Auth = new AuthSettings
            {
                Type = AuthType.OAuth2,
                GrantType = OAuth2GrantType.AuthorizationCode,
                AuthorizationUrl = server.Address + "/authorize",
                TokenUrl = server.Address + "/token",
                ClientId = OAuth2TestServer.ClientId,
            },
        });

        (int code, string output, _) = await Run("run", dir.Path);

        Assert.Equal(CliApplication.ExitFailed, code);
        Assert.Contains("needs a browser", output);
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

    [Theory]
    [InlineData("--timeout", "abc")]
    [InlineData("--timeout", "-1")]
    [InlineData("--timeout")]
    public async Task InvalidTimeout_ReturnsExitUsage(params string[] timeoutArgs)
    {
        (int code, _, string error) = await Run(["run", ".", .. timeoutArgs]);
        Assert.Equal(CliApplication.ExitUsage, code);
        Assert.NotEmpty(error);
    }

    [Fact]
    public async Task InvalidReporter_ReturnsExitUsage_AndNamesTheOption()
    {
        (int code, _, string error) = await Run("run", ".", "--reporter", "xml");
        Assert.Equal(CliApplication.ExitUsage, code);
        Assert.Contains("--reporter", error);
    }

    [Fact]
    public async Task UnknownOption_ReturnsExitUsage()
    {
        (int code, _, string error) = await Run("run", ".", "--nope");
        Assert.Equal(CliApplication.ExitUsage, code);
        Assert.Contains("--nope", error);
    }

    [Fact]
    public async Task MissingWorkspaceArgument_ReturnsExitUsage()
    {
        (int code, _, string error) = await Run("run", "--bail");
        Assert.Equal(CliApplication.ExitUsage, code);
        Assert.Contains("workspace", error);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    [InlineData("run", "--help")]
    public async Task Help_PrintsUsage_ReturnsExitSuccess(params string[] args)
    {
        (int code, string output, string error) = await Run(args);
        Assert.Equal(CliApplication.ExitSuccess, code);
        Assert.Contains("run", output);
        Assert.Empty(error);
    }

    [Fact]
    public async Task NoArguments_PrintsHelp_ReturnsExitUsage()
    {
        (int code, string output, _) = await Run();
        Assert.Equal(CliApplication.ExitUsage, code);
        Assert.Contains("--help", output);
    }

    [Fact]
    public async Task ReporterIsCaseInsensitive()
    {
        using TempDirectory dir = new();
        (int code, _, string error) = await Run("run", dir.Path, "--reporter", "JSON"); // chưa có workspace => lỗi workspace chứ không phải lỗi reporter
        Assert.Equal(CliApplication.ExitUsage, code);
        Assert.Contains("Not a workspace", error);
    }
}
