namespace San9.Client.Godot;

public readonly record struct Rgb(byte R, byte G, byte B);

public sealed record MobileAtlasSite(int Id, string Name, string SearchText, int X, int Y, int? Type,
    int? Owner, uint Soldiers, ushort? Durability, ushort? MaximumDurability, uint? Population,
    ushort? PublicOrder);

public sealed record MobileAtlasOfficer(int Id, string Name, string SearchText, int Status, int? Location,
    int? Owner, int Leadership, int War, int Intelligence, int Politics);

public sealed record MobileAtlasForce(int Id, int LeaderId, string LeaderName, uint Money, uint Food, ushort Trust);

public sealed record MobileAtlasScenario(int Number, int Year, int Month, int Day, MobileAtlasSite[] Sites,
    MobileAtlasOfficer[] Officers, MobileAtlasForce[] Forces);

/// <summary>Logical map geometry and the source image/palette selected for every cell.</summary>
public sealed record MobileAtlasMapData(int Width, int Height, float[] CornerY, float[] Shade,
    int[] ImageIndex, int[] PaletteIndex);

/// <summary>Decoded indexed terrain data kept only long enough to build the requested season raster.</summary>
public sealed record MobileAtlasTerrainData(byte[][] LandPixels, int[] LandWidths, int[] LandHeights,
    byte[][][] Palettes);

public sealed record MobileAtlasInstallation(MobileAtlasScenario[] Scenarios, MobileAtlasMapData Map,
    MobileAtlasTerrainData Terrain);

public sealed record MobileAtlasImportSummary(int Scenarios, int Cells, int Sites, int Officers, int Forces,
    int TerrainImages);
