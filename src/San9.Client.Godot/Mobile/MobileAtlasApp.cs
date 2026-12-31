using System.Collections.Concurrent;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace San9.Client.Godot;

/// <summary>Private, offline source atlas for Android; it never loads converted game packages or network data.</summary>
public partial class MobileAtlasApp : Control
{
    private const string OpenccDictionaryResource = "San9.Client.Godot.Opencc.dictionary_maxlength.zstd";
    private static readonly string[] StatusNames =
        ["君主", "都督", "军师", "在任", "俘虏", "在野", "未发现", "未登场", "已故", "特殊"];
    private static readonly string[] Seasons = ["春", "夏", "秋", "冬"];
    private readonly ConcurrentQueue<string> _messages = new();
    private readonly CancellationTokenSource _lifetime = new();
    private MobileAtlasPackageStore _store = null!;
    private MobileAtlasPackage? _package;
    private MobileAtlasInstallation? _installation;
    private MobileAtlasScenario? _scenario;
    private CancellationTokenSource? _importCancellation, _renderCancellation;
    private MobileAtlasMapView? _map;
    private ImageTexture? _mapTexture;
    private OptionButton? _scenarioPicker, _seasonPicker;
    private LineEdit? _search;
    private ItemList? _list;
    private Label? _details;
    private Label? _statusLabel;
    private Button? _cancelImport;
    private Button[] _tabs = [];
    private int _tab, _scenarioIndex, _season, _renderVersion;
    private bool _importBusy;
    private MobileAtlasSite[] _visibleSites = [];
    private MobileAtlasOfficer[] _visibleOfficers = [];
    private MobileAtlasForce[] _visibleForces = [];

