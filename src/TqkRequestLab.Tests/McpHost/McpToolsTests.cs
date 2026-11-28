using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.McpHost.Enums;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.McpHost.Tools;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Hành vi của các tool MCP trên controller giả: JSON trả về, lỗi báo cho AI, hỏi người dùng trước khi thay đổi.</summary>
public class McpToolsTests
{
    [Fact]
    public async Task ReadTool_ReturnsSnakeCaseJson()
    {
        WorkspaceReadTools tools = new(new FakeWorkspaceController(), new ToolRunner(new FakeChangeApprover(false)));

        using JsonDocument doc = JsonDocument.Parse(await tools.GetWorkspaceInfo(CancellationToken.None));

        Assert.Equal("Fake workspace", doc.RootElement.GetProperty("name").GetString());
        Assert.Equal("dev", doc.RootElement.GetProperty("selected_environment").GetString());
        Assert.False(doc.RootElement.TryGetProperty("open_request", out _)); // null bị bỏ
    }

    [Fact]
    public async Task ReadTool_ControllerError_BecomesMcpExceptionWithMessage()
    {
        WorkspaceReadTools tools = new(new FakeWorkspaceController(), new ToolRunner(new FakeChangeApprover(false)));

        McpException ex = await Assert.ThrowsAsync<McpException>(() => tools.GetRequest("requests/missing.req.yaml"));

        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public async Task ReadAndSendTools_NeverAskApproval()
    {
        FakeWorkspaceController controller = new();
        FakeChangeApprover approver = new(false);
        ToolRunner runner = new(approver);

        await new WorkspaceReadTools(controller, runner).ListEnvironments(CancellationToken.None);
        await new SendTools(controller, runner).SendRequest("requests/a.req.yaml");
        await new GitTools(controller, runner).GitStatus(CancellationToken.None);

        Assert.Empty(approver.Asked);
        Assert.Contains("send requests/a.req.yaml ", controller.Calls);
    }

    [Fact]
    public async Task ChangeTool_Denied_ReturnsErrorAndDoesNothing()
    {
        FakeWorkspaceController controller = new();
        FakeChangeApprover approver = new(false);
        EditTools tools = new(controller, new ToolRunner(approver));

        McpException ex = await Assert.ThrowsAsync<McpException>(() => tools.DeleteRequest("requests/a.req.yaml"));

        Assert.Contains("declined", ex.Message);
        Assert.Empty(controller.Calls);
        ChangeRequest asked = Assert.Single(approver.Asked);
        Assert.Equal(ChangeKind.DeleteRequest, asked.Kind);
        Assert.Equal("requests/a.req.yaml", asked.Target);
    }

    [Fact]
    public async Task ChangeTools_Approved_CallController()
    {
        FakeWorkspaceController controller = new();
        FakeChangeApprover approver = new(true);
        ToolRunner runner = new(approver);
        EditTools edit = new(controller, runner);

        await edit.CreateRequest("requests", "Get user", "grpc");
        await edit.RenameFolder("requests/a", "B");
        await edit.UpsertEnvironment("dev", new() { ["x"] = "1" }, new() { ["token"] = "secret-value" });
        await new ImportTools(controller, runner).ImportContent("curl http://x", "requests");
        string commit = await new GitTools(controller, runner).GitCommit("msg", ["a"]);

        Assert.Contains(controller.Calls, c => c.StartsWith("create requests Get user kind: \"grpc\"", StringComparison.Ordinal));
        Assert.Contains("rename requests/a B", controller.Calls);
        Assert.Contains("env dev", controller.Calls);
        Assert.Contains("import requests", controller.Calls);
        Assert.Contains("abc123", commit);
        Assert.Contains("commit msg a", controller.Calls);
        Assert.Equal([ChangeKind.CreateRequest, ChangeKind.RenameFolder, ChangeKind.UpsertEnvironment, ChangeKind.Import, ChangeKind.GitCommit],
            approver.Asked.Select(a => a.Kind));
        await new GitTools(controller, runner).GitCommit("all");
        // Commit không chỉ định file: hộp thoại liệt kê đúng file sẽ commit, không phải "*".
        Assert.Equal("requests/a.req.yaml", approver.Asked[^1].Target);
        // Hộp thoại xác nhận chỉ hiện tên secret, không hiện giá trị.
        Assert.DoesNotContain(approver.Asked, a => a.Detail?.Contains("secret-value") == true);
    }

    [Fact]
    public async Task SendTool_TruncatesLargeBody_AndReportsTests()
    {
        FakeWorkspaceController controller = new()
        {
            LastResult = new RequestRunResult
            {
                Result = new RequestResult { StatusCode = 200, ReasonPhrase = "OK", Body = Encoding.UTF8.GetBytes(new string('a', 500)) },
                Test = new ScriptRunResult { Tests = [new ScriptTestResult("status ok", true), new ScriptTestResult("has id", false, "missing")] },
            },
        };
        SendTools tools = new(controller, new ToolRunner(new FakeChangeApprover(false)));

        using JsonDocument doc = JsonDocument.Parse(await tools.SendRequest("requests/a.req.yaml", max_body_chars: 100));
        JsonElement root = doc.RootElement;

        Assert.Equal(200, root.GetProperty("status_code").GetInt32());
        Assert.Equal("200 OK", root.GetProperty("status").GetString());
        Assert.Equal(100, root.GetProperty("body").GetString()!.Length);
        Assert.Equal(500, root.GetProperty("body_bytes").GetInt32());
        Assert.Contains("truncated", root.GetProperty("body_note").GetString());
        Assert.False(root.GetProperty("passed").GetBoolean());
        Assert.Equal(2, root.GetProperty("tests").GetArrayLength());
    }

    [Fact]
    public async Task SendTool_BinaryBody_IsOmittedWithNote()
    {
        FakeWorkspaceController controller = new()
        {
            LastResult = new RequestRunResult { Result = new RequestResult { StatusCode = 200, Body = [0xFF, 0xFE, 0x00, 0xC3] } },
        };
        WorkspaceReadTools tools = new(controller, new ToolRunner(new FakeChangeApprover(false)));

        using JsonDocument doc = JsonDocument.Parse(await tools.GetLastResponse("requests/a.req.yaml"));

        Assert.False(doc.RootElement.TryGetProperty("body", out _));
        Assert.Contains("Binary", doc.RootElement.GetProperty("body_note").GetString());
    }

    [Fact]
    public async Task GitDiff_TruncatesToMaxChars()
    {
        GitTools tools = new(new FakeWorkspaceController(), new ToolRunner(new FakeChangeApprover(false)));

        using JsonDocument doc = JsonDocument.Parse(await tools.GitDiff(max_chars: 10));

        Assert.Equal(10, doc.RootElement.GetProperty("diff").GetString()!.Length);
        Assert.True(doc.RootElement.GetProperty("truncated").GetBoolean());
    }
}
