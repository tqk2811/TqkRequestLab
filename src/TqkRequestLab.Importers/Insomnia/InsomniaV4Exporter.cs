using System.Text.Json.Nodes;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Insomnia;

/// <summary>Ghi file export Insomnia v4 (JSON).</summary>
public class InsomniaV4Exporter : ICollectionExporter
{
    public string FormatId => InsomniaV4Importer.Id;

    public string FileExtension => ".json";

    public string Write(ImportedCollection collection)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        JsonArray resources = new();
        string workspaceId = NewId("wrk");
        resources.Add(new JsonObject
        {
            ["_id"] = workspaceId,
            ["_type"] = "workspace",
            ["parentId"] = null,
            ["name"] = collection.Name,
            ["scope"] = "collection",
            ["created"] = now,
            ["modified"] = now,
        });

        string baseEnvId = NewId("env");
        resources.Add(new JsonObject
        {
            ["_id"] = baseEnvId,
            ["_type"] = "environment",
            ["parentId"] = workspaceId,
            ["name"] = "Base Environment",
            ["data"] = InsomniaMapper.WriteData(collection.Root.Settings.Variables),
        });
        int envOrder = 0;
        foreach (EnvironmentSettings env in collection.Environments)
            resources.Add(new JsonObject
            {
                ["_id"] = NewId("env"),
                ["_type"] = "environment",
                ["parentId"] = baseEnvId,
                ["name"] = env.Name,
                ["data"] = InsomniaMapper.WriteData(env.Variables),
                ["metaSortKey"] = envOrder++,
            });

        if (collection.Root.Settings.Headers.Count > 0 || collection.Root.Settings.Auth.Type != Core.Enums.AuthType.Inherit)
        {
            // Insomnia không có header/auth cấp workspace: bọc trong một folder cùng tên.
            string folderId = NewId("fld");
            resources.Add(FolderNode(folderId, workspaceId, collection.Root, 0, includeVariables: false));
            WriteChildren(collection.Root, folderId, resources);
        }
        else
        {
            WriteChildren(collection.Root, workspaceId, resources);
        }

        JsonObject root = new()
        {
            ["_type"] = "export",
            ["__export_format"] = 4,
            ["__export_date"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            ["__export_source"] = "tqkrequestlab",
            ["resources"] = resources,
        };
        return JsonHelper.Write(root);
    }

    private static void WriteChildren(ImportedFolder folder, string parentId, JsonArray resources)
    {
        int order = 0;
        foreach (ImportedFolder sub in folder.Folders)
        {
            string id = NewId("fld");
            resources.Add(FolderNode(id, parentId, sub, order++, includeVariables: true));
            WriteChildren(sub, id, resources);
        }
        foreach (HttpRequestItem request in folder.Requests)
        {
            JsonObject node = new()
            {
                ["_id"] = NewId("req"),
                ["_type"] = "request",
                ["parentId"] = parentId,
                ["metaSortKey"] = order++,
            };
            resources.Add(InsomniaMapper.WriteRequestFields(request, node));
        }
    }

    private static JsonObject FolderNode(string id, string parentId, ImportedFolder folder, int order, bool includeVariables) => new()
    {
        ["_id"] = id,
        ["_type"] = "request_group",
        ["parentId"] = parentId,
        ["name"] = folder.Name,
        ["environment"] = InsomniaMapper.WriteData(includeVariables ? folder.Settings.Variables : new()),
        ["headers"] = InsomniaMapper.WriteHeaders(folder.Settings.Headers),
        ["authentication"] = InsomniaMapper.WriteAuth(folder.Settings.Auth),
        ["metaSortKey"] = order,
    };

    internal static string NewId(string prefix) => prefix + "_" + Guid.NewGuid().ToString("N");
}
