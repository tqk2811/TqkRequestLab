using System.Net.Http.Headers;
using System.Text;
using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Interfaces;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Protocols.Http;

/// <summary>Dựng <see cref="HttpRequestMessage"/> từ <see cref="HttpRequestItem"/> đã gộp kế thừa: thay biến, đặt body, header, auth.</summary>
public class HttpRequestMessageBuilder
{
    private readonly IVariableResolver _variables;

    public HttpRequestMessageBuilder(IVariableResolver variables)
    {
        _variables = variables;
    }

    public HttpRequestMessage Build(HttpRequestItem request)
    {
        string url = _variables.Resolve(request.Url).Trim();
        if (!url.Contains("://", StringComparison.Ordinal)) url = "http://" + url;

        AuthSettings auth = request.Auth;
        if (auth.Type == AuthType.ApiKey && auth.In == ApiKeyLocation.Query && !string.IsNullOrWhiteSpace(auth.Key))
            url = AppendQuery(url, _variables.Resolve(auth.Key), _variables.Resolve(auth.Value));

        HttpRequestMessage message = new(new HttpMethod(request.Method.Trim().ToUpperInvariant()), new Uri(url, UriKind.Absolute));

        Dictionary<string, string> headers = request.Headers
            .Where(h => !string.IsNullOrWhiteSpace(h.Key))
            .ToDictionary(h => _variables.Resolve(h.Key).Trim(), h => _variables.Resolve(h.Value), StringComparer.OrdinalIgnoreCase);

        message.Content = BuildContent(request.Body, headers);

        foreach ((string name, string value) in headers)
        {
            if (message.Headers.TryAddWithoutValidation(name, value)) continue;
            message.Content ??= new ByteArrayContent([]);
            message.Content.Headers.TryAddWithoutValidation(name, value);
        }

        ApplyAuth(message, auth, headers);
        return message;
    }

    private HttpContent? BuildContent(RequestBody body, Dictionary<string, string> headers)
    {
        if (body.Type == BodyType.None) return null;
        string text = body.IsResolved ? body.Content ?? string.Empty : _variables.Resolve(body.Content);
        string? contentType = headers.Remove("Content-Type", out string? ct) ? ct : null;

        HttpContent content;
        if (body.Type == BodyType.FormUrlEncoded)
        {
            List<KeyValuePair<string, string>> pairs = new();
            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.TrimEnd('\r');
                if (trimmed.Length == 0) continue;
                int eq = trimmed.IndexOf('=');
                pairs.Add(eq < 0 ? new(trimmed, string.Empty) : new(trimmed[..eq], trimmed[(eq + 1)..]));
            }
            content = new FormUrlEncodedContent(pairs);
        }
        else
        {
            content = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
            contentType ??= body.Type switch
            {
                BodyType.Json => "application/json; charset=utf-8",
                BodyType.Xml => "application/xml; charset=utf-8",
                _ => "text/plain; charset=utf-8",
            };
        }

        if (contentType is not null)
        {
            content.Headers.Remove("Content-Type");
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }
        return content;
    }

    /// <summary>Header Authorization/API key khai báo tay trong headers thì được giữ, auth không đè.</summary>
    private void ApplyAuth(HttpRequestMessage message, AuthSettings auth, Dictionary<string, string> headers)
    {
        switch (auth.Type)
        {
            case AuthType.Basic when !headers.ContainsKey("Authorization"):
                string raw = $"{_variables.Resolve(auth.Username)}:{_variables.Resolve(auth.Password)}";
                message.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)));
                break;
            case AuthType.Bearer when !headers.ContainsKey("Authorization"):
                message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _variables.Resolve(auth.Token));
                break;
            case AuthType.ApiKey when auth.In == ApiKeyLocation.Header && !string.IsNullOrWhiteSpace(auth.Key):
                string key = _variables.Resolve(auth.Key).Trim();
                if (!headers.ContainsKey(key)) message.Headers.TryAddWithoutValidation(key, _variables.Resolve(auth.Value));
                break;
        }
    }

    private static string AppendQuery(string url, string key, string value)
    {
        int hash = url.IndexOf('#');
        string fragment = hash >= 0 ? url[hash..] : string.Empty;
        string baseUrl = hash >= 0 ? url[..hash] : url;
        string sep = baseUrl.Contains('?') ? (baseUrl.EndsWith('?') || baseUrl.EndsWith('&') ? "" : "&") : "?";
        return $"{baseUrl}{sep}{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}{fragment}";
    }
}
