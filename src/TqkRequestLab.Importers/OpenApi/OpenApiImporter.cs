using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using Microsoft.OpenApi.YamlReader;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers.Helpers;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;
using OaiHttpMethod = System.Net.Http.HttpMethod;

namespace TqkRequestLab.Importers.OpenApi;

/// <summary>
/// Đọc OpenAPI 2.0 (Swagger), 3.0, 3.1 (JSON hoặc YAML) bằng Microsoft.OpenApi.
/// <list type="bullet">
/// <item>Server đầu tiên thành biến <c>baseUrl</c> của folder gốc; có nhiều server thì mỗi server thêm một environment.</item>
/// <item>Mỗi tag đầu tiên của operation thành một folder; operation không tag nằm ở gốc.</item>
/// <item>Tham số path <c>{id}</c> thành <c>{{id}}</c> kèm biến cấp request (giá trị ví dụ nếu có); query/header bắt buộc được thêm sẵn.</item>
/// <item>Body lấy ví dụ trong spec, không có thì sinh mẫu từ schema.</item>
/// </list>
/// </summary>
public class OpenApiImporter : ICollectionImporter
{
    public const string Id = "openapi";

    private static readonly (OaiHttpMethod Method, string Name)[] _methodOrder =
    [
        (OaiHttpMethod.Get, "GET"), (OaiHttpMethod.Post, "POST"), (OaiHttpMethod.Put, "PUT"), (OaiHttpMethod.Patch, "PATCH"),
        (OaiHttpMethod.Delete, "DELETE"), (OaiHttpMethod.Head, "HEAD"), (OaiHttpMethod.Options, "OPTIONS"), (OaiHttpMethod.Trace, "TRACE"),
    ];

    public string FormatId => Id;

