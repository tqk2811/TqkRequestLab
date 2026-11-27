namespace TqkRequestLab.Protocols.Grpc;

/// <summary>Không nạp được mô tả service (file <c>.proto</c> lỗi, server không bật reflection...) hoặc body JSON không khớp message.</summary>
public class GrpcSchemaException : Exception
{
    public GrpcSchemaException(string message) : base(message)
    {
    }

    public GrpcSchemaException(string message, Exception inner) : base(message, inner)
    {
    }
}
