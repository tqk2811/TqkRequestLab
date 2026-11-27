using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;

namespace TqkRequestLab.Wpf.ViewModels;

/// <summary>Một dòng trong tab Stream của khung response.</summary>
public class StreamMessageViewModel
{
    public StreamMessageViewModel(StreamMessage message)
    {
        Message = message;
    }

    public StreamMessage Message { get; }

    public string TimeText => $"{Message.Offset.TotalMilliseconds:0} ms";

    /// <summary>Ký hiệu chiều: gửi đi, nhận về, thông tin.</summary>
    public string DirectionText => Message.Direction switch
    {
        StreamDirection.Sent => "→",
        StreamDirection.Received => "←",
        _ => "•",
    };

    public bool IsSent => Message.Direction == StreamDirection.Sent;

    public bool IsReceived => Message.Direction == StreamDirection.Received;

    public string Content => Message.Content;
}
