using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;

namespace TqkRequestLab.McpHost.Tools;

/// <summary>
/// Phần chung của mọi tool: chạy thao tác, trả kết quả dạng JSON (snake_case), đổi lỗi thành <see cref="McpException"/>
/// để AI đọc được lời báo, và hỏi <see cref="IChangeApprover"/> trước các thao tác thay đổi workspace/git.
/// </summary>
public class ToolRunner
{
    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    private readonly IChangeApprover _approver;

    public ToolRunner(IChangeApprover approver)
    {
        _approver = approver;
    }

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, _json);

    public async Task<string> RunAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return ToJson(await action());
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or McpException))
        {
            throw new McpException(ex is WorkspaceOperationException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}", ex);
        }
    }

    /// <summary>Như <see cref="RunAsync{T}"/> nhưng hỏi người dùng trước; bị từ chối thì báo lỗi cho AI, không làm gì.</summary>
    public Task<string> RunChangeAsync<T>(ChangeRequest change, Func<Task<T>> action, CancellationToken cancellationToken)
        => RunAsync(() => ApproveThenRunAsync(change, action, cancellationToken));

    /// <summary>Hỏi người dùng rồi chạy <paramref name="action"/>; dùng bên trong <see cref="RunAsync{T}"/> khi cần làm gì đó trước lúc hỏi.</summary>
    /// <exception cref="WorkspaceOperationException">Người dùng từ chối.</exception>
    /// <exception cref="OperationCanceledException">AI huỷ lời gọi trong lúc chờ duyệt.</exception>
    public async Task<T> ApproveThenRunAsync<T>(ChangeRequest change, Func<Task<T>> action, CancellationToken cancellationToken)
    {
        if (!await _approver.ApproveAsync(change, cancellationToken))
            throw new WorkspaceOperationException("The user declined this change.");
        // Hộp thoại có thể mở lâu: client đã huỷ trong lúc đó thì không áp thay đổi nữa.
        cancellationToken.ThrowIfCancellationRequested();
        return await action();
    }
}
