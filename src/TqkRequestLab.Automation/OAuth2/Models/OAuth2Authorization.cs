using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Automation.OAuth2.Models;

/// <summary>Kết quả gắn token OAuth2 vào một request: cấu hình gốc (trước khi đổi thành Bearer) và token đã gửi.</summary>
public sealed record OAuth2Authorization(AuthSettings Auth, string AccessToken);
