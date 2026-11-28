using TqkRequestLab.Core.Models;
using TqkRequestLab.Storage.Codecs;
using TqkRequestLab.Storage.Files;
using TqkRequestLab.Storage.Helpers;
using TqkRequestLab.Storage.Interfaces;

namespace TqkRequestLab.Storage;

/// <summary>
/// Đọc/ghi một thư mục workspace (định dạng mục 4 của kế hoạch).
/// Lỗi đọc từng file không làm hỏng cả lần nạp: file lỗi bị bỏ qua và ghi vào <see cref="LoadErrors"/>.
/// </summary>
public class WorkspaceStore
{
    /// <summary>Khoảng cách <c>order</c> mặc định giữa hai mục mới tạo, chừa chỗ chèn giữa.</summary>
    public const int OrderStep = 10;

    private readonly Dictionary<string, IRequestFileCodec> _codecs;
    private readonly List<string> _loadErrors = new();
    private readonly List<string> _suffixes;

    public WorkspaceStore(string rootPath)
        : this(rootPath, new YamlFileAccess(), null)
    {
    }

    /// <param name="codecs">null thì dùng codec mặc định (http, grpc, mcp, websocket, sse, graphql).</param>
    public WorkspaceStore(string rootPath, YamlFileAccess files, IEnumerable<IRequestFileCodec>? codecs)
    {
        RootPath = Path.GetFullPath(rootPath);
        Files = files;
        _codecs = (codecs ?? [new HttpRequestFileCodec(files), new GrpcRequestFileCodec(files), new McpRequestFileCodec(files),
                new WebSocketRequestFileCodec(files), new SseRequestFileCodec(files), new GraphQlRequestFileCodec(files)])
            .ToDictionary(x => x.Kind, StringComparer.OrdinalIgnoreCase);
        _suffixes = _codecs.Values.Select(x => x.FileSuffix).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        GitIgnore = new GitIgnoreGuard(RootPath, files);
    }

    public string RootPath { get; }

    public YamlFileAccess Files { get; }

    public GitIgnoreGuard GitIgnore { get; }

    /// <summary>Lỗi của lần <see cref="Load"/> gần nhất.</summary>
    public IReadOnlyList<string> LoadErrors => _loadErrors;

    public string WorkspaceFilePath => Path.Combine(RootPath, WorkspaceLayout.WorkspaceFile);
    public string EnvironmentsPath => Path.Combine(RootPath, WorkspaceLayout.EnvironmentsDirectory);
    public string RequestsPath => Path.Combine(RootPath, WorkspaceLayout.RequestsDirectory);
    public string SecretsPath => Path.Combine(RootPath, WorkspaceLayout.SecretsFile);
    public string GrpcPath => Path.Combine(RootPath, WorkspaceLayout.GrpcDirectory);
    public string ProtosPath => Path.Combine(GrpcPath, WorkspaceLayout.ProtosDirectory);
    public string McpPath => Path.Combine(RootPath, WorkspaceLayout.McpDirectory);

    /// <summary>Tạo <c>workspace.yaml</c> nếu chưa có và đảm bảo <c>.gitignore</c>.</summary>
    public void Initialize(string? name = null)
    {
        Directory.CreateDirectory(RootPath);
        if (!File.Exists(WorkspaceFilePath))
            SaveSettings(new WorkspaceSettings { Name = name ?? Path.GetFileName(RootPath) });
        Directory.CreateDirectory(RequestsPath);
        GitIgnore.Ensure();
    }

    public Workspace Load()
    {
        _loadErrors.Clear();
        Workspace workspace = new()
        {
            RootPath = RootPath,
            Settings = LoadSettings(),
            Secrets = LoadSecrets(),
            Requests = LoadRoot(),
        };
        workspace.Environments.AddRange(LoadEnvironments());
        return workspace;
    }

    private WorkspaceSettings LoadSettings()
    {
        WorkspaceFile? file = TryRead<WorkspaceFile>(WorkspaceFilePath);
        return new WorkspaceSettings
        {
            Name = string.IsNullOrWhiteSpace(file?.Name) ? Path.GetFileName(RootPath) : file.Name,
            FormatVersion = file is null || file.FormatVersion <= 0 ? WorkspaceSettings.CurrentFormatVersion : file.FormatVersion,
            Variables = FileModelMapper.ToModel(file?.Variables),
        };
    }

