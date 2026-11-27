using System.Text.Json.Nodes;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Insomnia;

/// <summary>
/// Đọc file export Insomnia v4 (JSON, <c>__export_format: 4</c>): danh sách phẳng resource nối nhau qua <c>parentId</c>.
/// Base environment thành biến folder gốc, sub environment thành environment của app.
/// </summary>
public class InsomniaV4Importer : ICollectionImporter
{
    public const string Id = "insomnia4";

    public string FormatId => Id;

    public bool CanRead(string content)
        => JsonHelper.TryParse(content) is JsonObject root && root.Str("_type") == "export" && root["resources"] is JsonArray;

    public ImportedCollection Read(string content, string? sourceName = null)
    {
        JsonNode root = JsonHelper.Parse(content);
        if (root["resources"] is not JsonArray resources) throw new ImportException("Not an Insomnia export (missing 'resources').");

        List<JsonObject> all = resources.OfType<JsonObject>().ToList();
        JsonObject? workspace = all.FirstOrDefault(r => r.Str("_type") == "workspace");
        ImportedCollection collection = ImportedCollection.Create(workspace?.Str("name") ?? sourceName ?? "Insomnia");
        InsomniaMapper mapper = new(collection.Warnings);

        ILookup<string, JsonObject> byParent = all.ToLookup(r => r.Str("parentId") ?? string.Empty);
        string rootId = workspace?.Str("_id") ?? string.Empty;

        // Environment: base (con trực tiếp của workspace) + sub (con của base).
        foreach (JsonObject env in byParent[rootId].Where(r => r.Str("_type") == "environment"))
        {
            foreach ((string k, string v) in mapper.ReadData(env.Obj("data"))) collection.Root.Settings.Variables[k] = v;
            foreach (JsonObject sub in byParent[env.Str("_id") ?? string.Empty].Where(r => r.Str("_type") == "environment"))
                collection.Environments.Add(new EnvironmentSettings { Name = sub.Str("name") ?? "Environment", Variables = mapper.ReadData(sub.Obj("data")) });
        }

        if (workspace is null)
        {
            // Export thiếu workspace: lấy các resource không có cha hợp lệ làm gốc.
            HashSet<string> ids = all.Select(r => r.Str("_id") ?? string.Empty).ToHashSet();
            foreach (JsonObject r in all.Where(r => !ids.Contains(r.Str("parentId") ?? string.Empty)))
                AddResource(r, collection.Root, byParent, mapper, collection.Warnings);
        }
        else
        {
            foreach (JsonObject r in Sorted(byParent[rootId]))
                AddResource(r, collection.Root, byParent, mapper, collection.Warnings);
        }
        return collection;
    }

    private static IEnumerable<JsonObject> Sorted(IEnumerable<JsonObject> items)
        => items.OrderBy(r => double.TryParse(r.Str("metaSortKey"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double k) ? k : 0);

    private static void AddResource(JsonObject r, ImportedFolder folder, ILookup<string, JsonObject> byParent, InsomniaMapper mapper, List<string> warnings)
    {
        switch (r.Str("_type"))
        {
            case "request_group":
                ImportedFolder sub = new() { Name = r.Str("name") ?? "Folder" };
                sub.Settings.Variables = mapper.ReadData(r.Obj("environment"));
                sub.Settings.Headers = mapper.ReadHeaders(r.Arr("headers"));
                sub.Settings.Auth = mapper.ReadAuth(r.Obj("authentication"));
                foreach (JsonObject child in Sorted(byParent[r.Str("_id") ?? string.Empty]))
                    AddResource(child, sub, byParent, mapper, warnings);
                folder.Folders.Add(sub);
                break;
            case "request":
                folder.Requests.Add(mapper.ReadRequest(r));
                break;
            case "grpc_request" or "websocket_request" or "graphql_request":
                warnings.Add($"{r.Str("_type")} '{r.Str("name")}' is not supported yet; skipped.");
                break;
        }
    }
}
