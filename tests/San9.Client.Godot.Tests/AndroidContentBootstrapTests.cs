using System.IO.Compression;

namespace San9.Client.Godot.Tests;

public sealed class AndroidContentBootstrapTests
{
    [Fact]
    public void PublishesCompletePackageWhilePreservingAtlasData()
    {
        using var workspace = new TemporaryDirectory();
        string contentRoot = Path.Combine(workspace.Path, "content");
        string atlas = Path.Combine(contentRoot, "mobile-atlas");
        Directory.CreateDirectory(atlas);
        File.WriteAllText(Path.Combine(atlas, "active.json"), "atlas");
        string archive = workspace.WriteZip("content.zip", [
            ("shared/definitions.json", "definitions"),
            ("scenarios/0/content.json", "scenario"),
            ("catalog.json", "catalog"),
        ]);

        AndroidContentBootstrap.ExtractAndPublish(archive, contentRoot, CancellationToken.None);

        Assert.Equal("catalog", File.ReadAllText(Path.Combine(contentRoot, "catalog.json")));
        Assert.Equal("definitions", File.ReadAllText(Path.Combine(contentRoot, "shared", "definitions.json")));
        Assert.Equal("scenario", File.ReadAllText(Path.Combine(contentRoot, "scenarios", "0", "content.json")));
        Assert.Equal("atlas", File.ReadAllText(Path.Combine(atlas, "active.json")));
        Assert.False(AndroidContentBootstrap.NeedsInstall(contentRoot));
        Assert.True(File.Exists(Path.Combine(contentRoot, ".android-content-ready")));
        Assert.Empty(Directory.EnumerateDirectories(workspace.Path, ".content-staging-*"));
    }

    [Fact]
    public void RejectsTraversalEntryWithoutPublishing()
    {
        using var workspace = new TemporaryDirectory();
        string contentRoot = Path.Combine(workspace.Path, "content");
        string archive = workspace.WriteZip("content.zip", [
            ("../escaped.txt", "escape"),
            ("catalog.json", "catalog"),
        ]);

        Assert.Throws<InvalidDataException>(() =>
            AndroidContentBootstrap.ExtractAndPublish(archive, contentRoot, CancellationToken.None));

        Assert.False(File.Exists(Path.Combine(workspace.Path, "escaped.txt")));
        Assert.False(File.Exists(Path.Combine(contentRoot, "catalog.json")));
        Assert.Empty(Directory.EnumerateDirectories(workspace.Path, ".content-staging-*"));
    }

    [Fact]
    public void ReplacesExistingContentWhilePreservingAtlasData()
    {
        using var workspace = new TemporaryDirectory();
        string contentRoot = Path.Combine(workspace.Path, "content");
        string shared = Path.Combine(contentRoot, "shared");
        string atlas = Path.Combine(contentRoot, "mobile-atlas");
        Directory.CreateDirectory(shared);
        Directory.CreateDirectory(atlas);
        File.WriteAllText(Path.Combine(shared, "existing.json"), "existing");
        File.WriteAllText(Path.Combine(contentRoot, "catalog.json"), "old-catalog");
        File.WriteAllText(Path.Combine(atlas, "active.json"), "atlas");
        Assert.True(AndroidContentBootstrap.NeedsInstall(contentRoot));
        string archive = workspace.WriteZip("content.zip", [
            ("shared/new.json", "new"),
            ("catalog.json", "catalog"),
        ]);

        AndroidContentBootstrap.ExtractAndPublish(archive, contentRoot, CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(shared, "existing.json")));
        Assert.Equal("new", File.ReadAllText(Path.Combine(shared, "new.json")));
        Assert.Equal("catalog", File.ReadAllText(Path.Combine(contentRoot, "catalog.json")));
        Assert.Equal("atlas", File.ReadAllText(Path.Combine(atlas, "active.json")));
        Assert.False(AndroidContentBootstrap.NeedsInstall(contentRoot));
        Assert.Empty(Directory.EnumerateDirectories(workspace.Path, ".content-staging-*"));
        Assert.Empty(Directory.EnumerateDirectories(workspace.Path, ".content-backup-*"));
    }
    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "san9-android-content-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public string WriteZip(string name, (string Name, string Text)[] entries)
        {
            string archive = System.IO.Path.Combine(Path, name);
            using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
            foreach (var item in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(item.Name).Open());
                writer.Write(item.Text);
            }
            return archive;
        }

        public void Dispose()
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
    }
}