namespace TqkRequestLab.Core.Models;

/// <summary>Request HTTP/REST.</summary>
public class HttpRequestItem : RequestItem
{
    public const string KindName = "http";

    public override string Kind => KindName;

    public string Method { get; set; } = "GET";

    public string Url { get; set; } = string.Empty;

    /// <summary>Header theo thứ tự khai báo.</summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    public RequestBody Body { get; set; } = new();

    public AuthSettings Auth { get; set; } = new();
}
