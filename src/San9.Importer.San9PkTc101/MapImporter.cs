using San9.Content.Maps;
using San9.Content.Packages;
using San9.Importer.San9PkTc101.Scenarios;

namespace San9.Importer.San9PkTc101;

/// <summary>One row-major cell's zero-based land image and seasonal palette indices.</summary>
public readonly record struct TerrainTileBinding(int ImageIndex, int PaletteIndex, int ElevationMask);

public static class MapImporter
{
    /// <summary>Read logical cells and building placements without claiming an executable or texture match.</summary>
    public static MapInstance ReadScenarioMap(byte[] scenarioBytes)
    {
        ArgumentNullException.ThrowIfNull(scenarioBytes);
        return Build(new ScenarioSource(scenarioBytes), "san9pk-scenario-only");
    }

    /// <summary>Resolve logical terrain only, without loading the executable or any image archives.</summary>
    public static TerrainTileBinding[] ResolveTerrain(MapDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var squares = MapLayoutCompiler.Squares(definition);
        var styles = MapResourceCompiler.TerrainStyles().ToDictionary(style => style.Id);
        var result = new TerrainTileBinding[squares.Length];
        for (int i = 0; i < squares.Length; i++)
        {
            var cell = squares[i];
            if (!styles.TryGetValue(cell.Terrain, out var style) ||
                (uint)cell.TextureVariant >= (uint)style.VariantCount)
                throw new InvalidDataException($"Unknown terrain or variant at cell {i}.");
            if ((uint)cell.Elevation >= (uint)style.Levels.Length ||
                style.Levels[cell.Elevation].Elevation != cell.Elevation)
                throw new InvalidDataException($"Unknown terrain elevation at cell {i}.");

            var level = style.Levels[cell.Elevation];
            int resource = level.Resources[cell.ElevationMask * style.VariantCount + cell.TextureVariant];
            int palette = TerrainResourceBindings.Palette(resource)
                ?? throw new InvalidDataException($"No palette for terrain at cell {i}.");
            result[i] = new(resource - 10006, palette, cell.ElevationMask);
        }
        return result;
    }

    internal static MapInstance Build(ScenarioSource scenario) => Build(scenario, San9PkTc101Detector.SourceBuildId);

    private static MapInstance Build(ScenarioSource scenario, string sourceBuild)
    {
        var header = scenario.Read(San9ScenarioArchive.ReadHeader);
        if (header.MapWidth != 200 || header.MapHeight != 200)
            throw new InvalidDataException("Unsupported TC101 map dimensions.");
        var squares = scenario.Read(San9ScenarioSquareArchive.ReadKnownRecords);
        var cities = scenario.Read(San9ScenarioCityArchive.ReadKnownRecords);
        var zones = scenario.Read(San9ScenarioZoneArchive.ReadKnownRecords);
        var types = scenario.Read(San9ScenarioFixedBuildingArchive.ReadKnownRecords);
        San9ScenarioSquareArchive.ValidateKnownTopology(squares, cities, zones);
        var cells = squares.Select(Cell).ToArray();
        List<MapBuildingPlacement> buildings = [];
        foreach (var (city, index) in cities.Select((c, i) => (c, i)))
            if (city.Durability != ushort.MaxValue && city.MaxDurability != ushort.MaxValue)
                buildings.Add(new(index, city.X, city.Y, 0));
        foreach (var zone in zones)
            if (zone.FixedBuildingId is int type && zone.Durability != ushort.MaxValue)
                buildings.Add(new(50 + zone.Id, zone.X, zone.Y, type));
        var definition = new MapDefinition(MapDefinition.CurrentSchemaVersion, sourceBuild,
            header.MapWidth, header.MapHeight, cells, types.Select(t => new MapBuildingType(t.Id, t.MaxDurability)).ToArray())
        { BlockingDefaults = new([1, 9, 12], [12], 2) };
        definition.Validate();
        return new(definition, buildings.OrderBy(b => b.X + b.Y).ThenBy(b => b.X).ToArray());
    }

    public static MapCellDefinition Cell(San9ScenarioSquareRecord square) =>
        new(square.TerrainCode, square.OffsetCode, square.OpaqueField0B, square.RegionCode)
        {
            HideRegionName = square.IsExcludedFromRegionSquareCount,
            BridgeOrientation = square.TerrainCode == 11 && square.HasSquareFlagBit(9) ? square.OpaqueField0C : null,
            MovementBlocked = square.IsPathBlocked,
            InfluenceBlocked = square.PathBlockingBits == 0x01fe,
            Construction = (square.IsFacilityTemplateSquare ? ConstructionSurface.General : 0) |
                (square.AllowsFacilityShape3By1 ? ConstructionSurface.Horizontal : 0) |
                (square.AllowsFacilityShape1By3 ? ConstructionSurface.Vertical : 0)
        };
}
