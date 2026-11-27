namespace TqkRequestLab.Wpf.Enums;

/// <summary>Cách xử lý khi request đang sửa (chưa lưu) bị đổi trên đĩa.</summary>
public enum ConflictChoice
{
    /// <summary>Giữ bản đang sửa và ghi đè bản trên đĩa.</summary>
    KeepMine,

    /// <summary>Bỏ phần đang sửa, nạp bản trên đĩa.</summary>
    LoadDisk,
}
