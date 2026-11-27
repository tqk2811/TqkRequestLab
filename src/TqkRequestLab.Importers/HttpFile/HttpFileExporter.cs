using System.Text;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.HttpFile;

/// <summary>
/// Ghi file <c>.http</c>: biến của folder gốc thành biến file <c>@name = value</c>, mỗi request một khối <c>###</c>.
/// Header/auth kế thừa được gộp vào từng request; environment không xuất (mỗi công cụ lưu environment một kiểu).
/// </summary>
public class HttpFileExporter : ICollectionExporter
{
    public string FormatId => HttpFileImporter.Id;

    public string FileExtension => ".http";

    public string Write(ImportedCollection collection)
    {
        StringBuilder sb = new();
        foreach ((string key, string value) in collection.Root.Settings.Variables)
            sb.Append('@').Append(key).Append(" = ").Append(value).Append('\n');
        if (collection.Root.Settings.Variables.Count > 0) sb.Append('\n');

        bool first = true;
        foreach ((IReadOnlyList<string> path, HttpRequestItem flat) in RequestFlattener.Flatten(collection.Root))
        {
            if (!first) sb.Append('\n');
            first = false;
            HttpRequestItem request = RequestFlattener.ApplyAuth(flat);
            sb.Append("### ").AppendJoin(" / ", [.. path, request.Name]).Append('\n');
            sb.Append(request.Method.ToUpperInvariant()).Append(' ').Append(request.Url).Append('\n');

            bool hasBody = request.Body.Type != BodyType.None;
            foreach ((string name, string value) in request.Headers)
                sb.Append(name).Append(": ").Append(value).Append('\n');
            string? defaultCt = BodyHelper.DefaultContentType(request.Body.Type);
            if (hasBody && defaultCt is not null && BodyHelper.FindHeader(request.Headers, "Content-Type") is null)
                sb.Append("Content-Type: ").Append(defaultCt).Append('\n');
            if (hasBody)
                sb.Append('\n').Append(BodyHelper.ToWireText(request.Body)?.TrimEnd('\n')).Append('\n');
        }
        return sb.ToString();
    }
}