    public bool SaveSettings(WorkspaceSettings settings) => Files.Write(WorkspaceFilePath, new WorkspaceFile
    {
        Name = settings.Name,
        FormatVersion = settings.FormatVersion,
        Variables = FileModelMapper.ToFile(settings.Variables),
    });

    private IEnumerable<EnvironmentSettings> LoadEnvironments()
    {
        if (!Directory.Exists(EnvironmentsPath)) yield break;
        foreach (string path in Directory.EnumerateFiles(EnvironmentsPath, "*" + WorkspaceLayout.YamlExtension)
                     .OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            int errorCount = _loadErrors.Count;
            EnvironmentFile? file = TryRead<EnvironmentFile>(path);
            if (_loadErrors.Count != errorCount) continue;
            yield return new EnvironmentSettings
            {
                Name = string.IsNullOrWhiteSpace(file?.Name) ? Path.GetFileNameWithoutExtension(path) : file.Name,
                Variables = FileModelMapper.ToModel(file?.Variables),
                FilePath = path,
            };
        }
    }

    /// <summary>
    /// File của environment: file đã nạp nếu có; environment mới thì theo slug tên, thêm hậu tố <c>-2</c>, <c>-3</c>... nếu file đã tồn tại
    /// (hai tên khác nhau có thể cùng slug, vd "A B" và "A-B").
    /// </summary>
    public string GetEnvironmentPath(EnvironmentSettings environment)
    {
        if (!string.IsNullOrEmpty(environment.FilePath)) return environment.FilePath;
        string slug = SlugHelper.ToSlug(environment.Name);
        string path = Path.Combine(EnvironmentsPath, slug + WorkspaceLayout.YamlExtension);
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(EnvironmentsPath, $"{slug}-{i}{WorkspaceLayout.YamlExtension}");
        return path;
    }

    /// <summary>Ghi environment và nhớ đường dẫn vào <see cref="EnvironmentSettings.FilePath"/>.</summary>
    public bool SaveEnvironment(EnvironmentSettings environment)
    {
        string path = GetEnvironmentPath(environment);
        environment.FilePath = path;
        return Files.Write(path, new EnvironmentFile
        {
            Name = environment.Name,
            Variables = FileModelMapper.ToFile(environment.Variables),
        });
    }

    /// <summary>
    /// Đổi tên environment VÀ đổi tên file theo slug của tên mới (thêm hậu tố nếu trùng), để tên file luôn khớp tên hiển thị;
    /// slug không đổi thì giữ file. Secret riêng của environment (theo tên) phải được chuyển ở phía gọi.
    /// </summary>
    public void RenameEnvironment(EnvironmentSettings environment, string newName)
    {
        string? oldPath = environment.FilePath;
        environment.Name = newName;
        string slug = SlugHelper.ToSlug(newName);
        if (oldPath is not null && string.Equals(Path.GetFileNameWithoutExtension(oldPath), slug, StringComparison.OrdinalIgnoreCase))
        {
            SaveEnvironment(environment);
            return;
        }
        environment.FilePath = null;
        SaveEnvironment(environment);
        if (oldPath is not null && !string.Equals(Path.GetFullPath(oldPath), Path.GetFullPath(environment.FilePath!), StringComparison.OrdinalIgnoreCase))
            DeleteFile(oldPath);
    }

    /// <summary>true nếu file hiện tại của environment đã khớp slug của <paramref name="name"/> (đổi tên không cần đổi file).</summary>
    public bool KeepsFileName(EnvironmentSettings environment, string name)
        => environment.FilePath is { } path
           && string.Equals(Path.GetFileNameWithoutExtension(path), SlugHelper.ToSlug(name), StringComparison.OrdinalIgnoreCase);

    /// <summary>Xoá file của environment (nếu đã lưu).</summary>
    public void DeleteEnvironment(EnvironmentSettings environment)
    {
        if (environment.FilePath is { } path) DeleteFile(path);
        environment.FilePath = null;
    }

