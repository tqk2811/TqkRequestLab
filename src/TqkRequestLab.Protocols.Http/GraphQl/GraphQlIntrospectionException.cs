namespace TqkRequestLab.Protocols.Http.GraphQl;

/// <summary>Không lấy được schema bằng introspection; <see cref="Exception.Message"/> hiện thẳng cho người dùng.</summary>
public class GraphQlIntrospectionException : Exception
{
    public GraphQlIntrospectionException(string message)
        : base(message)
    {
    }
}
