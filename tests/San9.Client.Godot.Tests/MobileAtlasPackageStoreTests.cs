using System.IO.Compression;

namespace San9.Client.Godot.Tests;

public sealed class MobileAtlasPackageStoreTests
{
    [Fact]
    public async Task ImportingAZipPublishesOnlyAfterValidationAndReloadsByHash()
    {
        using var workspace = new TemporaryDirectory();
        string archive = workspace.WriteRequiredZip("atlas.zip", name => $"source:{name}");
        string content = Path.Combine(workspace.Path, "private", "mobile-atlas");
        var store = new MobileAtlasPackageStore(content);
        bool validated = false;
        var package = await store.ImportAsync([archive], (directory, token) =>
        {
            Assert.False(File.Exists(Path.Combine(content, "active.json")));
            validated = MobileAtlasFiles.RequiredNames.All(name => File.Exists(Path.Combine(directory, name)));
            return Task.CompletedTask;
        }, null, CancellationToken.None);
        Assert.True(validated);
        Assert.Equal("source:G_LLand.s9", await File.ReadAllTextAsync(Path.Combine(package.Directory, "G_LLand.s9")));
        var loaded = await store.LoadActiveAsync(verifyHashes: true, CancellationToken.None);
        var current = Assert.IsType<MobileAtlasPackage>(loaded);
        Assert.Equal(package.Generation, current.Generation);
        Assert.Equal(MobileAtlasFiles.RequiredNames.Length, current.Files.Count);
    }

    [Fact]
    public async Task FailedReplacementPreservesThePreviousGenerationAndActiveManifest()
    {
        using var workspace = new TemporaryDirectory();
        string source = workspace.WriteRequiredFiles("source", name => $"old:{name}");
        string content = Path.Combine(workspace.Path, "private", "mobile-atlas");
        var store = new MobileAtlasPackageStore(content);
        var first = await store.ImportAsync([source], (_, _) => Task.CompletedTask, null, CancellationToken.None);
        string manifestBefore = await File.ReadAllTextAsync(Path.Combine(content, "active.json"));

        string replacement = workspace.WriteRequiredFiles("replacement", name => $"new:{name}");
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync([replacement],
            (_, _) => Task.FromException(new InvalidDataException("invalid")), null, CancellationToken.None));
        Assert.Equal(manifestBefore, await File.ReadAllTextAsync(Path.Combine(content, "active.json")));
        var loaded = await store.LoadActiveAsync(verifyHashes: true, CancellationToken.None);
        var current = Assert.IsType<MobileAtlasPackage>(loaded);
        Assert.Equal(first.Generation, current.Generation);
        Assert.Equal("old:G_LLand.s9", await File.ReadAllTextAsync(current.PathFor("G_LLand.s9")));
        Assert.Empty(Directory.EnumerateDirectories(content, ".staging-*"));
    }

    [Fact]
    public async Task MissingFilesAndCancelledCopiesLeaveNoPublishedGeneration()
    {
        using var workspace = new TemporaryDirectory();
        string partial = Path.Combine(workspace.Path, "partial"); Directory.CreateDirectory(partial);
        await File.WriteAllTextAsync(Path.Combine(partial, "M_MsgPK.s9"), "message");
        string content = Path.Combine(workspace.Path, "private", "mobile-atlas");
        var store = new MobileAtlasPackageStore(content);
        var missing = await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync([partial],
            (_, _) => Task.CompletedTask, null, CancellationToken.None));
        Assert.Contains("D_Sce001.S9", missing.Message);
        Assert.False(File.Exists(Path.Combine(content, "active.json")));

        string source = workspace.WriteRequiredFiles("cancel", name => name);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ImportAsync([source],
            (_, _) => Task.CompletedTask, null, cancellation.Token));
        Assert.False(File.Exists(Path.Combine(content, "active.json")));
        Assert.Empty(Directory.EnumerateDirectories(content, ".staging-*"));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "san9-mobile-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public string WriteRequiredFiles(string directory, Func<string, string> text)
        {
            string path = System.IO.Path.Combine(Path, directory); Directory.CreateDirectory(path);
            foreach (string name in MobileAtlasFiles.RequiredNames) File.WriteAllText(System.IO.Path.Combine(path, name), text(name));
            return path;
        }

        public string WriteRequiredZip(string file, Func<string, string> text)
        {
            string archive = System.IO.Path.Combine(Path, file);
            using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
            foreach (string name in MobileAtlasFiles.RequiredNames)
            {
                using var writer = new StreamWriter(zip.CreateEntry("bundle/" + name).Open());
                writer.Write(text(name));
            }
            using (var unrelated = new StreamWriter(zip.CreateEntry("bundle/readme.txt").Open())) unrelated.Write("ignored");
            return archive;
        }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}
