using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Protocols.Http.GraphQl;
using TqkRequestLab.Wpf.Interfaces;
using TqkRequestLab.Wpf.Localization;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>
/// Bản sửa của request GraphQL: endpoint, query, variables JSON, operationName, header/auth.
/// Nạp schema bằng introspection (cùng header/auth/biến như lúc gửi) để editor query gợi ý field/type.
/// </summary>
public partial class GraphQlRequestEditorViewModel : HttpAuthEditorBase
{
    private static readonly LocalizationManager _loc = LocalizationManager.Instance;

    private readonly IEditorHost _host;
    private readonly GraphQlIntrospector _introspector;
    private CancellationTokenSource? _schemaCts;

    /// <param name="introspector">Dùng chung với cửa sổ chính; editor không dispose.</param>
    public GraphQlRequestEditorViewModel(RequestNodeViewModel node, IEditorHost host, GraphQlIntrospector introspector)
        : base(node)
    {
        _host = host;
        _introspector = introspector;
        LoadFromModel();
    }

    public GraphQlRequestItem Model => (GraphQlRequestItem)RequestModel;

    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private string _query = string.Empty;
    [ObservableProperty] private string _variablesJson = string.Empty;
    [ObservableProperty] private string _operationName = string.Empty;

    /// <summary>Schema đã nạp, cho bộ gợi ý của editor query; null là chỉ gợi ý từ khoá.</summary>
    [ObservableProperty] private GraphQlSchema? _schema;
    [ObservableProperty] private string _schemaStatus = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadSchemaCommand))]
    private bool _isLoadingSchema;

    protected override bool IsTransientProperty(string? name) => base.IsTransientProperty(name)
        || name is nameof(Schema) or nameof(SchemaStatus) or nameof(IsLoadingSchema);

    protected override void LoadCore()
    {
        GraphQlRequestItem m = Model;
        Url = m.Url;
        Query = m.Query;
        VariablesJson = m.VariablesJson;
        OperationName = m.OperationName ?? string.Empty;
        LoadHeadersAndAuth(m.Headers, m.Auth);
    }

    protected override void ApplyCore() => WriteTo(Model);

    private void WriteTo(GraphQlRequestItem m)
    {
        m.Url = Url.Trim();
        m.Query = Query;
        m.VariablesJson = VariablesJson;
        m.OperationName = string.IsNullOrWhiteSpace(OperationName) ? null : OperationName.Trim();
        m.Auth = ReadAuth();
        m.Headers = ReadRows(Headers);
    }

    private bool CanLoadSchema() => !IsLoadingSchema;

    [RelayCommand(CanExecute = nameof(CanLoadSchema))]
    private async Task LoadSchemaAsync()
    {
        GraphQlRequestItem draft = (GraphQlRequestItem)Model.Clone();
        WriteTo(draft);
        RequestExecutionContext context = _host.BuildContext(draft, Node.Request.Parent);
        _schemaCts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        IsLoadingSchema = true;
        SchemaStatus = _loc["GraphQl.LoadingSchema"];
        try
        {
            await _host.AuthorizeAsync(context, CancellationToken.None);
            Schema = await _introspector.LoadAsync(context, _schemaCts.Token);
            SchemaStatus = _loc.Format("GraphQl.SchemaLoaded", Schema.Types.Count);
        }
        catch (Automation.OAuth2.OAuth2Exception ex)
        {
            SchemaStatus = _loc.Format("GraphQl.SchemaFailed", "OAuth2: " + ex.Message);
        }
        catch (GraphQlIntrospectionException ex)
        {
            SchemaStatus = _loc.Format("GraphQl.SchemaFailed", ex.Message);
        }
        catch (OperationCanceledException)
        {
            SchemaStatus = _loc.Format("GraphQl.SchemaFailed", "timeout");
        }
        finally
        {
            IsLoadingSchema = false;
        }
    }

    public override void Dispose()
    {
        // Chỉ huỷ, không dispose: lượt nạp đang chạy có thể còn dùng token.
        _schemaCts?.Cancel();
    }
}
