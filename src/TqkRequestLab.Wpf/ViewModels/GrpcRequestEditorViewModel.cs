using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grpc.Core;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.Grpc;
using TqkRequestLab.Protocols.Grpc.Codec;
using TqkRequestLab.Protocols.Grpc.Models;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Bản sửa của request gRPC: địa chỉ, nguồn descriptor, service/method (chọn sau khi nạp schema), body JSON, metadata.
/// Nạp schema dùng chính <see cref="GrpcRequestExecutor"/> với bản nháp hiện tại nên kết quả khớp lúc gửi.
/// </summary>
public partial class GrpcRequestEditorViewModel : RequestEditorBase
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    public static IReadOnlyList<GrpcDescriptorSource> Sources { get; } = Enum.GetValues<GrpcDescriptorSource>();

    private readonly IEditorHost _host;
    private readonly GrpcRequestExecutor _executor;
    private GrpcSchema? _schema;

    /// <param name="executor">Dùng chung với cửa sổ chính; editor không dispose.</param>
    public GrpcRequestEditorViewModel(RequestNodeViewModel node, IEditorHost host, GrpcRequestExecutor executor)
        : base(node)
    {
        _host = host;
        _executor = executor;
        TrackRows(Metadata);
        LoadFromModel();
        _loc.CultureChanged += RefreshTexts;
    }

    public override void Dispose() => _loc.CultureChanged -= RefreshTexts;

    public GrpcRequestItem Model => (GrpcRequestItem)RequestModel;

    public ObservableCollection<KeyValueRowViewModel> Metadata { get; } = new();

    public ObservableCollection<SelectableItemViewModel> ProtoFiles { get; } = new();

    public ObservableCollection<string> Services { get; } = new();

    public ObservableCollection<string> Methods { get; } = new();

    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private GrpcDescriptorSource _source;
    [ObservableProperty] private string _service = string.Empty;
    [ObservableProperty] private string _method = string.Empty;
    [ObservableProperty] private string _body = "{}";
    [ObservableProperty] private bool _ignoreCertificateErrors;
    [ObservableProperty] private string _deadlineText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadSchemaCommand))]
    private bool _isLoadingSchema;

    [ObservableProperty] private string _schemaStatus = string.Empty;
    [ObservableProperty] private string _methodTypeText = string.Empty;

    public bool IsProtoFiles => Source == GrpcDescriptorSource.ProtoFiles;

    /// <summary>Method hiện tại theo schema đã nạp; null nếu chưa nạp hoặc không tìm thấy.</summary>
    public GrpcMethodInfo? CurrentMethod => _schema?.FindMethod(Service, Method);

    protected override bool IsTransientProperty(string? name) => name is nameof(IsLoadingSchema) or nameof(SchemaStatus)
        or nameof(MethodTypeText) or nameof(IsProtoFiles) or nameof(CurrentMethod);

    protected override void LoadCore()
    {
        GrpcRequestItem m = Model;
        Url = m.Url;
        Source = m.Source;
        Service = m.Service;
        Method = m.Method;
        Body = m.Body;
        IgnoreCertificateErrors = m.IgnoreCertificateErrors;
        DeadlineText = m.DeadlineSeconds?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        FillRows(Metadata, m.Metadata);
        RefreshProtoFiles(m.ProtoFiles);
    }

    protected override void ApplyCore() => WriteTo(Model);

    private void WriteTo(GrpcRequestItem m)
    {
        m.Url = Url.Trim();
        m.Source = Source;
        m.ProtoFiles = ProtoFiles.Where(p => p.IsSelected).Select(p => p.Value).ToList();
        m.Service = Service.Trim();
        m.Method = Method.Trim();
        m.Body = Body;
        m.IgnoreCertificateErrors = IgnoreCertificateErrors;
        m.DeadlineSeconds = int.TryParse(DeadlineText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) && d > 0 ? d : null;
        m.Metadata = ReadRows(Metadata);
    }

    /// <summary>Danh sách file <c>.proto</c> trong <c>grpc/protos</c> của workspace, tick theo request; file request trỏ tới mà không còn thì vẫn hiện.</summary>
    private void RefreshProtoFiles(IEnumerable<string> selected)
    {
        foreach (SelectableItemViewModel p in ProtoFiles) p.PropertyChanged -= OnProtoFileChanged;
        ProtoFiles.Clear();
        HashSet<string> chosen = new(selected, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> available = _host.WorkspaceRoot is null
            ? []
            : new ProtoFileLoader(Path.Combine(_host.WorkspaceRoot, GrpcRequestItem.ProtosDirectory)).ListProtoFiles();
        foreach (string file in available) ProtoFiles.Add(new SelectableItemViewModel(file, chosen.Remove(file)));
        foreach (string missing in chosen) ProtoFiles.Add(new SelectableItemViewModel(missing, true, exists: false));
        foreach (SelectableItemViewModel p in ProtoFiles) p.PropertyChanged += OnProtoFileChanged;
    }

    private void OnProtoFileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsLoading) IsDirty = true;
    }

    [RelayCommand]
    private void RefreshProtos() => RefreshProtoFiles(ProtoFiles.Where(p => p.IsSelected).Select(p => p.Value).ToList());

    private bool CanLoadSchema() => !IsLoadingSchema;

    [RelayCommand(CanExecute = nameof(CanLoadSchema))]
    private async Task LoadSchemaAsync()
    {
        GrpcRequestItem draft = (GrpcRequestItem)Model.Clone();
        WriteTo(draft);
        IsLoadingSchema = true;
        SchemaStatus = _loc["Grpc.LoadingSchema"];
        try
        {
            _schema = await _executor.LoadSchemaAsync(_host.BuildContext(draft, Node.Request.Parent));
            string service = Service, method = Method;
            Services.Clear();
            foreach (GrpcServiceInfo s in _schema.Services) Services.Add(s.FullName);
            if (!Services.Contains(service) && Services.Count > 0) service = Services[0];
            Service = service;
            UpdateMethods();
            if (Methods.Contains(method)) Method = method;
            SchemaStatus = _loc.Format("Grpc.SchemaLoaded", _schema.Services.Count, _schema.Services.Sum(s => s.Methods.Count));
        }
        catch (Exception ex) when (ex is GrpcSchemaException or RpcException or HttpRequestException or ArgumentException
                                       or UriFormatException or InvalidOperationException or IOException)
        {
            SchemaStatus = _loc.Format("Grpc.SchemaFailed", ex is RpcException r ? $"{r.StatusCode}: {r.Status.Detail}" : ex.Message);
        }
        finally
        {
            IsLoadingSchema = false;
            UpdateMethodType();
        }
    }

    /// <summary>Điền body bằng JSON mẫu đủ field của message đầu vào; client/bidi streaming bọc trong mảng.</summary>
    [RelayCommand]
    private void FillTemplate()
    {
        if (CurrentMethod is not { } m)
        {
            SchemaStatus = _loc["Grpc.LoadSchemaFirst"];
            return;
        }
        string template = new MessageTemplateBuilder().Build(m.InputType);
        Body = m.IsClientStreaming ? "[\n" + Indent(template) + "\n]" : template;
    }

    private static string Indent(string s) => string.Join("\n", s.Split('\n').Select(l => "  " + l));

    private void UpdateMethods()
    {
        Methods.Clear();
        GrpcServiceInfo? service = _schema?.Services.FirstOrDefault(s => s.FullName == Service);
        if (service is null) return;
        foreach (GrpcMethodInfo m in service.Methods) Methods.Add(m.Name);
        if (!Methods.Contains(Method) && Methods.Count > 0) Method = Methods[0];
    }

    private void UpdateMethodType()
    {
        MethodTypeText = CurrentMethod is { } m ? _loc["Grpc.MethodType." + m.MethodType] : string.Empty;
        OnPropertyChanged(nameof(CurrentMethod));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(Source):
                OnPropertyChanged(nameof(IsProtoFiles));
                break;
            case nameof(Service):
                if (!IsLoadingSchema && _schema is not null) UpdateMethods();
                UpdateMethodType();
                break;
            case nameof(Method):
                UpdateMethodType();
                break;
        }
    }

    /// <summary>Dựng lại chữ phụ thuộc ngôn ngữ.</summary>
    public void RefreshTexts()
    {
        UpdateMethodType();
        if (!IsLoadingSchema) SchemaStatus = string.Empty;
    }
}
