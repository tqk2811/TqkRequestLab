namespace TqkRequestLab.Wpf.Enums;

/// <summary>Trạng thái một request trong cửa sổ chạy collection; tên dùng làm khoá chuỗi <c>Runner.State.*</c>.</summary>
public enum RunItemState
{
    Pending,
    Running,
    Passed,
    Failed,
    Skipped,
}
