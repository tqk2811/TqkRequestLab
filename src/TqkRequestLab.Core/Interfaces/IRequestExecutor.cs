using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Core.Interfaces;

/// <summary>Bộ gửi request cho một loại (<see cref="RequestItem.Kind"/>). Mỗi giao thức là một project cài interface này.</summary>
public interface IRequestExecutor
{
    /// <summary>Giá trị <see cref="RequestItem.Kind"/> mà bộ này xử lý.</summary>
    string Kind { get; }

    /// <param name="context">Request đã gộp phần kế thừa từ folder, kèm bộ thay biến.</param>
    Task<RequestResult> ExecuteAsync(RequestExecutionContext context, CancellationToken cancellationToken = default);
}
