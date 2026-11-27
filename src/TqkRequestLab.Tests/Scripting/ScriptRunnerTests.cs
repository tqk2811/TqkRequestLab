using System.Text;
using TqkRequestLab.Automation;
using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.Scripting;
using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Storage;

namespace TqkRequestLab.Tests.Scripting;

public class ScriptRunnerTests
{
    private static VariableResolver Vars(params (string, string)[] values)
        => new([values.ToDictionary(x => x.Item1, x => x.Item2)]);

    [Fact]
    public void PreRequest_EditsRequest_AndSetsVariables()
    {
        Dictionary<string, string> runtime = new();
        HttpRequestItem request = new() { Name = "r", Url = "{{base}}/a", Headers = { ["X-A"] = "1" } };
        ScriptRunResult result = new ScriptRunner().RunPreRequest("""
            trl.request.url = trl.request.url + '?q=' + trl.variables.get('base');
            trl.request.headers['X-B'] = '2';
            trl.request.method = 'POST';
            trl.variables.set('counter', 3);
            console.log('hello', {a: 1});
            """, request, runtime, Vars(("base", "http://x")));

        Assert.Null(result.Error);
        Assert.Equal("{{base}}/a?q=http://x", request.Url);
        Assert.Equal("POST", request.Method);
        Assert.Equal("2", request.Headers["X-B"]);
        Assert.Equal("3", runtime["counter"]);
        Assert.Equal(["hello {\"a\":1}"], result.Logs);
    }

    [Fact]
    public void Test_ReportsPassAndFail_WithExpect()
    {
        RequestResult response = new()
        {
            StatusCode = 201,
            Headers = [new ResponseHeader("Content-Type", "application/json")],
            Body = Encoding.UTF8.GetBytes("{\"id\":7,\"tags\":[\"a\"]}"),
        };
        ScriptRunResult result = new ScriptRunner().RunTest("""
            trl.test('status', () => trl.expect(trl.response.status).toBe(201));
            trl.test('json', () => { const b = trl.response.json(); trl.expect(b.id).toBe(7); trl.expect(b.tags).toContain('a'); trl.expect(b).toHaveProperty('id'); });
            trl.test('header', () => trl.expect(trl.response.headers['content-type']).toContain('json'));
            trl.test('fails', () => trl.expect(1).not.toBe(1));
            """, new HttpRequestItem { Name = "r" }, response, new Dictionary<string, string>(), Vars());

        Assert.Null(result.Error);
        Assert.Equal([true, true, true, false], result.Tests.Select(t => t.Passed));
        Assert.Contains("not:", result.Tests[3].Error);
    }

    [Fact]
    public void InfiniteLoop_StopsByTimeout()
    {
        ScriptRunner runner = new(new ScriptEngineOptions { Timeout = TimeSpan.FromMilliseconds(200), MaxStatements = int.MaxValue });
        ScriptRunResult result = runner.RunPreRequest("while (true) {}", new HttpRequestItem { Name = "r" }, new Dictionary<string, string>(), Vars());
        Assert.Contains("timed out", result.Error);
    }

    [Fact]
    public void LargeAllocation_StopsByMemoryLimit()
    {
        ScriptRunner runner = new(new ScriptEngineOptions { MemoryLimitBytes = 4 * 1024 * 1024 });
        ScriptRunResult result = runner.RunPreRequest("var a = []; while (true) a.push('xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx' + a.length);",
            new HttpRequestItem { Name = "r" }, new Dictionary<string, string>(), Vars());
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Script_HasNoClrAccess()
    {
        ScriptRunResult result = new ScriptRunner().RunPreRequest("System.IO.File.Delete('x')", new HttpRequestItem { Name = "r" },
            new Dictionary<string, string>(), Vars());
        Assert.NotNull(result.Error);
    }

    private sealed class EchoExecutor : IRequestExecutor
    {
        public string Kind => HttpRequestItem.KindName;
        public string? SeenUrl;

        public Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default)
        {
            SeenUrl = context.Variables.Resolve(((HttpRequestItem)context.Request).Url);
            return Task.FromResult(new RequestResult { StatusCode = 200, Body = Encoding.UTF8.GetBytes("{\"token\":\"t1\"}") });
        }
    }

    [Fact]
    public async Task Pipeline_RuntimeVariableFromScript_IsUsedBySend_AndTestCanStoreValue()
    {
        EchoExecutor executor = new();
        RequestPipeline pipeline = new(_ => executor, new ScriptRunner(), null);
        HttpRequestItem request = new()
        {
            Name = "r",
            Url = "http://h/{{id}}",
            Scripts = new RequestScripts
            {
                PreRequest = "trl.variables.set('id', '42')",
                Test = "trl.variables.set('token', trl.response.json().token); trl.test('ok', () => trl.expect(trl.response.status).toBe(200));",
            },
        };
        Dictionary<string, string> runtime = new();

        RequestRunResult result = await pipeline.RunAsync(new RequestExecutionContext(request, Vars(("id", "old"))), runtime);

        Assert.Equal("http://h/42", executor.SeenUrl);
        Assert.Equal("t1", runtime["token"]);
        Assert.True(result.Passed);
    }

    [Fact]
    public async Task Pipeline_PreRequestError_DoesNotSend()
    {
        EchoExecutor executor = new();
        RequestPipeline pipeline = new(_ => executor, new ScriptRunner(), null);
        HttpRequestItem request = new() { Name = "r", Scripts = new RequestScripts { PreRequest = "throw new Error('boom')" } };

        RequestRunResult result = await pipeline.RunAsync(new RequestExecutionContext(request, Vars()), new Dictionary<string, string>());

        Assert.Null(executor.SeenUrl);
        Assert.False(result.Passed);
        Assert.Contains("boom", result.Result.Error);
    }

    [Fact]
    public void Scripts_RoundTripAsLiteralBlock()
    {
        using TempDirectory dir = new();
        WorkspaceStore store = new(dir.Path);
        store.Initialize("w");
        Workspace ws = store.Load();
        WorkspaceRequest saved = store.CreateRequest(ws.Requests, new HttpRequestItem
        {
            Name = "s",
            Scripts = new RequestScripts { PreRequest = "a();\nb();\n", Test = "trl.test('x', () => {});\n" },
        });

        string text = File.ReadAllText(saved.FilePath);
        Assert.Contains("preRequest: |", text);
        HttpRequestItem loaded = (HttpRequestItem)store.Load().EnumerateRequests().Single().Request;
        Assert.Equal("a();\nb();\n", loaded.Scripts.PreRequest?.Replace("\r\n", "\n"));
        Assert.Equal("trl.test('x', () => {});\n", loaded.Scripts.Test?.Replace("\r\n", "\n"));
    }
}
