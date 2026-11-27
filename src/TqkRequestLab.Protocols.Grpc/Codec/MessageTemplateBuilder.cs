using System.Text;
using Google.Protobuf.Reflection;

namespace TqkRequestLab.Protocols.Grpc.Codec;

/// <summary>Sinh JSON mẫu có đủ field (giá trị mặc định) để người dùng điền body nhanh. Message đệ quy dừng ở độ sâu giới hạn.</summary>
public class MessageTemplateBuilder
{
    private const int MaxDepth = 4;

    public string Build(MessageDescriptor descriptor)
    {
        StringBuilder sb = new();
        WriteMessage(sb, descriptor, 0, new HashSet<string>(StringComparer.Ordinal));
        return sb.ToString();
    }

    private void WriteMessage(StringBuilder sb, MessageDescriptor descriptor, int indent, HashSet<string> stack)
    {
        if (WellKnownTypes.TryGetParser(descriptor.FullName, out _))
        {
            sb.Append(WellKnownTypes.SampleJson(descriptor.FullName));
            return;
        }
        IList<FieldDescriptor> fields = descriptor.Fields.InDeclarationOrder();
        if (fields.Count == 0 || indent / 2 >= MaxDepth || !stack.Add(descriptor.FullName))
        {
            sb.Append("{}");
            return;
        }
        HashSet<OneofDescriptor> usedOneofs = new();
        List<FieldDescriptor> shown = fields.Where(f => f.RealContainingOneof is null || usedOneofs.Add(f.RealContainingOneof)).ToList();

        sb.Append("{\n");
        for (int i = 0; i < shown.Count; i++)
        {
            FieldDescriptor f = shown[i];
            sb.Append(' ', indent + 2).Append('"').Append(f.JsonName).Append("\": ");
            if (f.IsMap) sb.Append("{}");
            else if (f.IsRepeated) sb.Append("[]");
            else WriteSingle(sb, f, indent + 2, stack);
            sb.Append(i < shown.Count - 1 ? ",\n" : "\n");
        }
        sb.Append(' ', indent).Append('}');
        stack.Remove(descriptor.FullName);
    }

    private void WriteSingle(StringBuilder sb, FieldDescriptor f, int indent, HashSet<string> stack)
    {
        switch (f.FieldType)
        {
            case FieldType.String:
            case FieldType.Bytes:
                sb.Append("\"\"");
                break;
            case FieldType.Bool:
                sb.Append("false");
                break;
            case FieldType.Enum:
                sb.Append('"').Append(f.EnumType.Values.Count > 0 ? f.EnumType.Values[0].Name : "0").Append('"');
                break;
            case FieldType.Int64 or FieldType.UInt64 or FieldType.Fixed64 or FieldType.SFixed64 or FieldType.SInt64:
                sb.Append("\"0\"");
                break;
            case FieldType.Message:
                WriteMessage(sb, f.MessageType, indent, stack);
                break;
            default:
                sb.Append('0');
                break;
        }
    }
}
