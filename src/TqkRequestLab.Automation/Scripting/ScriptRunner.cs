using System.Text.Json.Nodes;
using Jint;
using Jint.Native;
using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.Scripting;

/// <summary>
/// Chạy script pre-request/test bằng Jint. Mỗi lần chạy một engine mới, không bật CLR interop
/// (script chỉ thấy đối tượng <c>trl</c> và <c>console</c>), có giới hạn thời gian/bộ nhớ/số lệnh/độ sâu đệ quy.
/// API cho script:
/// <list type="bullet">
/// <item><c>trl.variables.get/set/has/unset</c>: biến chạy (ưu tiên cao nhất, sống suốt phiên/lượt chạy collection); <c>get</c> còn đọc được biến workspace/environment.</item>
/// <item><c>trl.request</c>: <c>method, url, headers, body</c>... sửa được trong pre-request.</item>
/// <item><c>trl.response</c>: <c>status, statusText, ok, headers, body, time, json()</c> (chỉ có ở script test).</item>
/// <item><c>trl.test(name, fn)</c>, <c>trl.expect(x).toBe/toEqual/toBeTruthy/toBeFalsy/toContain/toBeGreaterThan/toBeLessThan/toHaveProperty</c>, có <c>.not</c>.</item>
/// </list>
/// </summary>
public class ScriptRunner
{
    private const string Prelude = """
        var trl = (function () {
          function fmt(v) { try { return JSON.stringify(v); } catch (e) { return String(v); } }
          function expect(actual) {
            function make(negate) {
              function check(ok, message) { if (negate ? ok : !ok) throw new Error((negate ? 'not: ' : '') + message); }
              return {
                toBe: function (e) { check(actual === e, 'expected ' + fmt(actual) + ' to be ' + fmt(e)); },
                toEqual: function (e) { check(fmt(actual) === fmt(e), 'expected ' + fmt(actual) + ' to equal ' + fmt(e)); },
                toBeTruthy: function () { check(!!actual, 'expected ' + fmt(actual) + ' to be truthy'); },
                toBeFalsy: function () { check(!actual, 'expected ' + fmt(actual) + ' to be falsy'); },
                toContain: function (e) { check(actual != null && actual.indexOf(e) >= 0, 'expected ' + fmt(actual) + ' to contain ' + fmt(e)); },
                toBeGreaterThan: function (e) { check(actual > e, 'expected ' + fmt(actual) + ' to be greater than ' + fmt(e)); },
                toBeLessThan: function (e) { check(actual < e, 'expected ' + fmt(actual) + ' to be less than ' + fmt(e)); },
                toHaveProperty: function (k) { check(actual != null && Object.prototype.hasOwnProperty.call(actual, k), 'expected ' + fmt(actual) + ' to have property ' + fmt(k)); },
                get not() { return make(!negate); }
              };
            }
            return make(false);
          }
          var api = {
            variables: {
              get: function (n) { var v = __trlGetVar(String(n)); return v === null ? undefined : v; },
              set: function (n, v) { __trlSetVar(String(n), v === undefined || v === null ? '' : (typeof v === 'object' ? JSON.stringify(v) : String(v))); },
              has: function (n) { return __trlGetVar(String(n)) !== null; },
              unset: function (n) { __trlUnsetVar(String(n)); }
            },
            request: JSON.parse(__trlRequest),
            test: function (name, fn) {
              try { fn(); __trlTest(String(name), true, null); }
              catch (e) { __trlTest(String(name), false, String(e && e.message !== undefined ? e.message : e)); }
            },
            expect: expect
          };
          if (__trlResponse !== null) {
            api.response = JSON.parse(__trlResponse);
            api.response.json = function () { return JSON.parse(this.body); };
          }
          return api;
        })();
        var console = { log: function () { __trlLog(Array.prototype.map.call(arguments, function (a) { return typeof a === 'string' ? a : JSON.stringify(a); }).join(' ')); } };
        console.info = console.warn = console.error = console.log;
        """;

    private readonly ScriptEngineOptions _options;

    public ScriptRunner(ScriptEngineOptions? options = null)
    {
        _options = options ?? new ScriptEngineOptions();
    }

    /// <summary>Chạy script trước khi gửi; thay đổi trên <c>trl.request</c> được chép vào <paramref name="request"/> (bản sao đang gửi).</summary>
    /// <param name="runtimeVariables">Biến chạy, bị <c>trl.variables.set</c> sửa trực tiếp.</param>
    public ScriptRunResult RunPreRequest(string? script, RequestItem request, IDictionary<string, string> runtimeVariables,
        IVariableResolver variables, CancellationToken cancellationToken = default)
        => Run(script, request, null, runtimeVariables, variables, applyRequest: true, cancellationToken);

    /// <summary>Chạy script test với <c>trl.response</c> lấy từ <paramref name="response"/>.</summary>
    public ScriptRunResult RunTest(string? script, RequestItem request, RequestResult response, IDictionary<string, string> runtimeVariables,
        IVariableResolver variables, CancellationToken cancellationToken = default)
        => Run(script, request, response, runtimeVariables, variables, applyRequest: false, cancellationToken);

    private ScriptRunResult Run(string? script, RequestItem request, RequestResult? response, IDictionary<string, string> runtimeVariables,
        IVariableResolver variables, bool applyRequest, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(script)) return ScriptRunResult.Empty;
        List<ScriptTestResult> tests = new();
        List<string> logs = new();
        string? error = null;

        using Engine engine = new(o => o
            .TimeoutInterval(_options.Timeout)
            .LimitMemory(_options.MemoryLimitBytes)
            .MaxStatements(_options.MaxStatements)
            .LimitRecursion(_options.RecursionLimit)
            .CancellationToken(cancellationToken)
            .Strict(false));
        engine.SetValue("__trlGetVar", new Func<string, string?>(n =>
            runtimeVariables.TryGetValue(n, out string? v) ? v : variables.TryGetValue(n, out string w) ? variables.Resolve(w) : null));
        engine.SetValue("__trlSetVar", new Action<string, string>((n, v) => runtimeVariables[n] = v));
        engine.SetValue("__trlUnsetVar", new Action<string>(n => runtimeVariables.Remove(n)));
        engine.SetValue("__trlTest", new Action<string, bool, string?>((n, ok, e) => tests.Add(new ScriptTestResult(n, ok, e))));
        engine.SetValue("__trlLog", new Action<string>(logs.Add));
        engine.SetValue("__trlRequest", ScriptRequestMapper.ToJson(request).ToJsonString());
        engine.SetValue("__trlResponse", response is null ? JsValue.Null : ScriptRequestMapper.ToJson(response).ToJsonString());

        try
        {
            engine.Execute(Prelude);
            engine.Execute(script);
            if (applyRequest)
            {
                string json = engine.Evaluate("JSON.stringify(trl.request)").AsString();
                if (JsonNode.Parse(json) is JsonObject o) ScriptRequestMapper.Apply(request, o);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Jint.Runtime.ExecutionCanceledException)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex)
        {
            error = ex switch
            {
                TimeoutException => $"Script timed out after {_options.Timeout.TotalSeconds:0.#}s.",
                Jint.Runtime.MemoryLimitExceededException => "Script exceeded the memory limit.",
                Jint.Runtime.StatementsCountOverflowException => "Script exceeded the statement limit.",
                _ => ex.Message,
            };
        }
        return new ScriptRunResult { Tests = tests, Logs = logs, Error = error };
    }
}
