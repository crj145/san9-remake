using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace San9.Client.Godot;

/// <summary>Stages, validates, and atomically publishes a private mobile source generation.</summary>
public sealed class MobileAtlasPackageStore
{
    public const int CurrentSchemaVersion = 1;
    public const long MaximumFileBytes = 256L * 1024 * 1024;
    public const long MaximumGenerationBytes = 512L * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _root;
    private readonly string _generations;
    private readonly string _active;

    public MobileAtlasPackageStore(string contentRoot)
    {
        _root = Path.GetFullPath(contentRoot);
        _generations = Path.Combine(_root, "generations");
        _active = Path.Combine(_root, "active.json");
    }

    public string ContentRoot => _root;

    public async Task<MobileAtlasPackage> ImportAsync(IReadOnlyList<string> selectedPaths,
        Func<string, CancellationToken, Task> validate, Action<string>? progress, CancellationToken token)
    {
        if (selectedPaths.Count == 0) throw new InvalidDataException("没有选择数据文件。");
        Directory.CreateDirectory(_root);
        CleanupStaging();
        using var archives = new SourceArchives();
        var sources = Collect(selectedPaths, archives);
        string[] missing = MobileAtlasFiles.RequiredNames.Where(name => !sources.ContainsKey(name)).ToArray();
        if (missing.Length != 0) throw new InvalidDataException("缺少数据文件：" + string.Join("、", missing));

        string generation = $"{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}"[..32];
        string staging = Path.Combine(_root, ".staging-" + generation);
        Directory.CreateDirectory(staging);
        var copied = new List<MobileAtlasManifestFile>();
        long total = 0;
        try
        {
            foreach (string name in MobileAtlasFiles.RequiredNames)
            {
                token.ThrowIfCancellationRequested();
                var source = sources[name];
                if (source.Bytes > MaximumFileBytes || total + source.Bytes > MaximumGenerationBytes)
                    throw new InvalidDataException($"数据文件过大：{name}");
                progress?.Invoke($"正在导入 {name}");
                string destination = Path.Combine(staging, name);
                string hash = await CopyAsync(source, destination, token);
                copied.Add(new(name, new FileInfo(destination).Length, hash));
                total += source.Bytes;
            }
            token.ThrowIfCancellationRequested();
            progress?.Invoke("正在校验剧本、名册与地形数据…");
            await validate(staging, token);
            token.ThrowIfCancellationRequested();

            Directory.CreateDirectory(_generations);
            string published = Path.Combine(_generations, generation);
            Directory.Move(staging, published);
            var manifest = new MobileAtlasManifest(CurrentSchemaVersion, generation, DateTimeOffset.UtcNow,
                copied.ToArray());
            await PublishManifestAsync(manifest, token);
            CleanupGenerations(generation);
            return Package(manifest, published);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    public async Task<MobileAtlasPackage?> LoadActiveAsync(bool verifyHashes, CancellationToken token)
    {
        if (!File.Exists(_active)) return null;
        await using var input = new FileStream(_active, FileMode.Open, FileAccess.Read, FileShare.Read,
            16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var manifest = await JsonSerializer.DeserializeAsync<MobileAtlasManifest>(input, Json, token)
            ?? throw new InvalidDataException("移动图鉴清单为空。");
        if (manifest.SchemaVersion != CurrentSchemaVersion || string.IsNullOrWhiteSpace(manifest.Generation) ||
            manifest.Generation.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0)
            throw new InvalidDataException("移动图鉴清单版本或目录无效。");
        string directory = Path.Combine(_generations, manifest.Generation);
        if (!Directory.Exists(directory)) throw new InvalidDataException("移动图鉴数据目录不存在，请重新导入。");

        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in MobileAtlasFiles.RequiredNames)
        {
            token.ThrowIfCancellationRequested();
            var recorded = manifest.Files.SingleOrDefault(file => file.Name == name)
                ?? throw new InvalidDataException($"移动图鉴清单缺少 {name}。");
            string path = Path.Combine(directory, name);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != recorded.Bytes)
                throw new InvalidDataException($"移动图鉴数据已损坏：{name}");
            if (verifyHashes && !string.Equals(recorded.Sha256, await HashAsync(path, token),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"移动图鉴数据校验失败：{name}");
            files.Add(name, path);
        }
        return new(directory, manifest.Generation, files);
    }

    private Dictionary<string, SourceEntry> Collect(IReadOnlyList<string> paths, SourceArchives archives)
    {
        var result = new Dictionary<string, SourceEntry>(StringComparer.Ordinal);
        void Add(string? canonical, SourceEntry entry)
        {
            if (canonical is null) return;
            if (!result.TryAdd(canonical, entry))
                throw new InvalidDataException($"存在重复的数据文件：{canonical}");
        }
        foreach (string selected in paths)
        {
            if (Directory.Exists(selected))
            {
                foreach (string file in Directory.EnumerateFiles(selected))
                    Add(MobileAtlasFiles.Canonical(file), new(file, new FileInfo(file).Length));
                continue;
            }
            if (!File.Exists(selected)) throw new FileNotFoundException("所选数据文件不存在。", selected);
            if (string.Equals(Path.GetExtension(selected), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                var archive = ZipFile.OpenRead(selected);
                archives.Items.Add(archive);
                foreach (var entry in archive.Entries.Where(entry => entry.Length > 0))
                    Add(MobileAtlasFiles.Canonical(entry.FullName), new(archive, entry, entry.Length));
                continue;
            }
            Add(MobileAtlasFiles.Canonical(selected), new(selected, new FileInfo(selected).Length));
        }
        return result;
    }

    private static async Task<string> CopyAsync(SourceEntry source, string destination, CancellationToken token)
    {
        await using Stream input = source.Zip is null
            ? new FileStream(source.Path!, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan)
            : source.Entry!.Open();
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        long written = 0;
        while (true)
        {
            int count = await input.ReadAsync(buffer, token);
            if (count == 0) break;
            written += count;
            if (written > MaximumFileBytes) throw new InvalidDataException($"数据文件过大：{source.DisplayName}");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), token);
        }
        await output.FlushAsync(token);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private async Task PublishManifestAsync(MobileAtlasManifest manifest, CancellationToken token)
    {
        string temporary = Path.Combine(_root, $".active-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 16 * 1024, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(output, manifest, Json, token);
                await output.FlushAsync(token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, _active, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private MobileAtlasPackage Package(MobileAtlasManifest manifest, string directory) => new(directory,
        manifest.Generation, MobileAtlasFiles.RequiredNames.ToDictionary(name => name,
            name => Path.Combine(directory, name), StringComparer.Ordinal));

    private void CleanupGenerations(string activeGeneration)
    {
        if (!Directory.Exists(_generations)) return;
        foreach (string directory in Directory.EnumerateDirectories(_generations)
            .OrderByDescending(directory => Path.GetFileName(directory) ?? "", StringComparer.Ordinal).Skip(2))
        {
            if (string.Equals(Path.GetFileName(directory), activeGeneration, StringComparison.Ordinal)) continue;
            if (Path.GetFullPath(directory).StartsWith(_root + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)) Directory.Delete(directory, recursive: true);
        }
    }

    private void CleanupStaging()
    {
        if (!Directory.Exists(_root)) return;
        foreach (string directory in Directory.EnumerateDirectories(_root, ".staging-*"))
            Directory.Delete(directory, recursive: true);
    }

    private static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(input, token));
    }

    private sealed record SourceEntry(string? Path, long Bytes)
    {
        public SourceEntry(ZipArchive archive, ZipArchiveEntry entry, long bytes) : this(null, bytes)
        {
            Zip = archive;
            Entry = entry;
        }
        public ZipArchive? Zip { get; }
        public ZipArchiveEntry? Entry { get; }
        public string DisplayName => Path is null ? Entry?.FullName ?? "ZIP 数据项" : System.IO.Path.GetFileName(Path);
    }

    private sealed class SourceArchives : IDisposable
    {
        public List<ZipArchive> Items { get; } = [];
        public void Dispose()
        {
            foreach (var archive in Items) archive.Dispose();
        }
    }
}
