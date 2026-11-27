using TqkRequestLab.Automation.Models;
using TqkRequestLab.Automation.OAuth2;
using TqkRequestLab.Automation.OAuth2.Models;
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

        // Jint chạy đồng bộ (có thể tới vài giây với giới hạn mặc định): đẩy khỏi UI thread.
        ScriptRunResult pre = await Task.Run(() => _scripts.RunPreRequest(request.Scripts.PreRequest, request, runtimeVariables, context.Variables, cancellationToken), cancellationToken);
        if (pre.Error is not null)
            return new RequestRunResult { Result = new RequestResult { Error = "Pre-request script failed: " + pre.Error }, PreRequest = pre };

        OAuth2Authorization? authorization = null;
        if (_authorizer is not null)
        {
            try
            {
                authorization = await _authorizer.AuthorizeAsync(context, cancellationToken);
            }
            catch (OAuth2Exception ex)
            {
                return new RequestRunResult { Result = new RequestResult { Error = "OAuth2: " + ex.Message }, PreRequest = pre };
            }
        }

        RequestResult result = await SendAsync(context, send, cancellationToken);
        // Chỉ thử lại với request một lượt (HTTP, GraphQL): kết nối sống do phía gọi đưa vào (send) không gắn lại token được,
        // còn stream (SSE, WebSocket) đã đẩy tin qua OnMessage, gửi lại sẽ ghi log hai lần.
        if (authorization is not null && result.StatusCode == 401 && send is null && request is HttpRequestItem or GraphQlRequestItem)
        {
            // Token bị thu hồi trước hạn: bỏ token cache, refresh/xin mới rồi gửi lại đúng một lần.
            try
            {
                await _authorizer!.RenewAsync(context, authorization, cancellationToken);
            }
            catch (OAuth2Exception ex)
            {
                return new RequestRunResult { Result = new RequestResult { Error = "OAuth2: " + ex.Message }, PreRequest = pre };
            }
            result = await SendAsync(context, send, cancellationToken);
        }

        ScriptRunResult test = await Task.Run(() => _scripts.RunTest(request.Scripts.Test, request, result, runtimeVariables, context.Variables, cancellationToken), cancellationToken);
        return new RequestRunResult { Result = result, PreRequest = pre, Test = test };
    }

    private async Task<RequestResult> SendAsync(RequestExecutionContext context,
        Func<RequestExecutionContext, CancellationToken, Task<RequestResult>>? send, CancellationToken cancellationToken)
    {
        if (send is not null) return await send(context, cancellationToken);
        IRequestExecutor? executor = _executorFor(context.Request);
        return executor is null
            ? new RequestResult { Error = $"Request kind '{context.Request.Kind}' cannot be run here." }
            : await executor.ExecuteAsync(context, cancellationToken);
    }
}