    public bool CanRead(string content)
    {
        if (JsonHelper.TryParse(content) is JsonObject json)
            return json["openapi"] is not null || json["swagger"] is not null;
        foreach (string raw in content.Split('\n'))
        {
            if (raw.Length == 0 || raw[0] is ' ' or '\t' or '#' or '\r') continue;
            if (raw.StartsWith("openapi:", StringComparison.Ordinal) || raw.StartsWith("swagger:", StringComparison.Ordinal)
                || raw.StartsWith("\"openapi\":", StringComparison.Ordinal) || raw.StartsWith("'openapi':", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public ImportedCollection Read(string content, string? sourceName = null)
    {
        OpenApiReaderSettings settings = new();
        settings.TryAddReader("yaml", new OpenApiYamlReader());
        string format = content.TrimStart().StartsWith('{') ? "json" : "yaml";

        ReadResult result;
        try
        {
            result = OpenApiDocument.Parse(content, format, settings);
        }
        catch (Exception ex) when (ex is not ImportException)
        {
            throw new ImportException("Invalid OpenAPI document: " + ex.Message, ex);
        }
        OpenApiDocument document = result.Document
            ?? throw new ImportException("Invalid OpenAPI document: " + string.Join("; ", result.Diagnostic?.Errors.Select(e => e.Message) ?? []));

        ImportedCollection collection = ImportedCollection.Create(document.Info?.Title ?? sourceName ?? "OpenAPI");
        if (result.Diagnostic?.Errors is { Count: > 0 } errors)
            collection.Warnings.AddRange(errors.Take(10).Select(e => "OpenAPI: " + e.Message));

        ReadServers(document, collection);
        collection.Root.Settings.Auth = ReadSecurity(document.Security, collection) ?? new AuthSettings { Type = AuthType.Inherit };

        Dictionary<string, ImportedFolder> folders = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, IOpenApiPathItem pathItem) in document.Paths ?? [])
        {
            if (pathItem.Operations is null) continue;
            foreach ((OaiHttpMethod method, string methodName) in _methodOrder)
            {
                if (!pathItem.Operations.TryGetValue(method, out OpenApiOperation? operation)) continue;
                HttpRequestItem request = ReadOperation(path, methodName, pathItem, operation, collection);
                string? tag = operation.Tags?.FirstOrDefault()?.Name;
                if (string.IsNullOrWhiteSpace(tag))
                {
                    collection.Root.Requests.Add(request);
                    continue;
                }
                if (!folders.TryGetValue(tag, out ImportedFolder? folder))
                {
                    folder = new ImportedFolder { Name = tag };
                    folders[tag] = folder;
                    collection.Root.Folders.Add(folder);
                }
                folder.Requests.Add(request);
            }
        }
        return collection;
    }

    private static void ReadServers(OpenApiDocument document, ImportedCollection collection)
    {
        List<OpenApiServer> servers = document.Servers?.Where(s => !string.IsNullOrWhiteSpace(s.Url)).ToList() ?? [];
        if (servers.Count == 0)
        {
            collection.Root.Settings.Variables["baseUrl"] = "http://localhost";
            collection.Warnings.Add("The document has no server; baseUrl is set to http://localhost.");
            return;
        }
        collection.Root.Settings.Variables["baseUrl"] = ServerUrl(servers[0]);
        if (servers.Count == 1) return;
        foreach (OpenApiServer server in servers)
        {
            string name = string.IsNullOrWhiteSpace(server.Description) ? ServerUrl(server) : server.Description;
            if (collection.Environments.Any(e => e.Name == name)) continue;
            collection.Environments.Add(new EnvironmentSettings { Name = name, Variables = new() { ["baseUrl"] = ServerUrl(server) } });
        }
    }

    /// <summary>Thay biến server <c>{port}</c> bằng giá trị mặc định, bỏ dấu <c>/</c> cuối.</summary>
    private static string ServerUrl(OpenApiServer server)
    {
        string url = server.Url ?? string.Empty;
        if (server.Variables is not null)
            foreach ((string name, OpenApiServerVariable variable) in server.Variables)
                url = url.Replace("{" + name + "}", variable.Default ?? string.Empty, StringComparison.Ordinal);
        return url.TrimEnd('/');
    }

    private static HttpRequestItem ReadOperation(string path, string method, IOpenApiPathItem pathItem, OpenApiOperation operation, ImportedCollection collection)
    {
        string name = !string.IsNullOrWhiteSpace(operation.Summary) ? operation.Summary.Trim()
            : !string.IsNullOrWhiteSpace(operation.OperationId) ? operation.OperationId
            : $"{method} {path}";

        HttpRequestItem request = new()
        {
            Name = name,
            Method = method,
            Url = "{{baseUrl}}" + ConvertPathTemplate(path),
            Auth = operation.Security is null
                ? new AuthSettings { Type = AuthType.Inherit }
                : ReadSecurity(operation.Security, collection) ?? new AuthSettings { Type = AuthType.None },
        };

        // Tham số của operation đè tham số cùng tên/vị trí khai báo ở path item.
        Dictionary<(string, ParameterLocation?), IOpenApiParameter> parameters = new();
        foreach (IOpenApiParameter p in (pathItem.Parameters ?? []).Concat(operation.Parameters ?? []))
            if (!string.IsNullOrEmpty(p.Name)) parameters[(p.Name, p.In)] = p;

        List<string> query = new();
        foreach (IOpenApiParameter p in parameters.Values)
        {
            string sample = ParameterSample(p);
            switch (p.In)
            {
                case ParameterLocation.Path:
                    request.Variables[p.Name!] = sample;
                    break;
                case ParameterLocation.Query when p.Required:
                    query.Add(p.Name + "=" + sample);
                    break;
                case ParameterLocation.Header when p.Required:
                    request.Headers[p.Name!] = sample;
                    break;
            }
        }
        if (query.Count > 0) request.Url += "?" + string.Join("&", query);

        if (operation.RequestBody?.Content is { Count: > 0 } content)
            request.Body = ReadBody(content, request, collection);
        return request;
    }

    /// <summary><c>/users/{id}</c> thành <c>/users/{{id}}</c>.</summary>
    internal static string ConvertPathTemplate(string path)
        => System.Text.RegularExpressions.Regex.Replace(path, @"\{([^{}]+)\}", m => "{{" + m.Groups[1].Value + "}}");

    private static string ParameterSample(IOpenApiParameter p)
    {
        JsonNode? value = p.Example
            ?? p.Examples?.Values.Select(e => e.Value).FirstOrDefault(v => v is not null)
            ?? p.Schema?.Examples?.FirstOrDefault(v => v is not null)
#pragma warning disable CS0618 // OpenAPI 3.0/2.0 chỉ có 'example' đơn, thư viện vẫn nạp vào thuộc tính cũ này.
            ?? p.Schema?.Example
#pragma warning restore CS0618
            ?? p.Schema?.Default
            ?? p.Schema?.Enum?.FirstOrDefault();
        return value is null ? string.Empty : value is JsonValue v && v.TryGetValue(out string? s) ? s : value.ToJsonString();
    }

    private static RequestBody ReadBody(IDictionary<string, IOpenApiMediaType> content, HttpRequestItem request, ImportedCollection collection)
    {
        (string mime, IOpenApiMediaType media) = content.FirstOrDefault(c => c.Key.Contains("json", StringComparison.OrdinalIgnoreCase)) is { Value: not null } json ? json
            : content.FirstOrDefault(c => c.Key.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)) is { Value: not null } form ? form
            : content.FirstOrDefault(c => c.Key.Contains("xml", StringComparison.OrdinalIgnoreCase)) is { Value: not null } xml ? xml
            : content.First();

        JsonNode? example = media.Example ?? media.Examples?.Values.Select(e => e.Value).FirstOrDefault(v => v is not null);
        example ??= media.Schema is null ? null : new SchemaSampleGenerator().Generate(media.Schema);
        if (!mime.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)) request.Headers["Content-Type"] = mime;

        if (mime.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            request.Headers.Remove("Content-Type");
            IEnumerable<KeyValuePair<string, string>> pairs = example is JsonObject obj
                ? obj.Select(kv => new KeyValuePair<string, string>(kv.Key, JsonHelper.AsString(kv.Value) ?? string.Empty))
                : [];
            return new RequestBody { Type = BodyType.FormUrlEncoded, Content = BodyHelper.LinesFromPairs(pairs) };
        }
        if (mime.Contains("multipart", StringComparison.OrdinalIgnoreCase))
        {
            collection.Warnings.Add($"Multipart body of '{request.Name}' is not supported yet; skipped.");
            request.Headers.Remove("Content-Type");
            return new RequestBody();
        }
        if (mime.Contains("json", StringComparison.OrdinalIgnoreCase))
            return new RequestBody { Type = BodyType.Json, Content = example is null ? "{}" : JsonHelper.Write(example) };

        string text = example is JsonValue v && v.TryGetValue(out string? s) ? s : example?.ToJsonString() ?? string.Empty;
        return new RequestBody { Type = mime.Contains("xml", StringComparison.OrdinalIgnoreCase) ? BodyType.Xml : BodyType.Text, Content = text };
    }

