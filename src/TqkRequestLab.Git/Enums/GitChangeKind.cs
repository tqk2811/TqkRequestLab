namespace TqkRequestLab.Git.Enums;

/// <summary>Kiểu thay đổi của một file trong working tree.</summary>
public enum GitChangeKind
{
    Added,
    Modified,
    Deleted,
    Renamed,
    Conflicted,
}
