using System.Windows.Threading;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Interfaces;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.Settings.Models;

namespace TqkRequestLab.Wpf.Services;

/// <summary>
/// Hỏi người dùng (hộp thoại Có/Không trên UI thread) trước khi AI thay đổi workspace, nếu bật <see cref="McpServerSettings.AskBeforeChanges"/>.
/// Nhiều yêu cầu cùng lúc thì hỏi lần lượt từng cái. Không sở hữu đối tượng nào.
/// </summary>
public class McpChangeApprover : IChangeApprover
{
    public const int MaxTargetChars = 600;
    public const int MaxDetailChars = 2000;

    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    private readonly UserSettings _settings;
    private readonly IDialogService _dialogs;
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public McpChangeApprover(UserSettings settings, IDialogService dialogs, Dispatcher dispatcher)
    {
        _settings = settings;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
    }

    public async Task<bool> ApproveAsync(ChangeRequest change, CancellationToken cancellationToken)
    {
        if (!_settings.Mcp.AskBeforeChanges) return true;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            bool approved = await _dispatcher.InvokeAsync(() => _dialogs.Confirm(Describe(change)), DispatcherPriority.Normal, cancellationToken);
            // AI đã huỷ lời gọi trong lúc hộp thoại mở: không áp thay đổi.
            cancellationToken.ThrowIfCancellationRequested();
            return approved;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Câu hỏi xác nhận đã dịch: khoá <c>Mcp.Change.&lt;Kind&gt;</c> nhận <c>{0}</c> = đối tượng bị đổi.
    /// Chuỗi do AI đưa vào được làm sạch: <see cref="ChangeRequest.Target"/> bỏ mọi ký tự điều khiển kể cả xuống dòng (không giả được
    /// dòng chữ của app), <see cref="ChangeRequest.Detail"/> chỉ giữ xuống dòng; cả hai bị cắt độ dài.
    /// </summary>
    public static string Describe(ChangeRequest change)
    {
        string action = _loc.Format("Mcp.Change." + change.Kind, ChangeSummary.Sanitize(change.Target, MaxTargetChars, false));
        string detail = string.IsNullOrWhiteSpace(change.Detail) ? string.Empty : Environment.NewLine + ChangeSummary.Sanitize(change.Detail, MaxDetailChars, true);
        return _loc["Mcp.ConfirmPrefix"] + Environment.NewLine + Environment.NewLine + action + detail;
    }

}
