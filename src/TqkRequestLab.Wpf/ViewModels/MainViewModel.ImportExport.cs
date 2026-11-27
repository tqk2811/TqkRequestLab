using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Core.Variables;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Curl;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Wpf.Helpers;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Nhập/xuất collection, dán cURL và Copy as cURL.</summary>
public partial class MainViewModel
{
    private const string ImportFileFilter = "*.json;*.yaml;*.yml;*.har;*.http;*.rest;*.sh;*.txt";

    private readonly ImportFormatRegistry _formats = new();

    [RelayCommand]
    private void ImportFile()
    {
        if (_store is null) return;
        string? path = _dialogs.PickOpenFile(_loc["Dialog.Import"],
            $"{_loc["Dialog.SupportedFiles"]}|{ImportFileFilter}|{_loc["Dialog.AllFiles"]}|*.*");
        if (path is null) return;
        string content;
        try
        {
            content = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError(_loc.Format("Error.Import", ex.Message));
            return;
        }
        ImportContent(content, Path.GetFileNameWithoutExtension(path));
    }

    [RelayCommand]
    private void ImportText()
    {
        if (_store is null) return;
        string? text = _dialogs.PromptMultiline(_loc["Dialog.PasteImport"], _loc["Dialog.PasteImportMessage"]);
        if (string.IsNullOrWhiteSpace(text)) return;
        ImportContent(text, null);
    }

    /// <summary>cURL dán vào đi thẳng vào folder đích; định dạng collection thì tạo folder mới theo tên collection.</summary>
    private void ImportContent(string content, string? sourceName)
    {
        if (_store is null || _workspace is null || TargetFolder is not { } target) return;
        SaveCurrent();
        string? select = null;
        try
        {
            // Detect cũng chạy code phân tích của từng importer nên phải nằm trong try.
            ICollectionImporter? importer = _formats.Detect(content);
            if (importer is null)
            {
                _dialogs.ShowError(_loc["Error.ImportUnknownFormat"]);
                return;
            }
            ImportedCollection collection = importer.Read(content, sourceName);
            if (importer is CurlImporter)
            {
                new WorkspaceImporter(_store).SaveSecrets(_workspace, collection);
                foreach (HttpRequestItem request in collection.Root.Requests)
                    select = _store.CreateRequest(target, request).FilePath;
            }
            else
            {
                select = new WorkspaceImporter(_store).Import(_workspace, target, collection).DirectoryPath;
            }
            Reload(select);
            select = null;
            StatusMessage = _loc.Format("Status.Imported", collection.Root.EnumerateRequests().Count(), _loc["Format." + importer.FormatId]);
            List<string> notes = new();
            List<string> moved = collection.Secrets.Keys
                .Concat(collection.EnvironmentSecrets.SelectMany(e => e.Value.Keys.Select(k => $"{e.Key}: {k}")))
                .ToList();
            if (moved.Count > 0) notes.Add(_loc.Format("Dialog.ImportSecretsMoved", string.Join(", ", moved)));
            if (collection.Warnings.Count > 0)
                notes.Add(_loc["Dialog.ImportWarnings"] + Environment.NewLine + string.Join(Environment.NewLine, collection.Warnings.Distinct().Take(20)));
            if (notes.Count > 0) _dialogs.ShowInfo(string.Join(Environment.NewLine + Environment.NewLine, notes));
        }
        catch (Exception ex) when (!ExceptionHelper.IsFatal(ex))
        {
            // Nội dung nhập từ ngoài có thể làm thư viện phân tích ném đủ loại lỗi; báo người dùng thay vì sập app.
            _dialogs.ShowError(_loc.Format("Error.Import", ex.Message));
            // Lỗi giữa chừng: một phần đã ghi xuống đĩa và environment có thể đã thêm vào bộ nhớ; nạp lại để cây khớp đĩa.
            Reload(select);
        }
    }

    /// <summary>Xuất folder đang chọn (hoặc cả workspace) cùng mọi environment.</summary>
    [RelayCommand]
    private void Export()
    {
        if (_workspace is null) return;
        SaveCurrent();
        WorkspaceFolder folder = SelectedNode is FolderNodeViewModel f ? f.Folder : _workspace.Requests;
        string name = folder == _workspace.Requests ? _workspace.Settings.Name : folder.DisplayName;

        IReadOnlyList<ICollectionExporter> exporters = _formats.Exporters;
        string filter = string.Join("|", exporters.Select(e => $"{_loc["Format." + e.FormatId]} (*{e.FileExtension})|*{e.FileExtension}"));
        if (_dialogs.PickSaveFile(_loc["Dialog.Export"], filter, Storage.Helpers.SlugHelper.ToSlug(name)) is not { } picked) return;

        ICollectionExporter exporter = exporters[Math.Clamp(picked.FilterIndex - 1, 0, exporters.Count - 1)];
        try
        {
            ImportedCollection collection = WorkspaceImporter.Export(folder, _workspace.Environments, name);
            File.WriteAllText(picked.Path, exporter.Write(collection), new UTF8Encoding(false));
            StatusMessage = _loc.Format("Status.Exported", collection.Root.EnumerateRequests().Count(), picked.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError(_loc.Format("Error.Export", ex.Message));
        }
    }

    /// <summary>
    /// Chép request đang sửa thành lệnh cURL: đã gộp header/auth kế thừa và thay biến theo environment đang chọn.
    /// Biến chỉ có trong <c>.secrets.local.yaml</c> giữ nguyên <c>{{tên}}</c> trừ khi người dùng bật kèm secret.
    /// </summary>
    [RelayCommand]
    private void CopyAsCurl()
    {
        if (_workspace is null || Editor is not RequestEditorViewModel editor) return;
        editor.ApplyToModel();
        RequestExecutionContext context = new RequestContextBuilder(_workspace)
            .Build(editor.Model, editor.Node.Request.Parent, SelectedEnvironment?.Settings, Settings.CopyCurlIncludeSecrets);
        if (context.Request is not HttpRequestItem http) return;

        ResolveAll(http, context.Variables);
        _dialogs.SetClipboardText(new CurlExporter().ToCurl(http));
        StatusMessage = _loc["Status.CopiedCurl"];
    }

    private static void ResolveAll(HttpRequestItem request, IVariableResolver variables)
    {
        request.Url = variables.Resolve(request.Url);
        request.Headers = request.Headers.ToDictionary(h => variables.Resolve(h.Key), h => variables.Resolve(h.Value));
        request.Body.Content = request.Body.Content is null ? null : variables.Resolve(request.Body.Content);
        AuthSettings a = request.Auth;
        a.Username = variables.Resolve(a.Username);
        a.Password = variables.Resolve(a.Password);
        a.Token = variables.Resolve(a.Token);
        a.Key = variables.Resolve(a.Key);
        a.Value = variables.Resolve(a.Value);
    }
}
