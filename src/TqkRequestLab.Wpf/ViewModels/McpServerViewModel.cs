using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.McpHost;
using TqkRequestLab.McpHost.Models;
using TqkRequestLab.Wpf.Enums;
using TqkRequestLab.Wpf.Helpers;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;
using TqkRequestLab.Wpf.Settings.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Mục cài đặt MCP server nhúng: bật/tắt, cổng, token, hỏi trước khi AI thay đổi. Đổi gì áp ngay (bật/tắt/khởi động lại) và lưu vào settings.json.
/// Sở hữu và dispose <see cref="McpHostServer"/>. Start/stop chạy lần lượt trên UI thread.
/// </summary>
public partial class McpServerViewModel : ObservableObject, IDisposable
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;
    private static readonly TimeSpan _shutdownTimeout = TimeSpan.FromSeconds(5);

    private readonly SettingsViewModel _settings;
    private readonly IDialogService _dialogs;
    private readonly McpHostServer _server;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _error;
    private bool _disposed;

    public McpServerViewModel(SettingsViewModel settings, IDialogService dialogs, McpHostServer server)
    {
        _settings = settings;
        _dialogs = dialogs;
        _server = server;
        if (string.IsNullOrWhiteSpace(Config.Token))
        {
            Config.Token = McpHostServer.GenerateToken();
            _settings.SaveSettings();
        }
        _isEnabled = Config.Enabled;
        _askBeforeChanges = Config.AskBeforeChanges;
        _portText = Config.Port.ToString(CultureInfo.InvariantCulture);
        _loc.CultureChanged += OnCultureChanged;
    }

    private McpServerSettings Config => _settings.Values.Mcp;

    [ObservableProperty] private bool _isEnabled;
    [ObservableProperty] private bool _askBeforeChanges;
    [ObservableProperty] private string _portText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TokenDisplay))]
    [NotifyPropertyChangedFor(nameof(ConfigCommandDisplay))]
    private bool _showToken;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private McpServerState _state;

    public bool IsRunning => State == McpServerState.Running;

    public bool HasError => State == McpServerState.Error;

    public string StatusText => State switch
    {
        McpServerState.Running => _loc.Format("Mcp.StatusRunning", _server.Endpoint?.ToString() ?? string.Empty),
        McpServerState.Starting => _loc["Mcp.StatusStarting"],
        McpServerState.Error => _loc.Format("Mcp.StatusError", _error ?? string.Empty),
        _ => _loc["Mcp.StatusStopped"],
    };

    public string TokenDisplay => ShowToken ? Config.Token! : new string('•', 24);

    /// <summary>Lệnh thêm server vào Claude Code (token thật, để chép).</summary>
    public string ConfigCommand => BuildCommand(Config.Token!);

    public string ConfigCommandDisplay => BuildCommand(TokenDisplay);

    private string BuildCommand(string token)
        => $"claude mcp add --transport http trl http://127.0.0.1:{Config.Port.ToString(CultureInfo.InvariantCulture)}{McpHostServer.EndpointPath} --header \"Authorization: Bearer {token}\"";

    partial void OnIsEnabledChanged(bool value)
    {
        Config.Enabled = value;
        _settings.SaveSettings();
        _ = ApplyAsync();
    }

    partial void OnAskBeforeChangesChanged(bool value)
    {
        Config.AskBeforeChanges = value;
        _settings.SaveSettings();
    }

    partial void OnPortTextChanged(string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is < 1 or > 65535)
        {
            _error = _loc["Mcp.InvalidPort"];
            State = McpServerState.Error;
            OnPropertyChanged(nameof(StatusText));
            return;
        }
        if (port == Config.Port && State != McpServerState.Error) return;
        Config.Port = port;
        _settings.SaveSettings();
        OnPropertyChanged(nameof(ConfigCommandDisplay));
        _ = ApplyAsync();
    }

    [RelayCommand]
    private void CopyToken() => _dialogs.SetClipboardText(Config.Token!);

    [RelayCommand]
    private void CopyConfig() => _dialogs.SetClipboardText(ConfigCommand);

    /// <summary>Sinh token mới; client đang dùng token cũ bị từ chối ngay (server khởi động lại nếu đang chạy).</summary>
    [RelayCommand]
    private async Task RegenerateTokenAsync()
    {
        if (!_dialogs.Confirm(_loc["Mcp.ConfirmRegenerate"])) return;
        Config.Token = McpHostServer.GenerateToken();
        _settings.SaveSettings();
        OnPropertyChanged(nameof(TokenDisplay));
        OnPropertyChanged(nameof(ConfigCommandDisplay));
        await ApplyAsync();
    }

    /// <summary>Lúc mở app: bật server nếu cài đặt đang bật.</summary>
    public Task StartIfEnabledAsync() => Config.Enabled ? ApplyAsync() : Task.CompletedTask;

    /// <summary>Đưa server về đúng cài đặt hiện tại (bật thì khởi động lại theo cổng/token mới, tắt thì dừng). Lỗi hiện ở <see cref="StatusText"/>.</summary>
    private async Task ApplyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed) return;
            if (!Config.Enabled)
            {
                await _server.StopAsync();
                State = McpServerState.Stopped;
                return;
            }
            State = McpServerState.Starting;
            await _server.StartAsync(new McpHostOptions { Port = Config.Port, Token = Config.Token! });
            State = McpServerState.Running;
        }
        catch (IOException ex)
        {
            _error = _loc.Format("Mcp.PortInUse", Config.Port, ex.Message);
            State = McpServerState.Error;
        }
        catch (Exception ex) when (!ExceptionHelper.IsFatal(ex))
        {
            _error = ex.Message;
            State = McpServerState.Error;
        }
        finally
        {
            _gate.Release();
            OnPropertyChanged(nameof(StatusText));
        }
    }

    private void OnCultureChanged()
    {
        OnPropertyChanged(nameof(StatusText));
    }

    /// <summary>
    /// Dừng server lúc thoát app. Đóng cửa sổ là đường đồng bộ (Closing không chờ được async) nên chờ có hạn,
    /// chạy trên thread pool để continuation không cần UI thread đang bị chặn ở đây.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _loc.CultureChanged -= OnCultureChanged;
        try { Task.Run(() => _server.DisposeAsync().AsTask()).Wait(_shutdownTimeout); }
        catch (AggregateException) { }
    }
}