    private void DeleteFile(string path)
    {
        if (!File.Exists(path)) return;
        Files.RaiseFileWriting(path);
        File.Delete(path);
        Files.RaiseFileWritten(path);
    }

    /// <summary>Nội dung file YAML mà <see cref="SaveRequest"/> sẽ ghi cho <paramref name="request"/> (không đụng file thật), để so khác biệt.</summary>
    public string RenderRequest(WorkspaceRequest request)
    {
        string dir = Path.Combine(Path.GetTempPath(), "trl-render", Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(dir, Path.GetFileName(request.FilePath));
            GetCodec(request.Request).Write(path, request.Request);
            return File.ReadAllText(path, System.Text.Encoding.UTF8);
        }
        finally
        {
            try { Directory.Delete(dir, true); }
            catch (IOException) { }
        }
    }

    /// <summary>
    /// Đọc request từ nội dung YAML cùng định dạng file request (ngược với <see cref="RenderRequest"/>), không đụng workspace.
    /// Thiếu <c>kind</c> thì coi là <c>http</c>.
    /// </summary>
    /// <exception cref="NotSupportedException">kind không có codec.</exception>
    /// <exception cref="YamlDotNet.Core.YamlException">YAML sai cú pháp/kiểu.</exception>
    public RequestItem ParseRequest(string yaml)
    {
        string dir = Path.Combine(Path.GetTempPath(), "trl-parse", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            string kind = Files.Deserialize<RequestKindProbe>(yaml)?.Kind ?? HttpRequestItem.KindName;
            if (!_codecs.TryGetValue(kind, out IRequestFileCodec? codec))
                throw new NotSupportedException($"Unsupported request kind '{kind}'.");
            string path = Path.Combine(dir, "request" + codec.FileSuffix);
            File.WriteAllText(path, yaml, new System.Text.UTF8Encoding(false));
            return codec.Read(path);
        }
        finally
        {
            try { Directory.Delete(dir, true); }
            catch (IOException) { }
        }
    }

    /// <summary>Xoá file request và gỡ nó khỏi folder cha trong bộ nhớ.</summary>
    public void DeleteRequest(WorkspaceRequest request)
    {
        DeleteFile(request.FilePath);
        request.Parent.Requests.Remove(request);
    }

    /// <summary>Xoá cả thư mục của folder (mọi request và folder con) và gỡ nó khỏi folder cha trong bộ nhớ. Không xoá được gốc.</summary>
    public void DeleteFolder(WorkspaceFolder folder)
    {
        if (folder.Parent is null) throw new InvalidOperationException("Cannot delete the root folder.");
        if (Directory.Exists(folder.DirectoryPath))
        {
            Files.RaiseFileWriting(folder.DirectoryPath);
            PrepareForDelete(folder.DirectoryPath);
            Directory.Delete(folder.DirectoryPath, true);
            Files.RaiseFileWritten(folder.DirectoryPath);
        }
        folder.Parent.Folders.Remove(folder);
    }

