using San9.Content.Maps;
using San9.Content.Packages;

namespace San9.Client.Godot;

#if SAN9_EXPORT_IMPORTER
using San9.Importer.San9PkTc101;
using San9.Importer.San9PkTc101.Images;

/// <summary>Export-only adapter that turns the selected TC101 source subset into read-only presentation data.</summary>
internal static class MobileAtlasSourceService
{
    public static bool Available => true;

    public static string SearchText(string text) => ScenarioRoster.SimplifiedSearchText(text.Trim());

    public static Task<MobileAtlasImportSummary> ValidateAsync(string directory, CancellationToken token) =>
        Task.Run(() => Read(directory, token).Summary, token);

    public static Task<MobileAtlasInstallation> LoadAsync(MobileAtlasPackage package, CancellationToken token) =>
        Task.Run(() => Read(package.Directory, token).Installation, token);

    private static (MobileAtlasInstallation Installation, MobileAtlasImportSummary Summary) Read(string directory,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] message = File.ReadAllBytes(Path.Combine(directory, "M_MsgPK.s9"));
        var scenarios = new List<(MobileAtlasScenario Scenario, int Sites, int Officers, int Forces)>();
        MapInstance? firstMap = null;
        TerrainTileBinding[]? firstBindings = null;
        foreach (string name in MobileAtlasFiles.ScenarioNames)
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = File.ReadAllBytes(Path.Combine(directory, name));
            var map = MapImporter.ReadScenarioMap(bytes);
            if (firstMap is null)
            {
                firstMap = map;
                firstBindings = MapImporter.ResolveTerrain(map.Definition);
            }
            else
            {
                if (map.Definition.Width != firstMap.Definition.Width || map.Definition.Height != firstMap.Definition.Height ||
                    !map.Definition.Cells.SequenceEqual(firstMap.Definition.Cells))
                    throw new InvalidDataException("各剧本地图层不一致，无法共用一份离线图鉴底图。");
                _ = MapImporter.ResolveTerrain(map.Definition);
            }
            int number = int.Parse(name.AsSpan(5, 3), System.Globalization.CultureInfo.InvariantCulture);
            var roster = ScenarioRoster.Read(bytes, message);
            var sites = roster.Sites.Select(site => new MobileAtlasSite(site.Id, site.Name,
                ScenarioRoster.SimplifiedSearchText(site.Name), site.X, site.Y, site.Type, site.Owner,
                site.Soldiers, site.Durability, site.MaxDurability, site.Population, site.PublicOrder)).ToArray();
            var officers = roster.Officers.Select(officer => new MobileAtlasOfficer(officer.Id, officer.Name,
                ScenarioRoster.SimplifiedSearchText(officer.Name), (int)officer.Status, officer.Location,
                officer.Owner, officer.Abilities.Leadership, officer.Abilities.War, officer.Abilities.Intelligence,
                officer.Abilities.Politics)).ToArray();
            var forces = roster.Forces.Select(force => new MobileAtlasForce(force.Id, force.Leader,
                officers[force.Leader].Name, force.Money, force.Food, force.Trust)).ToArray();
            scenarios.Add((new(number, roster.Date.Year, roster.Date.Month, roster.Date.Day, sites, officers, forces),
                sites.Length, officers.Length, forces.Length));
        }
        token.ThrowIfCancellationRequested();
        if (firstMap is null || firstBindings is null) throw new InvalidDataException("没有可用的剧本地图。");
        var terrain = ReadTerrain(directory, firstBindings, token);
        var mapData = Geometry(firstMap.Definition, firstBindings);
        var installation = new MobileAtlasInstallation(scenarios.Select(item => item.Scenario).ToArray(), mapData,
            terrain);
        var summary = new MobileAtlasImportSummary(scenarios.Count, firstMap.Definition.Cells.Length,
            scenarios.Sum(item => item.Sites), scenarios.Sum(item => item.Officers), scenarios.Sum(item => item.Forces),
            terrain.LandPixels.Length);
        return (installation, summary);
    }

    private static MobileAtlasTerrainData ReadTerrain(string directory, TerrainTileBinding[] bindings,
        CancellationToken token)
    {
        var land = IndexedImageArchive.ReadImages(File.ReadAllBytes(Path.Combine(directory, "G_LLand.s9")), 771);
        if (land.Length != 771 || bindings.Any(binding => (uint)binding.ImageIndex >= (uint)land.Length))
            throw new InvalidDataException("地形纹理数量与地图绑定不一致。");
        string[] suffixes = ["S", "N", "A", "W"];
        var palettes = new byte[4][][];
        for (int season = 0; season < suffixes.Length; season++)
        {
            token.ThrowIfCancellationRequested();
            palettes[season] = IndexedImageArchive.ReadPalettes(
                File.ReadAllBytes(Path.Combine(directory, $"P_Land_{suffixes[season]}.s9")), 13);
            if (bindings.Any(binding => (uint)binding.PaletteIndex >= (uint)palettes[season].Length))
                throw new InvalidDataException("地形色表索引超出已确认范围。");
        }
        return new(land.Select(image => image.Pixels).ToArray(), land.Select(image => image.Width).ToArray(),
            land.Select(image => image.Height).ToArray(), palettes);
    }

    private static MobileAtlasMapData Geometry(MapDefinition map, TerrainTileBinding[] bindings)
    {
        int width = map.Width, height = map.Height;
        float[] corners = new float[(width + 1) * (height + 1)];
        float HeightAt(int x, int y) => map.Cells[Math.Clamp(y, 0, height - 1) * width +
            Math.Clamp(x, 0, width - 1)].Elevation;
        for (int y = 0; y <= height; y++)
            for (int x = 0; x <= width; x++)
            {
                float average = (HeightAt(x - 1, y) + HeightAt(x, y) + HeightAt(x, y - 1) +
                    HeightAt(x - 1, y - 1)) / 4;
                corners[y * (width + 1) + x] = (x + y - height) * 16 - 10 * (average - 1);
            }
        float[] shade = new float[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                shade[y * width + x] = Math.Clamp(1 + .082f * (HeightAt(x + 1, y) - HeightAt(x - 1, y)) +
                    .128f * (HeightAt(x, y + 1) - HeightAt(x, y - 1)), .58f, 1.4f);
        return new(width, height, corners, shade, bindings.Select(binding => binding.ImageIndex).ToArray(),
            bindings.Select(binding => binding.PaletteIndex).ToArray());
    }
}
#else
internal static class MobileAtlasSourceService
{
    public static bool Available => false;

    public static string SearchText(string text) => text.Trim();

    public static Task<MobileAtlasImportSummary> ValidateAsync(string directory, CancellationToken token) =>
        Task.FromException<MobileAtlasImportSummary>(Unavailable());

    public static Task<MobileAtlasInstallation> LoadAsync(MobileAtlasPackage package, CancellationToken token) =>
        Task.FromException<MobileAtlasInstallation>(Unavailable());

    private static InvalidOperationException Unavailable() =>
        new("开发构建不包含移动图鉴解析器，请使用 ExportRelease 配置。");
}
#endif
