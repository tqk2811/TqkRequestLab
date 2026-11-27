namespace TqkRequestLab.Core.Models;

/// <summary>Nội dung <c>.secrets.local.yaml</c> (không vào git).</summary>
public class SecretSettings
{
    /// <summary>Secret dùng cho mọi environment.</summary>
    public Dictionary<string, string> Variables { get; set; } = new();

    /// <summary>Secret riêng theo tên environment, đè lên <see cref="Variables"/>.</summary>
    public Dictionary<string, Dictionary<string, string>> Environments { get; set; } = new();
}