    /// <summary>
    /// Bỏ cờ ReadOnly của file bên trong (để <see cref="Directory.Delete(string, bool)"/> xoá được) và gỡ trước các junction/symlink thư mục
    /// mà không đi vào chúng: file ở đích nằm ngoài folder, không được đụng. Gỡ trước vì xoá đệ quy của .NET báo lỗi truy cập với junction.
    /// </summary>
    private static void PrepareForDelete(string directory)
    {
        EnumerationOptions options = new() { AttributesToSkip = 0 };
        foreach (string sub in Directory.EnumerateDirectories(directory, "*", options))
        {
            if (File.GetAttributes(sub).HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(sub, false);
            else PrepareForDelete(sub);
        }
        foreach (string file in Directory.EnumerateFiles(directory, "*", options))
            if (!File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) File.SetAttributes(file, FileAttributes.Normal);
    }

    private SecretSettings LoadSecrets()
    {
        SecretsFile? file = TryRead<SecretsFile>(SecretsPath);
        SecretSettings secrets = new() { Variables = FileModelMapper.ToModel(file?.Variables) };
        if (file?.Environments is not null)
            foreach ((string env, Dictionary<string, string> vars) in file.Environments)
                secrets.Environments[env] = FileModelMapper.ToModel(vars);
        return secrets;
    }

    /// <summary>Ghi secret; luôn đảm bảo <c>.gitignore</c> trước để file không lọt vào git.</summary>
    public bool SaveSecrets(SecretSettings secrets)
    {
        GitIgnore.Ensure();
        return Files.Write(SecretsPath, new SecretsFile
        {
            Variables = FileModelMapper.ToFile(secrets.Variables),
            Environments = secrets.Environments.Count == 0
                ? null
                : secrets.Environments.ToDictionary(x => x.Key, x => new Dictionary<string, string>(x.Value)),
        });
    }

    /// <summary>
    /// Gốc cây là <c>requests/</c>; <c>grpc/</c> và <c>mcp/</c> (mục 4 kế hoạch) nằm ngoài <c>requests/</c> trên đĩa
    /// nhưng được treo vào cuối gốc như folder con để hiện chung một cây.
    /// </summary>
    private WorkspaceFolder LoadRoot()
    {
        WorkspaceFolder root = LoadFolder(RequestsPath, null);
        foreach (string extra in new[] { GrpcPath, McpPath })
        {
            if (!Directory.Exists(extra)) continue;
            WorkspaceFolder folder = LoadFolder(extra, root);
            folder.InheritsHeadersAndAuth = false;
            if (string.IsNullOrWhiteSpace(folder.Settings.Name)) folder.Settings.Name = Path.GetFileName(extra);
            root.Folders.Add(folder);
        }
        return root;
    }

    /// <summary>
    /// Folder mặc định cho request mới của <paramref name="kind"/> khi người dùng đang đứng ở gốc:
    /// <c>grpc/</c> cho gRPC, <c>mcp/</c> cho MCP (tạo thư mục nếu chưa có), còn lại là gốc <c>requests/</c>.
    /// </summary>
    public WorkspaceFolder GetDefaultFolder(Workspace workspace, string kind)
    {
        string? directory = kind switch
        {
            GrpcRequestItem.KindName => GrpcPath,
            McpRequestItem.KindName => McpPath,
            _ => null,
        };
        if (directory is null) return workspace.Requests;
        WorkspaceFolder? existing = workspace.Requests.Folders.FirstOrDefault(f => string.Equals(f.DirectoryPath, directory, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;
        Directory.CreateDirectory(directory);
        WorkspaceFolder folder = new()
        {
            DirectoryPath = directory,
            Parent = workspace.Requests,
            Settings = new FolderSettings { Name = Path.GetFileName(directory) },
            InheritsHeadersAndAuth = false,
        };
        workspace.Requests.Folders.Add(folder);
        return folder;
    }

    private WorkspaceFolder LoadFolder(string directory, WorkspaceFolder? parent)
    {
        WorkspaceFolder folder = new() { DirectoryPath = directory, Parent = parent };
        if (!Directory.Exists(directory)) return folder;

        FolderFile? file = TryRead<FolderFile>(Path.Combine(directory, WorkspaceLayout.FolderFile));
        if (file is not null)
        {
            folder.Settings = new FolderSettings
            {
                Name = file.Name,
                Order = file.Order,
                Headers = FileModelMapper.ToModel(file.Headers),
                Auth = FileModelMapper.ToModel(file.Auth),
                Variables = FileModelMapper.ToModel(file.Variables),
            };
        }

        foreach (string sub in Directory.EnumerateDirectories(directory))
        {
            string name = Path.GetFileName(sub);
            if (name.StartsWith('.')) continue;
            if (string.Equals(sub, ProtosPath, StringComparison.OrdinalIgnoreCase)) continue;
            folder.Folders.Add(LoadFolder(sub, folder));
        }
        folder.Folders.Sort((a, b) =>
        {
            int c = a.Settings.Order.CompareTo(b.Settings.Order);
            return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        });

        foreach (string path in Directory.EnumerateFiles(directory, "*" + WorkspaceLayout.YamlExtension))
        {
            if (!_suffixes.Any(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase))) continue;
            RequestItem? request = TryReadRequest(path);
            if (request is not null)
                folder.Requests.Add(new WorkspaceRequest { FilePath = path, Request = request, Parent = folder });
        }
        SortRequests(folder);
        return folder;
    }

    public static void SortRequests(WorkspaceFolder folder) => folder.Requests.Sort((a, b) =>
    {
        int c = a.Request.Order.CompareTo(b.Request.Order);
        return c != 0 ? c : StringComparer.OrdinalIgnoreCase.Compare(a.Request.Name, b.Request.Name);
    });

    private RequestItem? TryReadRequest(string path)
    {
        try
        {
            string kind = Files.Read<RequestKindProbe>(path)?.Kind
                ?? _codecs.Values.FirstOrDefault(c => path.EndsWith(c.FileSuffix, StringComparison.OrdinalIgnoreCase))?.Kind
                ?? HttpRequestItem.KindName;
            if (!_codecs.TryGetValue(kind, out IRequestFileCodec? codec))
            {
                _loadErrors.Add($"{path}: unsupported kind '{kind}'.");
                return null;
            }
            return codec.Read(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
        {
            _loadErrors.Add($"{path}: {ex.Message}");
            return null;
        }
    }

    private T? TryRead<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try
        {
            return Files.Read<T>(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
        {
            _loadErrors.Add($"{path}: {ex.Message}");
            return null;
        }
    }

    public bool SaveFolderSettings(WorkspaceFolder folder) => Files.Write(
        Path.Combine(folder.DirectoryPath, WorkspaceLayout.FolderFile),
        new FolderFile
        {
            Name = folder.Settings.Name,
            Order = folder.Settings.Order,
            Headers = FileModelMapper.ToFile(folder.Settings.Headers),
            Auth = FileModelMapper.ToFile(folder.Settings.Auth),
            Variables = FileModelMapper.ToFile(folder.Settings.Variables),
        });

    public bool SaveRequest(WorkspaceRequest request) => GetCodec(request.Request).Write(request.FilePath, request.Request);

    /// <summary>Thêm request mới vào cuối folder: tên file là slug của tên (thêm hậu tố số nếu trùng), <c>order</c> = lớn nhất + <see cref="OrderStep"/>.</summary>
    public WorkspaceRequest CreateRequest(WorkspaceFolder folder, RequestItem request)
    {
        GetCodec(request);
        request.Order = (folder.Requests.Count == 0 ? 0 : folder.Requests.Max(x => x.Request.Order)) + OrderStep;

        WorkspaceRequest created = new()
        {
            FilePath = GetUniqueRequestPath(folder.DirectoryPath, request.Name, GetCodec(request).FileSuffix),
            Request = request,
            Parent = folder,
        };
        SaveRequest(created);
        folder.Requests.Add(created);
        SortRequests(folder);
        return created;
    }

    /// <summary>Tạo thư mục con mới (kèm <c>_folder.yaml</c> lưu tên và order).</summary>
    public WorkspaceFolder CreateFolder(WorkspaceFolder parent, string name)
    {
        string slug = SlugHelper.ToSlug(name);
        string path = Path.Combine(parent.DirectoryPath, slug);
        for (int i = 2; Directory.Exists(path); i++) path = Path.Combine(parent.DirectoryPath, $"{slug}-{i}");
        Directory.CreateDirectory(path);

        WorkspaceFolder folder = new()
        {
            DirectoryPath = path,
            Parent = parent,
            Settings = new FolderSettings
            {
                Name = name,
                Order = (parent.Folders.Count == 0 ? 0 : parent.Folders.Max(x => x.Settings.Order)) + OrderStep,
            },
        };
        SaveFolderSettings(folder);
        parent.Folders.Add(folder);
        return folder;
    }

    private static string GetUniqueRequestPath(string directory, string name, string suffix)
    {
        string slug = SlugHelper.ToSlug(name);
        string path = Path.Combine(directory, slug + suffix);
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(directory, $"{slug}-{i}{suffix}");
        return path;
    }

    private IRequestFileCodec GetCodec(RequestItem request)
        => _codecs.TryGetValue(request.Kind, out IRequestFileCodec? codec)
            ? codec
            : throw new NotSupportedException($"No codec for request kind '{request.Kind}'.");
}
