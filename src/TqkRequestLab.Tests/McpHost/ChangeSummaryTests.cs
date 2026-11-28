using System.Text;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Importers;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Enums;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.McpHost.Tools;

namespace TqkRequestLab.Tests.McpHost;

/// <summary>Nội dung hộp thoại xác nhận thay đổi của AI, huỷ trong lúc chờ duyệt, và chép lại biến runtime khi gửi chồng nhau.</summary>
public class ChangeSummaryTests
{
    [Fact]
    public void YamlDiff_ShowsOnlyChangedLines_Capped()
    {
        Assert.Equal("-url: a\n+url: b", ChangeSummary.YamlDiff("kind: http\nurl: a\n", "kind: http\r\nurl: b\r\n"));
        Assert.Null(ChangeSummary.YamlDiff("kind: http\n", "kind: http\r\n"));

        string many = ChangeSummary.YamlDiff("", string.Join("\n", Enumerable.Range(0, 30).Select(i => $"k{i}: v")))!;
        Assert.Equal(ChangeSummary.MaxDiffLines + 1, many.Split('\n').Length);
        Assert.EndsWith("(+18 more lines)", many);
    }

    [Fact]
    public void Import_ReportsFormatAndRequestCount()
        => Assert.Equal("curl: 1 request(s)", ChangeSummary.Import(new ImportFormatRegistry(), "curl http://x", null));

    [Fact]
    public void Sanitize_StripsControlAndBidiChars_AndCaps()
    {
        Assert.Equal("a bc", ChangeSummary.Sanitize("a\nb\u202Ec\u0007", 100, false));
        Assert.Equal("a" + Environment.NewLine + "b", ChangeSummary.Sanitize("a\r\nb", 100, true));
        Assert.Equal("abc…", ChangeSummary.Sanitize("abcdef", 3, false));
    }

    [Fact]
    public void Cut_DoesNotSplitSurrogatePair()
    {
        string text = "ab\U0001F600cd"; // a b [high low] c d
        Assert.Equal("ab…", ChangeSummary.Cut(text, 3));
        Assert.Equal("ab\U0001F600…", ChangeSummary.Cut(text, 4));
        Assert.Equal("ab", ChangeSummary.Take(text, 3));
    }

    [Fact]
    public void ResponseBody_TruncationDoesNotSplitSurrogatePair()
    {
        RunResultMapper mapper = new(3);
        ResponseInfo info = mapper.ToResponse(new RequestRunResult
        {
            Result = new RequestResult { StatusCode = 200, Body = Encoding.UTF8.GetBytes("ab\U0001F600cd") },
        });
        Assert.Equal("ab", info.Body);
    }

    [Fact]
    public void FileList_IsCapped()
    {
        string list = ChangeSummary.FileList(Enumerable.Range(0, 25).Select(i => $"f{i}").ToList());
        Assert.StartsWith("f0, f1", list);
        Assert.EndsWith("(+5 more)", list);
    }

    [Fact]
    public async Task UpdateRequest_ConfirmationShowsYamlChanges()
    {
        FakeChangeApprover approver = new(true);
        await new EditTools(new FakeWorkspaceController(), new ToolRunner(approver)).UpdateRequest("requests/a.req.yaml", "kind: http\nname: B\n");

        ChangeRequest asked = Assert.Single(approver.Asked);
        Assert.Equal("-name: A\n+name: B", asked.Detail);
    }

    [Fact]
    public async Task CancelledWhileWaitingForApproval_DoesNotApply()
    {
        FakeWorkspaceController controller = new();
        using CancellationTokenSource cts = new();
        ToolRunner runner = new(new CancellingApprover(cts));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new EditTools(controller, runner).DeleteRequest("requests/a.req.yaml", cts.Token));
        Assert.Empty(controller.Calls);
    }

    [Fact]
    public void RuntimeMerge_KeepsKeysChangedByAnotherRun()
    {
        Dictionary<string, string> shared = new() { ["a"] = "1", ["b"] = "1", ["c"] = "1" };
        Dictionary<string, string> start = new(shared);
        Dictionary<string, string> end = new(start) { ["a"] = "2" };
        end.Remove("c");
        // Lần chạy khác kết thúc trước: đặt b và thêm d.
        shared["b"] = "other";
        shared["d"] = "other";

        RuntimeVariableMerge.Apply(start, end, shared);

        Assert.Equal(new Dictionary<string, string> { ["a"] = "2", ["b"] = "other", ["d"] = "other" }, shared);
    }

    /// <summary>Duyệt, nhưng client huỷ lời gọi trong lúc hộp thoại đang mở.</summary>
    private sealed class CancellingApprover(CancellationTokenSource cts) : IChangeApprover
    {
        public Task<bool> ApproveAsync(ChangeRequest change, CancellationToken cancellationToken)
        {
            cts.Cancel();
            return Task.FromResult(change.Kind == ChangeKind.DeleteRequest);
        }
    }
}
