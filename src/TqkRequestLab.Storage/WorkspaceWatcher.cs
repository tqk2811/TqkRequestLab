using System.Collections.Concurrent;

namespace TqkRequestLab.Storage;

/// <summary>
/// Theo dõi thay đổi file trong workspace (vd sau <c>git pull</c>) và phát <see cref="Changed"/> sau một khoảng gom (debounce).
/// Bỏ qua <c>.git/</c>, <c>.trl/</c> và các file chính app vừa ghi qua <see cref="YamlFileAccess"/>.
/// Tự tạo và tự dispose <see cref="FileSystemWatcher"/>; không dispose <see cref="YamlFileAccess"/> nhận từ ngoài.
/// <see cref="Changed"/> phát trên thread pool, phía UI tự chuyển về dispatcher.
/// </summary>
public sealed class WorkspaceWatcher : IDisposable
{
    private static readonly TimeSpan _ownWriteWindow = TimeSpan.FromSeconds(2);

    private readonly string _rootPath;
    private readonly YamlFileAccess _files;
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private readonly TimeSpan _debounce;
    private readonly ConcurrentDictionary<string, DateTime> _ownWrites = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public WorkspaceWatcher(string rootPath, YamlFileAccess files, TimeSpan? debounce = null)
    {
        _rootPath = Path.GetFullPath(rootPath);
        _files = files;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(400);
        _timer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        _files.FileWriting += OnOwnWrite;
        _files.FileWritten += OnOwnWrite;

        _watcher = new FileSystemWatcher(_rootPath)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        _watcher.Changed += OnFsEvent;
        _watcher.Created += OnFsEvent;
        _watcher.Deleted += OnFsEvent;
        _watcher.Renamed += (s, e) =>
        {
            OnFsEvent(s, new FileSystemEventArgs(WatcherChangeTypes.Deleted, Path.GetDirectoryName(e.OldFullPath)!, e.OldName));
            OnFsEvent(s, e);
        };
        _watcher.Error += (_, _) => Schedule(_rootPath);
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Danh sách đường dẫn đã đổi trong đợt gom.</summary>
    public event Action<IReadOnlyList<string>>? Changed;

    private void OnOwnWrite(string path) => _ownWrites[path] = DateTime.UtcNow;

    private void OnFsEvent(object sender, FileSystemEventArgs e)
    {
        string full = e.FullPath;
        if (IsIgnored(full)) return;
        // Changed của thư mục chỉ là metadata (Windows ghi trễ, vd khi duyệt thư mục); đổi nội dung thật đã có sự kiện của file bên trong.
        if (e.ChangeType == WatcherChangeTypes.Changed && Directory.Exists(full)) return;
        if (e.ChangeType != WatcherChangeTypes.Deleted
            && _ownWrites.TryGetValue(full, out DateTime at)
            && DateTime.UtcNow - at < _ownWriteWindow)
            return;
        Schedule(full);
    }

    private bool IsIgnored(string fullPath)
    {
        string relative = Path.GetRelativePath(_rootPath, fullPath);
        string first = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        return first is ".git" or WorkspaceLayout.LocalDataDirectory or ".vs";
    }

    private void Schedule(string path)
    {
        if (_disposed) return;
        _pending[path] = 0;
        try { _timer.Change(_debounce, Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { }
    }

    private void Flush()
    {
        if (_disposed) return;
        List<string> paths = new();
        foreach (string key in _pending.Keys)
            if (_pending.TryRemove(key, out _)) paths.Add(key);
        if (paths.Count > 0) Changed?.Invoke(paths);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _files.FileWriting -= OnOwnWrite;
        _files.FileWritten -= OnOwnWrite;
        _watcher.Dispose();
        _timer.Dispose();
    }
}
