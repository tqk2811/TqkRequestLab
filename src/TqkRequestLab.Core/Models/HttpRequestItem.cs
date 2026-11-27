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

    public override RequestItem Clone() => new HttpRequestItem
    {
        Name = Name,
        Order = Order,
        Variables = new(Variables),
        Scripts = Scripts.Clone(),
        Method = Method,
        Url = Url,
        Headers = new(Headers),
        Body = new RequestBody { Type = Body.Type, Content = Body.Content },
        Auth = Auth.Clone(),
    };
}
