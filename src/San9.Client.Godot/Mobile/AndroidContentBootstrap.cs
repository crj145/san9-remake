using System.IO.Compression;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace San9.Client.Godot;

/// <summary>Imports a complete converted content archive through Android's document picker.</summary>
internal static class AndroidContentBootstrap
{
    private const int CopyBufferBytes = 4 * 1024 * 1024;
    private const int MaximumEntries = 10_000;
    private const long MaximumEntryBytes = 64L * 1024 * 1024;
    private const long MaximumPackageBytes = 1024L * 1024 * 1024;
    private const string ReadyMarker = ".android-content-ready";

    public static bool NeedsInstall(string contentRoot) =>
        !File.Exists(Path.Combine(contentRoot, "catalog.json")) ||
        !File.Exists(Path.Combine(contentRoot, ReadyMarker));

    public static async Task<string?> PickArchiveAsync(Node owner, CancellationToken token)
    {
        var completion = new TaskCompletionSource<string?>();
        var dialog = new FileDialog
        {
            Title = "选择完整游戏内容包",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            UseNativeDialog = true,
        };
        dialog.AddFilter("*.zip,*.ZIP", "完整游戏内容包", "application/zip");
        dialog.FileSelected += path => completion.TrySetResult(path);
        dialog.Canceled += () => completion.TrySetResult(null);
        owner.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
        using var registration = token.Register(() => completion.TrySetCanceled(token));
        try
        {
            return await completion.Task;
        }
        finally
        {
            if (GodotObject.IsInstanceValid(dialog))
            {
                dialog.Hide();
                dialog.QueueFree();
            }
        }
    }

    public static async Task InstallAsync(string selectedPath, string contentRoot, Func<Task> nextFrame,
        Action<string> progress, CancellationToken token)
    {
        string root = Path.GetFullPath(contentRoot);
        string parent = Path.GetDirectoryName(root)
            ?? throw new InvalidDataException("完整游戏内容目录没有父目录。");
        Directory.CreateDirectory(parent);
        string privateArchive = Path.Combine(parent, ".android-content-import.zip");
        try
        {
            using GodotFileAccess? input = GodotFileAccess.Open(selectedPath, GodotFileAccess.ModeFlags.Read);
            if (input is null)
                throw new IOException($"无法打开完整游戏内容包（{GodotFileAccess.GetOpenError()}）。");
            long total = checked((long)input.GetLength());
            if (total > MaximumPackageBytes) throw new InvalidDataException("完整游戏内容包过大。");
            long copied = 0;
            await using (var output = new FileStream(privateArchive, FileMode.Create, System.IO.FileAccess.Write,
                FileShare.None, 2 * 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    byte[] chunk = input.GetBuffer(CopyBufferBytes);
                    if (chunk.Length == 0) break;
                    await output.WriteAsync(chunk.AsMemory(), token);
                    copied += chunk.Length;
                    if (total > 0) progress($"正在复制完整游戏内容包… {Math.Min(100, copied * 100 / total)}%");
                    await nextFrame();
                }
                await output.FlushAsync(token);
            }
            progress("正在解包并更新全部剧本、共享资源与媒体…");
            await Task.Run(() => ExtractAndPublish(privateArchive, root, token), token);
        }
        finally
        {
            if (File.Exists(privateArchive)) File.Delete(privateArchive);
        }
    }

    internal static void ExtractAndPublish(string archivePath, string contentRoot, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string root = Path.GetFullPath(contentRoot);
        string parent = Path.GetDirectoryName(root)
            ?? throw new InvalidDataException("完整游戏内容目录没有父目录。");
        string staging = Path.Combine(parent, ".content-staging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(archivePath);
            if (archive.Entries.Count > MaximumEntries) throw new InvalidDataException("完整游戏内容包文件数量过多。");
            long total = 0;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (entry.FullName.EndsWith('/')) continue;
                string relative = entry.FullName.Replace('\\', '/');
                if (relative.StartsWith('/') || relative.Contains('\0'))
                    throw new InvalidDataException("完整游戏内容包包含无效路径。");
                string destination = Path.GetFullPath(Path.Combine(staging,
                    relative.Replace('/', Path.DirectorySeparatorChar)));
                if (!destination.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("完整游戏内容包包含越界路径。");
                if (entry.Length > MaximumEntryBytes || total + entry.Length > MaximumPackageBytes)
                    throw new InvalidDataException("完整游戏内容包解压后过大。");
                total += entry.Length;
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using Stream input = entry.Open();
                using var output = new FileStream(destination, FileMode.CreateNew, System.IO.FileAccess.Write,
                    FileShare.None, 128 * 1024, FileOptions.SequentialScan);
                input.CopyTo(output, 128 * 1024);
            }
            if (!File.Exists(Path.Combine(staging, "catalog.json")))
                throw new InvalidDataException("完整游戏内容包缺少 catalog.json。");
            Publish(staging, root, token);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static void Publish(string staging, string contentRoot, CancellationToken token)
    {
        Directory.CreateDirectory(contentRoot);
        string parent = Path.GetDirectoryName(contentRoot)
            ?? throw new InvalidDataException("完整游戏内容目录没有父目录。");
        string backupRoot = Path.Combine(parent, ".content-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backupRoot);
        var installed = new List<(string Source, string Target)>();
        var backedUp = new List<(string Target, string Backup)>();
        bool markerWritten = false;
        try
        {
            string[] entries = Directory.EnumerateFileSystemEntries(staging)
                .OrderBy(path => string.Equals(Path.GetFileName(path), "catalog.json",
                    StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToArray();
            foreach (string source in entries)
            {
                token.ThrowIfCancellationRequested();
                string name = Path.GetFileName(source);
                string target = Path.Combine(contentRoot, name);
                if (File.Exists(target) || Directory.Exists(target))
                {
                    string backup = Path.Combine(backupRoot, name);
                    if (Directory.Exists(target)) Directory.Move(target, backup);
                    else File.Move(target, backup);
                    backedUp.Add((target, backup));
                }
                if (Directory.Exists(source)) Directory.Move(source, target);
                else File.Move(source, target);
                installed.Add((source, target));
            }
            token.ThrowIfCancellationRequested();
            File.WriteAllText(Path.Combine(contentRoot, ReadyMarker), DateTimeOffset.UtcNow.ToString("O"));
            markerWritten = true;
        }
        catch
        {
            for (int index = installed.Count - 1; index >= 0; index--)
            {
                var item = installed[index];
                if (Directory.Exists(item.Target) && !Directory.Exists(item.Source))
                    Directory.Move(item.Target, item.Source);
                else if (File.Exists(item.Target) && !File.Exists(item.Source)) File.Move(item.Target, item.Source);
            }
            for (int index = backedUp.Count - 1; index >= 0; index--)
            {
                var item = backedUp[index];
                if (Directory.Exists(item.Backup) && !Directory.Exists(item.Target))
                    Directory.Move(item.Backup, item.Target);
                else if (File.Exists(item.Backup) && !File.Exists(item.Target)) File.Move(item.Backup, item.Target);
            }
            if (markerWritten) File.Delete(Path.Combine(contentRoot, ReadyMarker));
            throw;
        }
        finally
        {
            if (Directory.Exists(backupRoot)) Directory.Delete(backupRoot, recursive: true);
        }
    }
}