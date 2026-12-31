namespace San9.Client.Godot;

/// <summary>The self-contained source subset used by the Android offline atlas.</summary>
public static class MobileAtlasFiles
{
    public static readonly string[] ScenarioNames = Enumerable.Range(1, 20)
        .Select(number => $"D_Sce{number:D3}.S9").ToArray();

    public static readonly string[] TerrainNames =
        ["G_LLand.s9", "P_Land_S.s9", "P_Land_N.s9", "P_Land_A.s9", "P_Land_W.s9"];

    public static readonly string[] RequiredNames = ["M_MsgPK.s9", .. ScenarioNames, .. TerrainNames];

    public static string? Canonical(string path)
    {
        string name = Path.GetFileName(path);
        return RequiredNames.FirstOrDefault(expected =>
            string.Equals(expected, name, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record MobileAtlasManifestFile(string Name, long Bytes, string Sha256);

public sealed record MobileAtlasManifest(int SchemaVersion, string Generation, DateTimeOffset ImportedAtUtc,
    MobileAtlasManifestFile[] Files);

/// <summary>The active generation and its private, canonical source files.</summary>
public sealed record MobileAtlasPackage(string Directory, string Generation, IReadOnlyDictionary<string, string> Files)
{
    public string PathFor(string canonicalName) => Files[canonicalName];
}