    public string ContentRoot { get; init; } = "";

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = ContentEditorStyle.Create(GetThemeFont("font"));
        _store = new(Path.Combine(ContentRoot, "mobile-atlas"));
        if (MobileAtlasSourceService.Available) PrepareOpenccDictionary();
        _ = LoadActiveAsync();
    }

    public override void _Process(double delta)
    {
        while (_messages.TryDequeue(out string? message))
            if (_statusLabel is not null) _statusLabel.Text = message;
    }

    public override void _ExitTree()
    {
        _lifetime.Cancel();
        _importCancellation?.Cancel();
        _renderCancellation?.Cancel();
        _mapTexture?.Dispose();
        _lifetime.Dispose();
        _importCancellation?.Dispose();
        _renderCancellation?.Dispose();
    }

    private void PrepareOpenccDictionary()
    {
        const string relativePath = "dicts/dictionary_maxlength.zstd";
        string baseDirectory = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(baseDirectory, relativePath))) return;
        string root = string.IsNullOrEmpty(baseDirectory)
            ? Path.Combine(_store.ContentRoot, "runtime")
            : baseDirectory;
        string destination = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using Stream input = typeof(MobileAtlasApp).Assembly.GetManifestResourceStream(OpenccDictionaryResource)
            ?? throw new InvalidDataException("客户端缺少 OpenCC 压缩词典。");
        using var output = new FileStream(destination, FileMode.Create, System.IO.FileAccess.Write,
            FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
        input.CopyTo(output);
        output.Flush();
        if (string.IsNullOrEmpty(baseDirectory)) Directory.SetCurrentDirectory(root);
    }

    private async Task LoadActiveAsync()
    {
        if (!MobileAtlasSourceService.Available)
        {
            BuildImport("移动图鉴解析器不可用", "当前为开发构建；Android 发布包使用 ExportRelease 配置提供解析器。", false);
            return;
        }
        BuildImport("正在读取已导入的数据…", "所有内容都保存在应用私有目录。", true);
        try
        {
            GD.Print("MOBILE_ATLAS_LOAD_BEGIN");
            _package = await _store.LoadActiveAsync(verifyHashes: true, _lifetime.Token);
            GD.Print($"MOBILE_ATLAS_PACKAGE generation={_package?.Generation ?? "missing"}");
            if (_package is null)
            {
                BuildImport("首次使用，请导入自有的 S9 数据", "选择原版目录中的 26 个文件，或在电脑上打包为 ZIP 后只选一个文件。", false);
                return;
            }
            await LoadPackageAsync(_package, _lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            GD.PushError($"移动图鉴读取失败：{error}");
            BuildImport("已保存的数据无法读取", error.Message + "\n请重新导入完整数据；新导入成功前不会覆盖当前发布版本。", false);
        }
    }

    private async Task LoadPackageAsync(MobileAtlasPackage package, CancellationToken token)
    {
        _messages.Enqueue("正在解析 20 个剧本、名册与四季地形…");
        GD.Print("MOBILE_ATLAS_SOURCE_BEGIN");
        var installation = await MobileAtlasSourceService.LoadAsync(package, token);
        GD.Print("MOBILE_ATLAS_SOURCE_END");
        token.ThrowIfCancellationRequested();
        _messages.Enqueue("正在生成离线地形底图…");
        GD.Print("MOBILE_ATLAS_RASTER_BEGIN");
        var raster = await Task.Run(() => MobileAtlasMapRaster.Render(installation, _season, token), token);
        GD.Print("MOBILE_ATLAS_RASTER_END");
        token.ThrowIfCancellationRequested();
        var texture = CreateTexture(raster);
        _installation = installation;
        _scenarioIndex = 0;
        _scenario = installation.Scenarios[0];
        _mapTexture?.Dispose();
        _mapTexture = texture;
        BuildViewer(raster.WorldBounds);
        GD.Print($"MOBILE_ATLAS_READY scenarios={installation.Scenarios.Length} cells={installation.Map.ImageIndex.Length}");
    }

    private void BuildImport(string heading, string detail, bool busy)
    {
        Clear();
        AddChild(Background());
        var margin = FullMargin(new(28, 20, 28, 20)); AddChild(margin);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        margin.AddChild(scroll);
        var center = new CenterContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(center);
        var card = new PanelContainer { CustomMinimumSize = new Vector2(Math.Clamp(Size.X - 80, 420f, 860f), 0) };
        card.AddThemeStyleboxOverride("panel", ContentEditorStyle.Surface("1b222c", "394758", 12));
        center.AddChild(card);
        var body = Column(card, 14);
        Title(body, heading, 28);
        Label label = Wrapped(body, detail, 17, ContentEditorStyle.Muted);
        label.Name = "ImportDetails";
        _ = Wrapped(body,
            "所需文件：M_MsgPK.s9、D_Sce001.S9 至 D_Sce020.S9、G_LLand.s9、P_Land_S/A/N/W.s9。\n" +
            "导入时先写入暂存目录，完整解析校验通过后才替换当前版本。取消或失败会保留上一份可用数据。", 15);
        if (busy)
        {
            var row = Row(body);
            var cancel = Button(row, "取消", () => _importCancellation?.Cancel());
            cancel.Name = "CancelImport";
            _cancelImport = cancel;
            _statusLabel = Wrapped(body, heading, 15, ContentEditorStyle.Accent);
            _statusLabel.Name = "ImportStatus";
            return;
        }
        bool available = MobileAtlasSourceService.Available;
        var actions = Row(body);
        Button files = Button(actions, "选择 S9 文件", () => PickDialog(zip: false), available);
        files.Name = "PickSourceFiles";
        Button zip = Button(actions, "选择 ZIP 数据包", () => PickDialog(zip: true), available);
        zip.Name = "PickSourceZip";
        if (_package is not null)
        {
            _ = Button(actions, "重新读取已导入数据", async () =>
            {
                if (_package is { } package)
                {
                    try { await LoadPackageAsync(package, _lifetime.Token); }
                    catch (Exception error) { BuildImport("读取失败", error.Message, false); }
                }
            }, available);
        }
        _statusLabel = Wrapped(body, "选择数据后开始导入。", 15, ContentEditorStyle.Accent);
        _statusLabel.Name = "ImportStatus";
    }

    private void BuildViewer(WorldRectangle bounds)
    {
        Clear();
        var scenario = _scenario;
        var installation = _installation;
        var mapTexture = _mapTexture;
        if (scenario is null || installation is null || mapTexture is null) return;
        AddChild(Background());
        var margin = FullMargin(new(16, 12, 16, 14)); AddChild(margin);
        var root = new VBoxContainer(); root.AddThemeConstantOverride("separation", 10); margin.AddChild(root);
        var header = Row(root);
        Title(header, "三国志9 威力加强版 · 离线图鉴", 24);
        _statusLabel = Wrapped(header, $"{scenario.Year} 年 {scenario.Month} 月 · {scenario.Forces.Length} 势力", 15,
            ContentEditorStyle.Muted);
        _statusLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scenarioPicker = new OptionButton { CustomMinimumSize = new Vector2(150, 40) };
        for (int i = 0; i < installation.Scenarios.Length; i++) _scenarioPicker.AddItem($"剧本 {i + 1:D3}", i);
        _scenarioPicker.Select(_scenarioIndex);
        _scenarioPicker.ItemSelected += index => SwitchScenario((int)index);
        header.AddChild(_scenarioPicker);
        _seasonPicker = new OptionButton { CustomMinimumSize = new Vector2(96, 40) };
        foreach (string season in Seasons) _seasonPicker.AddItem(season);
        _seasonPicker.Select(_season);
        _seasonPicker.ItemSelected += index => _ = ChangeSeasonAsync((int)index);
        header.AddChild(_seasonPicker);
        Button reimport = Button(header, "重新导入", () => PickDialog(zip: false));
        reimport.Name = "ReimportSources";
        _cancelImport = Button(header, "取消导入", () => _importCancellation?.Cancel());
        _cancelImport.Visible = _importCancellation is not null;
        _cancelImport.Name = "CancelReimport";

        var main = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        main.AddThemeConstantOverride("separation", 12);
        root.AddChild(main);
        var sidebar = new PanelContainer { CustomMinimumSize = new Vector2(390, 0) };
        sidebar.AddThemeStyleboxOverride("panel", ContentEditorStyle.Surface("1b222c", "394758", 10));
        main.AddChild(sidebar);
        var side = Column(sidebar, 9);
        var tabs = Row(side);
        string[] names = ["据点", "武将", "势力"];
        _tabs = names.Select((name, index) =>
        {
            var tab = Button(tabs, name, () => { _tab = index; RefreshList(); });
            tab.ToggleMode = true;
            tab.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            return tab;
        }).ToArray();
        _search = new LineEdit
        {
            PlaceholderText = "搜索名称，支持简体和繁体",
            ClearButtonEnabled = true,
            CustomMinimumSize = new Vector2(0, 42),
        };
        _search.TextChanged += _ => RefreshList();
        side.AddChild(_search);
        _list = new ItemList
        {
            Name = "AtlasList",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 250),
            AllowReselect = true,
            FixedIconSize = new Vector2I(0, 0),
        };
        _list.AddThemeFontSizeOverride("font_size", 16);
        _list.ItemSelected += index => SelectRow((int)index);
        side.AddChild(_list);
        _details = Wrapped(side, "", 15);
        _details.Name = "AtlasDetails";
        _details.SizeFlagsVertical = SizeFlags.ExpandFill;
        _details.CustomMinimumSize = new Vector2(0, 155);

        _map = new MobileAtlasMapView { Name = "AtlasMap", SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true };
        main.AddChild(_map);
        _map.SiteSelected += ShowSite;
        _map.CellSelected += ShowCell;
        _map.SetContent(installation, scenario, mapTexture, bounds);
        RefreshList();
        ShowScenarioSummary();
    }

    private void SwitchScenario(int index)
    {
        if (_installation is null || (uint)index >= (uint)_installation.Scenarios.Length) return;
        _scenarioIndex = index;
        _scenario = _installation.Scenarios[index];
        _map?.ShowScenario(_scenario);
        RefreshList();
        ShowScenarioSummary();
    }

    private async Task ChangeSeasonAsync(int season)
    {
        var installation = _installation;
        var map = _map;
        if (installation is null || _scenario is null || map is null || season == _season) return;
        _renderCancellation?.Cancel();
        _renderCancellation?.Dispose();
        _renderCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        int version = ++_renderVersion;
        var token = _renderCancellation.Token;
        if (_statusLabel is not null) _statusLabel.Text = $"正在生成{Seasons[season]}季地形…";
        try
        {
            var raster = await Task.Run(() => MobileAtlasMapRaster.Render(installation, season, token), token);
            if (token.IsCancellationRequested || version != _renderVersion) return;
            var texture = CreateTexture(raster);
            _mapTexture = texture;
            _season = season;
            map.ReplaceMap(texture, raster.WorldBounds);
            ShowScenarioSummary();
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (version == _renderVersion && _statusLabel is not null) _statusLabel.Text = "地形生成失败：" + error.Message;
        }
    }

    private void RefreshList()
    {
        if (_list is null || _scenario is null) return;
        string query = SearchText(_search?.Text ?? "");
        _list.Clear();
        for (int i = 0; i < _tabs.Length; i++) _tabs[i].ButtonPressed = i == _tab;
        if (_tab == 0)
        {
            _visibleSites = _scenario.Sites.Where(site => Matches(site.SearchText, query)).ToArray();
            _visibleOfficers = [];
            _visibleForces = [];
            foreach (var site in _visibleSites) _list.AddItem(SiteSummary(site));
        }
        else if (_tab == 1)
        {
            _visibleSites = [];
            _visibleOfficers = _scenario.Officers.Where(officer => Matches(officer.SearchText, query)).ToArray();
            _visibleForces = [];
            foreach (var officer in _visibleOfficers) _list.AddItem(OfficerSummary(officer));
        }
        else
        {
            _visibleSites = [];
            _visibleOfficers = [];
            _visibleForces = _scenario.Forces.Where(force => Matches(SearchText(force.LeaderName), query)).ToArray();
            foreach (var force in _visibleForces) _list.AddItem($"{force.LeaderName} · {force.Trust} 信望");
        }
        if (_details is not null) _details.Text = $"当前列表 {_list.ItemCount} 项。点选条目查看详情并定位。";
    }

    private void SelectRow(int index)
    {
        if (index < 0) return;
        if (_tab == 0 && index < _visibleSites.Length)
        {
            var site = _visibleSites[index];
            _map?.FocusSite(site);
            _map?.GrabFocus();
            ShowSite(site);
        }
        else if (_tab == 1 && index < _visibleOfficers.Length)
        {
            var officer = _visibleOfficers[index];
            ShowOfficer(officer);
            if (officer.Location is int location && _scenario!.Sites.FirstOrDefault(site => site.Id == location) is { } site)
                _map?.FocusSite(site);
        }
        else if (_tab == 2 && index < _visibleForces.Length)
        {
            ShowForce(_visibleForces[index]);
        }
    }

    private void ShowScenarioSummary()
    {
        if (_scenario is null || _details is null || _statusLabel is null) return;
        int serving = _scenario.Officers.Count(officer => officer.Status <= 3);
        _statusLabel.Text = $"{_scenario.Year} 年 {_scenario.Month} 月 · {_scenario.Forces.Length} 势力 · {serving} 人在任";
        _details.Text = $"剧本 {_scenario.Number:D3}\n{_scenario.Sites.Length} 条据点与区域记录\n" +
            $"{_scenario.Officers.Length} 名内置武将\n{_scenario.Forces.Length} 个拥有据点的势力";
    }

    private void ShowSite(MobileAtlasSite site)
    {
        if (_scenario is null || _details is null) return;
        string kind = site.Id < 50 ? "城池" : site.Type is null ? "区域" : site.Type == 1 ? "港口" : site.Type <= 5 ? "关隘" : "据点";
        var text = $"{site.Name}\n{kind} · ({site.X}, {site.Y}) · 势力 {ForceName(site.Owner)}";
        if (site.Type is not null)
        {
            text += $"\n驻军 {site.Soldiers:N0} · 耐久 {site.Durability:N0} / {site.MaximumDurability:N0}";
            if (site.Population is uint population) text += $"\n人口 {population:N0} · 治安原值 {site.PublicOrder:N0}";
            var occupants = _scenario.Officers.Where(officer => officer.Location == site.Id && officer.Status <= 3)
                .Take(10).Select(officer => officer.Name).ToArray();
            text += occupants.Length == 0 ? "\n在任武将：无" : "\n在任武将：" + string.Join("、", occupants);
        }
        _details.Text = text;
    }

    private void ShowOfficer(MobileAtlasOfficer officer)
    {
        if (_scenario is null || _details is null) return;
        string location = officer.Location is int id && _scenario.Sites.FirstOrDefault(site => site.Id == id) is { } site
            ? site.Name : "无驻地";
        _details.Text = $"{officer.Name} · {StatusNames[Math.Clamp(officer.Status, 0, StatusNames.Length - 1)]}\n" +
            $"势力 {ForceName(officer.Owner)} · {location}\n统率 {officer.Leadership}　武力 {officer.War}　" +
            $"智力 {officer.Intelligence}　政治 {officer.Politics}";
    }

    private void ShowForce(MobileAtlasForce force)
    {
        if (_scenario is null || _details is null) return;
        var sites = _scenario.Sites.Where(site => site.Owner == force.Id && site.Type is not null).ToArray();
        _details.Text = $"{force.LeaderName}势力\n城池 {sites.Count(site => site.Id < 50)} · 据点总计 {sites.Length}\n" +
            $"各据点驻军合计 {sites.Sum(site => (long)site.Soldiers):N0}\n资金 {force.Money:N0} · 军粮 {force.Food:N0} · 信望 {force.Trust}";
    }

    private void ShowCell(int cell)
    {
        if (_installation is null || _details is null) return;
        int x = cell % _installation.Map.Width, y = cell / _installation.Map.Width;
        var site = _scenario?.Sites.FirstOrDefault(item => item.X == x && item.Y == y);
        _details.Text = $"地图格 ({x}, {y})\n地形图像 {10006 + _installation.Map.ImageIndex[cell]} · " +
            $"色表 {_installation.Map.PaletteIndex[cell]}\n" + (site is null ? "没有关联据点。" : "关联据点：" + site.Name);
    }

    private string SiteSummary(MobileAtlasSite site)
    {
        string kind = site.Id < 50 ? "城池" : site.Type is null ? "区域" : site.Type == 1 ? "港口" : "据点";
        return $"{site.Name} · {kind}" + (site.Type is null ? "" : $" · {ForceName(site.Owner)} · {site.Soldiers:N0} 兵");
    }

    private string OfficerSummary(MobileAtlasOfficer officer) =>
        $"{officer.Name} · {StatusNames[Math.Clamp(officer.Status, 0, StatusNames.Length - 1)]} · " + ForceName(officer.Owner);

    private string ForceName(int? id) => id is int value
        ? _scenario?.Forces.FirstOrDefault(force => force.Id == value)?.LeaderName ?? "无所属" : "无所属";

    private static bool Matches(string searchText, string query) =>
        query.Length == 0 || searchText.Contains(query, StringComparison.Ordinal);

    private static string SearchText(string value) => MobileAtlasSourceService.SearchText(value);

    private void PickDialog(bool zip)
    {
        if (_importBusy) return;
        var dialog = new FileDialog
        {
            Title = zip ? "选择移动图鉴 ZIP 数据包" : "选择 S9 数据文件",
            Access = FileDialog.AccessEnum.Filesystem,
            FileMode = zip ? FileDialog.FileModeEnum.OpenFile : FileDialog.FileModeEnum.OpenFiles,
            UseNativeDialog = true,
        };
        if (zip) dialog.AddFilter("*.zip,*.ZIP", "ZIP 数据包", "application/zip");
        else dialog.AddFilter("*.s9,*.S9", "S9 数据文件", "application/octet-stream");
        dialog.FileSelected += path => { dialog.QueueFree(); _ = StartImportAsync([path]); };
        dialog.FilesSelected += paths => { dialog.QueueFree(); _ = StartImportAsync(paths); };
        dialog.Canceled += () => dialog.QueueFree();
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private async Task StartImportAsync(string[] paths)
    {
        if (_importBusy) return;
        _importBusy = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _importCancellation = cancellation;
        if (_cancelImport is not null) _cancelImport.Visible = true;
        if (_installation is null) BuildImport("正在导入数据…", "选择后会在后台复制、解析并校验，期间不要关闭应用。", true);
        string selectionRoot = Path.Combine(_store.ContentRoot, ".selection-" + Guid.NewGuid().ToString("N"));
        try
        {
            _messages.Enqueue("正在读取所选文件…");
            string[] sources = await StageExternalSelectionAsync(paths, selectionRoot, cancellation.Token);
            MobileAtlasImportSummary? summary = null;
            var package = await _store.ImportAsync(sources, async (directory, token) =>
                {
                    summary = await MobileAtlasSourceService.ValidateAsync(directory, token);
                },
                message => _messages.Enqueue(message), cancellation.Token);
            // The active manifest is already committed. Finish switching to that validated generation.
            _importCancellation = null;
            if (_cancelImport is not null) _cancelImport.Visible = false;
            await LoadPackageAsync(package, _lifetime.Token);
            _package = package;
            if (_statusLabel is not null && summary is { } value)
                _statusLabel.Text = $"导入完成 · {value.Scenarios} 个剧本 · {value.Officers:N0} 条武将记录 · {value.Cells:N0} 格";
        }
        catch (OperationCanceledException)
        {
            if (_installation is null) BuildImport("导入已取消", "原有数据未被改动，可以重新选择文件。", false);
            else if (_statusLabel is not null) _statusLabel.Text = "导入已取消，继续使用上一份数据。";
        }
        catch (Exception error)
        {
            GD.PushError($"移动图鉴导入失败：{error}");
            if (_installation is null) BuildImport("导入失败", error.Message + "\n原有数据未被改动。", false);
            else if (_statusLabel is not null) _statusLabel.Text = "导入失败，继续使用上一份数据：" + error.Message;
        }
        finally
        {
            if (Directory.Exists(selectionRoot)) Directory.Delete(selectionRoot, recursive: true);
            _importBusy = false;
            _importCancellation = null;
            if (_cancelImport is not null) _cancelImport.Visible = false;
        }
    }

    private async Task<string[]> StageExternalSelectionAsync(
        string[] paths, string selectionRoot, CancellationToken token)
    {
        string[] staged = new string[paths.Length];
        for (int index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            string source = paths[index];
            if (Directory.Exists(source) || File.Exists(source))
            {
                staged[index] = source;
                continue;
            }
            using GodotFileAccess? input = GodotFileAccess.Open(source, GodotFileAccess.ModeFlags.Read);
            if (input is null)
            {
                staged[index] = source;
                continue;
            }
            if (input.GetLength() > (ulong)MobileAtlasPackageStore.MaximumFileBytes)
                throw new InvalidDataException($"数据文件过大：{Path.GetFileName(source)}");
            string directory = Path.Combine(selectionRoot, $"item-{index:D4}");
            Directory.CreateDirectory(directory);
            string destination = Path.Combine(directory, Path.GetFileName(source));
            await using (var output = new FileStream(destination, FileMode.CreateNew, System.IO.FileAccess.Write,
                FileShare.None, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    byte[] chunk = input.GetBuffer(128 * 1024);
                    if (chunk.Length == 0) break;
                    await output.WriteAsync(chunk.AsMemory(), token);
                }
                await output.FlushAsync(token);
            }
            staged[index] = destination;
        }
        return staged;
    }

    private static ImageTexture CreateTexture(MobileAtlasRasterImage raster)
    {
        using var image = Image.CreateFromData(raster.Width, raster.Height, false, Image.Format.Rgba8,
            raster.Pixels);
        return ImageTexture.CreateFromImage(image);
    }

    private void Clear()
    {
        _map = null; _list = null; _details = null; _statusLabel = null; _scenarioPicker = null;
        _seasonPicker = null; _search = null; _cancelImport = null; _tabs = [];
        foreach (Node child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
    }

    private static ColorRect Background()
    {
        var background = new ColorRect { Color = new("111820"), MouseFilter = MouseFilterEnum.Ignore };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        return background;
    }

    private static MarginContainer FullMargin(Vector4 margins)
    {
        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", (int)margins.X);
        margin.AddThemeConstantOverride("margin_top", (int)margins.Y);
        margin.AddThemeConstantOverride("margin_right", (int)margins.Z);
        margin.AddThemeConstantOverride("margin_bottom", (int)margins.W);
        return margin;
    }

    private static VBoxContainer Column(Node parent, int separation)
    {
        var column = new VBoxContainer(); column.AddThemeConstantOverride("separation", separation); parent.AddChild(column);
        return column;
    }

    private static HBoxContainer Row(Node parent)
    {
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8); parent.AddChild(row); return row;
    }

    private static Label Title(Node parent, string text, int size)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        parent.AddChild(label); return label;
    }

    private static Label Wrapped(Node parent, string text, int size, Color? color = null)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", size);
        if (color is { } value) label.AddThemeColorOverride("font_color", value);
        parent.AddChild(label); return label;
    }

    private static Button Button(Node parent, string text, Action pressed, bool enabled = true)
    {
        var button = new Button { Text = text, Disabled = !enabled, CustomMinimumSize = new Vector2(0, 42) };
        button.Pressed += pressed; parent.AddChild(button); return button;
    }
}
