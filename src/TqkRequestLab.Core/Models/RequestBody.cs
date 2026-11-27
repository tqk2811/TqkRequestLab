using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>Body của request HTTP.</summary>
public class RequestBody
{
    public BodyType Type { get; set; } = BodyType.None;

    /// <summary>Nội dung văn bản (có thể chứa biến). Với <see cref="BodyType.FormUrlEncoded"/> là các dòng <c>key=value</c>.</summary>
    public string? Content { get; set; }

    /// <summary>
    /// true khi <see cref="Content"/> đã thay biến sẵn (vd payload GraphQL dựng từ query/variables): bộ gửi không thay lần nữa,
    /// tránh giá trị biến chứa <c>{{...}}</c> bị nở tiếp. Không lưu ra file.
    /// </summary>
    public bool IsResolved { get; set; }
}
