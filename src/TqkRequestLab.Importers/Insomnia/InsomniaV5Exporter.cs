using System.Text.Json.Nodes;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Insomnia;

/// <summary>Ghi file Insomnia v5 (YAML).</summary>
public class InsomniaV5Exporter : ICollectionExporter
{
    public string FormatId => InsomniaV5Importer.Id;

    public string FileExtension => ".yaml";

    public string Write(ImportedCollection collection)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        JsonArray items = WriteChildren(collection.Root, now);
        if (collection.Root.Settings.Headers.Count > 0 || collection.Root.Settings.Auth.Type != AuthType.Inherit)
        {
            // Collection của Insomnia không có header/auth cấp gốc: bọc trong một folder cùng tên.
            JsonObject wrapper = FolderNode(collection.Root, now, -1, includeVariables: false);
            wrapper["children"] = items;
            items = [wrapper];
        }

        JsonObject root = new()
        {
            ["type"] = InsomniaV5Importer.TypePrefix + ".0",
            ["name"] = collection.Name,
            ["meta"] = Meta("wrk", now, null),
            ["collection"] = items,
            ["environments"] = new JsonObject
            {
                ["name"] = "Base Environment",
                ["meta"] = Meta("env", now, null),
                ["data"] = InsomniaMapper.WriteData(collection.Root.Settings.Variables),
                ["subEnvironments"] = new JsonArray(collection.Environments.Select((e, i) => (JsonNode)new JsonObject
                {
                    ["name"] = e.Name,
                    ["meta"] = Meta("env", now, i),
                    ["data"] = InsomniaMapper.WriteData(e.Variables),
                }).ToArray()),
            },
        };
        return YamlJsonConverter.Write(root);
    }

    private static JsonArray WriteChildren(ImportedFolder folder, long now)
    {
        JsonArray items = new();
        int order = 0;
        foreach (ImportedFolder sub in folder.Folders)
        {
            JsonObject node = FolderNode(sub, now, order++, includeVariables: true);
            node["children"] = WriteChildren(sub, now);
            items.Add(node);
        }
        foreach (HttpRequestItem request in folder.Requests)
        {
            JsonObject node = InsomniaMapper.WriteRequestFields(request, new JsonObject());
            node["meta"] = Meta("req", now, order++);
            items.Add(node);
        }
        return items;
    }

    private static JsonObject FolderNode(ImportedFolder folder, long now, int order, bool includeVariables)
    {
        JsonObject node = new()
        {
            ["name"] = folder.Name,
            ["meta"] = Meta("fld", now, order),
            ["headers"] = InsomniaMapper.WriteHeaders(folder.Settings.Headers),
            ["authentication"] = InsomniaMapper.WriteAuth(folder.Settings.Auth),
        };
        if (includeVariables && folder.Settings.Variables.Count > 0)
            node["environment"] = InsomniaMapper.WriteData(folder.Settings.Variables);
        return node;
    }

    private static JsonObject Meta(string prefix, long now, int? sortKey)
    {
        JsonObject meta = new()
        {
            ["id"] = InsomniaV4Exporter.NewId(prefix),
            ["created"] = now,
            ["modified"] = now,
        };
        if (sortKey is not null) meta["sortKey"] = sortKey.Value;
        return meta;
    }
}
