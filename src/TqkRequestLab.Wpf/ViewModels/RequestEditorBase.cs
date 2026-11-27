using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Phần chung của editor request mọi giao thức. Sửa trên field riêng, chỉ ghi vào model khi <see cref="ApplyToModel"/> (lúc lưu/gửi),
/// để nạp lại từ đĩa không làm mất chỗ đang gõ dở. Đổi property bất kỳ (trừ các property trạng thái khai báo ở
/// <see cref="IsTransientProperty"/>) hay sửa dòng trong bảng đã <see cref="TrackRows"/> thì bật <see cref="IsDirty"/>.
/// </summary>
public abstract partial class RequestEditorBase : ObservableObject, IDisposable
{
    private bool _loading;

    protected RequestEditorBase(RequestNodeViewModel node)
    {
        Node = node;
    }

    public RequestNodeViewModel Node { get; }

    public RequestItem RequestModel => Node.Request.Request;

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private bool _isDirty;

    /// <summary>Script JS chạy trước khi gửi (<c>scripts.preRequest</c>).</summary>
    [ObservableProperty] private string _preRequestScript = string.Empty;

    /// <summary>Script JS chạy sau khi nhận response (<c>scripts.test</c>).</summary>
    [ObservableProperty] private string _testScript = string.Empty;

    public void LoadFromModel()
    {
        _loading = true;
        try
        {
            Name = RequestModel.Name;
            PreRequestScript = RequestModel.Scripts.PreRequest ?? string.Empty;
            TestScript = RequestModel.Scripts.Test ?? string.Empty;
            LoadCore();
            IsDirty = false;
        }
        finally
        {
            _loading = false;
        }
    }

    public void ApplyToModel()
    {
        if (!string.IsNullOrWhiteSpace(Name)) RequestModel.Name = Name.Trim();
        RequestModel.Scripts = new RequestScripts { PreRequest = NullIfEmpty(PreRequestScript), Test = NullIfEmpty(TestScript) };
        ApplyCore();
    }

    protected abstract void LoadCore();

    protected abstract void ApplyCore();

    /// <summary>Property chỉ là trạng thái giao diện, đổi không tính là sửa request.</summary>
    protected virtual bool IsTransientProperty(string? name) => false;

    protected bool IsLoading => _loading;

    protected void TrackRows(ObservableCollection<KeyValueRowViewModel> rows) => rows.CollectionChanged += OnRowsChanged;

    protected static void FillRows(ObservableCollection<KeyValueRowViewModel> rows, IReadOnlyDictionary<string, string> values)
    {
        rows.Clear();
        foreach ((string k, string v) in values) rows.Add(new KeyValueRowViewModel { Key = k, Value = v });
    }

    protected static Dictionary<string, string> ReadRows(IEnumerable<KeyValueRowViewModel> rows)
    {
        Dictionary<string, string> dict = new();
        foreach (KeyValueRowViewModel row in rows)
            if (!string.IsNullOrWhiteSpace(row.Key)) dict[row.Key.Trim()] = row.Value ?? string.Empty;
        return dict;
    }

    protected static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName != nameof(IsDirty) && !IsTransientProperty(e.PropertyName))
            IsDirty = true;
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (KeyValueRowViewModel row in e.NewItems) row.PropertyChanged += OnRowChanged;
        if (e.OldItems is not null)
            foreach (KeyValueRowViewModel row in e.OldItems) row.PropertyChanged -= OnRowChanged;
        if (e.Action == NotifyCollectionChangedAction.Reset && sender is IEnumerable<KeyValueRowViewModel> all)
            foreach (KeyValueRowViewModel row in all) row.PropertyChanged += OnRowChanged;
        if (!_loading) IsDirty = true;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_loading) IsDirty = true;
    }

    /// <summary>Editor giữ tài nguyên (vd kết nối MCP) thì giải phóng ở đây; gọi khi rời request.</summary>
    public virtual void Dispose()
    {
    }

    /// <summary>Lúc đóng cửa sổ: giải phóng như <see cref="Dispose"/> nhưng trả task để phía gọi chờ (có hạn) việc đóng kết nối xong.</summary>
    public virtual Task ShutdownAsync()
    {
        Dispose();
        return Task.CompletedTask;
    }
}
