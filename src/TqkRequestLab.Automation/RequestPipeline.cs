using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.OAuth2;
using TqkRequestLab.Automation.Scripting;
using TqkRequestLab.Automation.Scripting.Models;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;

namespace TqkRequestLab.Automation;

/// <summary>
/// Các bước gửi một request dùng chung cho app, runner và CLI:
/// script pre-request → lấy token OAuth2 → gửi bằng executor → script test.
/// Không sở hữu executor/authorizer nhận vào.
/// </summary>
public class RequestPipeline
{
    private readonly Func<RequestItem, IRequestExecutor?> _executorFor;
    private readonly ScriptRunner _scripts;
    private readonly OAuth2RequestAuthorizer? _authorizer;

    /// <param name="executorFor">Executor cho một request; null nếu kind không chạy được.</param>
    /// <param name="authorizer">null thì auth OAuth2 bị bỏ qua (request gửi không có token).</param>
    public RequestPipeline(Func<RequestItem, IRequestExecutor?> executorFor, ScriptRunner scripts, OAuth2RequestAuthorizer? authorizer)
    {
        _executorFor = executorFor;
        _scripts = scripts;
        _authorizer = authorizer;
    }

    /// <param name="context">Kết quả của <see cref="RequestContextBuilder"/>; <see cref="RequestExecutionContext.Request"/> là bản sao, bị sửa tại chỗ.</param>
    /// <param name="runtimeVariables">Biến chạy (script đặt), ưu tiên cao nhất; giữ qua nhiều request của cùng phiên/lượt chạy.</param>
    /// <param name="send">Thay cho executor mặc định (vd MCP dùng kết nối sống của editor).</param>
    public async Task<RequestRunResult> RunAsync(RequestExecutionContext context, IDictionary<string, string> runtimeVariables,
        Func<RequestExecutionContext, CancellationToken, Task<RequestResult>>? send = null, CancellationToken cancellationToken = default)
    {
        if (context.Variables is VariableResolver resolver && runtimeVariables is IReadOnlyDictionary<string, string> top)
            context = context with { Variables = resolver.WithTopScope(top) };
        RequestItem request = context.Request;

        ScriptRunResult pre = _scripts.RunPreRequest(request.Scripts.PreRequest, request, runtimeVariables, context.Variables, cancellationToken);
        if (pre.Error is not null)
            return new RequestRunResult { Result = new RequestResult { Error = "Pre-request script failed: " + pre.Error }, PreRequest = pre };

        if (_authorizer is not null)
        {
            try
            {
                await _authorizer.AuthorizeAsync(context, cancellationToken);
            }
            catch (OAuth2Exception ex)
            {
                return new RequestRunResult { Result = new RequestResult { Error = "OAuth2: " + ex.Message }, PreRequest = pre };
            }
        }

        RequestResult result;
        if (send is not null)
        {
            result = await send(context, cancellationToken);
        }
        else
        {
            IRequestExecutor? executor = _executorFor(request);
            result = executor is null
                ? new RequestResult { Error = $"Request kind '{request.Kind}' cannot be run here." }
                : await executor.ExecuteAsync(context, cancellationToken);
        }

        ScriptRunResult test = _scripts.RunTest(request.Scripts.Test, request, result, runtimeVariables, context.Variables, cancellationToken);
        return new RequestRunResult { Result = result, PreRequest = pre, Test = test };
    }
}
