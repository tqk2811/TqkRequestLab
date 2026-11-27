using TqkRequestLab.Core.Enums;

namespace TqkRequestLab.Core.Models;

/// <summary>Một dòng trong log stream (gRPC stream, MCP...).</summary>
/// <param name="Offset">Thời điểm tính từ lúc bắt đầu gửi.</param>
public record StreamMessage(TimeSpan Offset, StreamDirection Direction, string Content);