    /// <summary>Lấy scheme đầu tiên của requirement đầu tiên; null nếu danh sách rỗng (tức không cần auth).</summary>
    private static AuthSettings? ReadSecurity(IList<OpenApiSecurityRequirement>? requirements, ImportedCollection collection)
    {
        IOpenApiSecurityScheme? scheme = requirements?.SelectMany(r => r.Keys).FirstOrDefault();
        if (scheme is null) return null;
        switch (scheme.Type)
        {
            case SecuritySchemeType.Http when string.Equals(scheme.Scheme, "basic", StringComparison.OrdinalIgnoreCase):
                return new AuthSettings { Type = AuthType.Basic, Username = "{{username}}", Password = "{{password}}" };
            case SecuritySchemeType.Http when string.Equals(scheme.Scheme, "bearer", StringComparison.OrdinalIgnoreCase):
                return new AuthSettings { Type = AuthType.Bearer, Token = "{{token}}" };
            case SecuritySchemeType.ApiKey when scheme.In is ParameterLocation.Header or ParameterLocation.Query:
                return new AuthSettings
                {
                    Type = AuthType.ApiKey,
                    Key = scheme.Name,
                    Value = "{{apiKey}}",
                    In = scheme.In == ParameterLocation.Query ? ApiKeyLocation.Query : ApiKeyLocation.Header,
                };
            case SecuritySchemeType.OAuth2 or SecuritySchemeType.OpenIdConnect:
                collection.Warnings.Add("OAuth2/OpenID Connect is not supported yet; using Bearer {{token}}.");
                return new AuthSettings { Type = AuthType.Bearer, Token = "{{token}}" };
            default:
                collection.Warnings.Add($"Security scheme '{scheme.Type}' is not supported; auth set to inherit.");
                return new AuthSettings { Type = AuthType.Inherit };
        }
    }
}
