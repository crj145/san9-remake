using System.Text;

namespace San9.Importer.San9PkTc101.Tests;

public sealed class ScenarioMapTests
{
    [Fact]
    public void ReadsLogicalMapFromScenarioBytesAlone()
    {
        var map = MapImporter.ReadScenarioMap(CreateScenario(false));
        Assert.Equal("san9pk-scenario-only", map.Definition.SourceBuild);
        Assert.Equal(40_000, map.Definition.Cells.Length);
        Assert.Equal(17, map.Definition.BuildingTypes.Length);
        Assert.Equal(50, map.Buildings.Length);
        Assert.Equal(49, map.Buildings[^1].X);
        Assert.Equal(49, map.Definition.Cells[49].RegionId);
    }

    [Fact]
    public void RejectsCityOnTheWrongRegionEvenWithoutAnExecutable()
    {
        Assert.Throws<InvalidDataException>(() => MapImporter.ReadScenarioMap(CreateScenario(true)));
    }

    [Fact]
    public void ResolvesFlatAndSlopingTerrainWithNoImageOrExecutableInput()
    {
        var definition = MapImporter.ReadScenarioMap(CreateScenario(false)).Definition;
        var flat = MapImporter.ResolveTerrain(definition);
        Assert.Equal(40_000, flat.Length);
        Assert.Equal(new TerrainTileBinding(325, 8, 0), flat[0]);
        definition.Cells[1] = definition.Cells[1] with { Elevation = 1 };
        var slope = MapImporter.ResolveTerrain(definition);
        // The higher cell on the right changes both right-hand corners.
        Assert.Equal(new TerrainTileBinding(328, 8, 10), slope[0]);
        Assert.Equal(new TerrainTileBinding(352, 8, 0), slope[1]);
    }

    [Theory]
    [InlineData(17, 0, 0)]
    [InlineData(0, 8, 0)]
    [InlineData(0, 0, 6)]
    public void RejectsUnsupportedTerrainInputs(int terrain, int height, int variant)
    {
        var definition = MapImporter.ReadScenarioMap(CreateScenario(false)).Definition;
        definition.Cells[0] = definition.Cells[0] with
        {
            Terrain = terrain, Elevation = height, TextureVariant = variant
        };
        Assert.Throws<InvalidDataException>(() => MapImporter.ResolveTerrain(definition));
    }

    [Fact]
    public void RosterSeparatesVisitorsFromServingOfficersAndResolvesParentCorps()
    {
        var roster = ScenarioRoster.ReadRecords(CreateRosterScenario(false), id => id.ToString());
        Assert.Equal(700, roster.Officers.Length);
        Assert.Equal(50, roster.Sites.Length);
        Assert.Equal(1, Assert.Single(roster.Forces).Id);
        Assert.Equal(1, roster.Sites[0].Owner);
        Assert.Equal(1, roster.Officers[0].Owner);
        Assert.Null(roster.Officers[1].Owner);
        Assert.Equal(0, roster.Officers[1].Location);
    }

    [Fact]
    public void RosterRejectsCyclicCorpsOwnership()
    {
        var source = CreateRosterScenario(true);
        Assert.Throws<InvalidDataException>(() => ScenarioRoster.ReadRecords(source, _ => "test"));
    }

    [Theory]
    [InlineData("關羽", "关羽")]
    [InlineData("关羽", "关羽")]
    public void RosterSearchAliasAcceptsSimplifiedAndTraditionalNames(string source, string expected)
    {
        Assert.Equal(expected, ScenarioRoster.SimplifiedSearchText(source));
    }

    private static ScenarioSource CreateRosterScenario(bool cycle)
    {
        using var stream = new MemoryStream(CreateScenario(false));
        var layout = San9ScenarioArchive.ReadKnownLayout(stream);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        long force = layout.GetRequiredSection("forc").DataOffset;
        stream.Position = force + 14;
        writer.Write((ushort)1);
        stream.Position = force + San9ScenarioForceArchive.RecordSize + 14;
        writer.Write((ushort)(cycle ? 0 : 1));
        long people = layout.GetRequiredSection("prsn").DataOffset;
        for (int id = 1; id < San9ScenarioPersonArchive.RecordCount; id++)
        {
            stream.Position = people + id * San9ScenarioPersonArchive.RecordSize + 28;
            writer.Write((ushort)(id < 700 ? 5 : 8));
        }
        return new(stream.ToArray());
    }

    private static byte[] CreateScenario(bool mismatchedRegion)
    {
        using var stream = ScenarioArchiveFixture.Create();
        var layout = San9ScenarioArchive.ReadKnownLayout(stream);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        long Offset(string section) => layout.GetRequiredSection(section).DataOffset;
        stream.Position = Offset("head");
        writer.Write(San9ScenarioArchive.ExpectedFormatVersion);
        stream.Position = Offset("head") + 28;
        writer.Write((ushort)200);
        writer.Write((ushort)200);
        for (ushort id = 0; id < San9ScenarioCityArchive.RecordCount; id++)
        {
            stream.Position = Offset("city") + id * San9ScenarioCityArchive.RecordSize + 44;
            writer.Write(id);
            stream.Position = Offset("squa") + id * San9ScenarioSquareArchive.RecordSize + 4;
            writer.Write(mismatchedRegion && id == 1 ? (ushort)0 : id);
        }
        for (int i = 0; i < San9ScenarioZoneArchive.RecordCount; i++)
        {
            long start = Offset("bldg") + i * San9ScenarioZoneArchive.RecordSize;
            stream.Position = start + 6;
            writer.Write(ushort.MaxValue);
            stream.Position = start + 18;
            writer.Write(ushort.MaxValue);
            writer.Write(ushort.MaxValue);
        }
        return stream.ToArray();
    }
}
