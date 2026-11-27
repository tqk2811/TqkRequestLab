using System.Text.Json.Nodes;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;

namespace TqkRequestLab.Importers.Insomnia;

/// <summary>
/// Đọc file Insomnia v5 (YAML, <c>type: collection.insomnia.rest/5.0</c>): cây <c>collection</c> lồng nhau qua <c>children</c>,
/// <c>environments</c> là base environment kèm <c>subEnvironments</c>.
/// </summary>
public class InsomniaV5Importer : ICollectionImporter
{
    public const string Id = "insomnia5";

    public const string TypePrefix = "collection.insomnia.rest/5";

    public string FormatId => Id;

    public bool CanRead(string content)
    {
        foreach (string raw in content.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("type:", StringComparison.Ordinal))
                return line[5..].Trim().Trim('"', '\'').StartsWith(TypePrefix, StringComparison.Ordinal);
        }
        return false;
    }

    public ImportedCollection Read(string content, string? sourceName = null)
    {
        JsonNode root = YamlJsonConverter.Parse(content) ?? throw new ImportException("Empty Insomnia file.");
        string? type = root.Str("type");
        if (type is null || !type.StartsWith(TypePrefix, StringComparison.Ordinal))
        {
            if (type is not null && type.StartsWith("collection.insomnia.rest", StringComparison.Ordinal))
                throw new ImportException($"Unsupported Insomnia file type '{type}'.");
            throw new ImportException("Not an Insomnia v5 collection.");
        }

        ImportedCollection collection = ImportedCollection.Create(root.Str("name") ?? sourceName ?? "Insomnia");
        InsomniaMapper mapper = new(collection.Warnings);

        JsonObject? envs = root.Obj("environments");
        if (envs is not null)
        {
            collection.Root.Settings.Variables = mapper.ReadData(envs.Obj("data"));
            foreach (JsonNode? sub in envs.Arr("subEnvironments"))
                if (sub is not null)
                    collection.Environments.Add(new EnvironmentSettings { Name = sub.Str("name") ?? "Environment", Variables = mapper.ReadData(sub.Obj("data")) });
        }

        ReadChildren(root.Arr("collection"), collection.Root, mapper, collection.Warnings);
        return collection;
    }

    private static void ReadChildren(JsonArray items, ImportedFolder folder, InsomniaMapper mapper, List<string> warnings)
    {
        foreach (JsonNode? item in items)
        {
            if (item is not JsonObject obj) continue;
            if (obj["children"] is JsonArray children)
            {
                ImportedFolder sub = new() { Name = obj.Str("name") ?? "Folder" };
                sub.Settings.Variables = mapper.ReadData(obj.Obj("environment"));
                sub.Settings.Headers = mapper.ReadHeaders(obj.Arr("headers"));
                sub.Settings.Auth = mapper.ReadAuth(obj.Obj("authentication"));
                ReadChildren(children, sub, mapper, warnings);
                folder.Folders.Add(sub);
            }
            else if (obj["url"] is not null && obj["method"] is not null)
            {
                folder.Requests.Add(mapper.ReadRequest(obj));
            }
            else
            {
                warnings.Add($"Item '{obj.Str("name")}' is not an HTTP request; skipped.");
            }
        }
    }
}
