using TqkRequestLab.Core.Interfaces;

namespace TqkRequestLab.Core.Models;

/// <summary>Đầu vào cho <see cref="IRequestExecutor"/>.</summary>
/// <param name="Request">Bản sao request đã gộp header/auth kế thừa từ folder; chuỗi còn nguyên biến.</param>
/// <param name="Variables">Bộ thay biến theo đúng thứ tự ưu tiên.</param>
public record RequestExecutionContext(RequestItem Request, IVariableResolver Variables);
