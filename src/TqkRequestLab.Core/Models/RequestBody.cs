using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>Body của request HTTP.</summary>
public class RequestBody
{
    public BodyType Type { get; set; } = BodyType.None;

    /// <summary>Nội dung văn bản (có thể chứa biến). Với <see cref="BodyType.FormUrlEncoded"/> là các dòng <c>key=value</c>.</summary>
    public string? Content { get; set; }
}
