using Godot;

namespace San9.Client.Godot;

/// <summary>Touch-first, offline map view using the shared two-contact gesture controller.</summary>
public partial class MobileAtlasMapView : Control
{
    private static readonly Color[] ForceColors =
    [
        new("8a8a79"), new("b24b3e"), new("3f7f73"), new("b18b3d"), new("6657a8"), new("3b6fa1"),
        new("a14f80"), new("687d3d"), new("9a6439"), new("4e8c9b"), new("7a6691"), new("ad5e54"),
    ];

    private readonly MapTouchController _touch = new();
    private MobileAtlasInstallation? _installation;
    private MobileAtlasScenario? _scenario;
    private ImageTexture? _texture;
    private WorldRectangle _bounds;
    private Vector2 _camera;
    private float _zoom = .1f, _fitZoom = .1f;
    private bool _fit = true;
    private int _selected = -1;

    public event Action<int>? CellSelected;
    public event Action<MobileAtlasSite>? SiteSelected;
    public int SelectedCell => _selected;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        GetViewport().SizeChanged += ResizeView;
        ResizeView();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= ResizeView;
        _touch.Cancel();
        _texture?.Dispose();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut) _touch.Cancel();
    }

    public void SetContent(MobileAtlasInstallation installation, MobileAtlasScenario scenario,
        ImageTexture texture, WorldRectangle bounds)
    {
        _installation = installation;
        _scenario = scenario;
        _texture = texture;
        _bounds = bounds;
        _selected = -1;
        ResizeView();
        QueueRedraw();
    }

    public void ShowScenario(MobileAtlasScenario scenario)
    {
        _scenario = scenario;
        QueueRedraw();
    }

    public void ReplaceMap(ImageTexture texture, WorldRectangle bounds)
    {
        var previous = _texture;
        _texture = texture;
        _bounds = bounds;
        ResizeView();
        QueueRedraw();
        previous?.Dispose();
    }

    public void FocusSite(MobileAtlasSite site)
    {
        if (_installation is null) return;
        _selected = site.Y * _installation.Map.Width + site.X;
        _camera = SiteWorld(site);
        _zoom = Math.Clamp(Math.Max(_fitZoom * 3.3f, .3f), _fitZoom, .58f);
        _fit = false;
        ClampCamera();
        QueueRedraw();
    }

    public override void _Process(double delta) => Apply(_touch.Tick(Time.GetTicksMsec() / 1000.0));

    public override void _Input(InputEvent input)
    {
        if (ApplyTouch(input, inputLocal: false)) GetViewport().SetInputAsHandled();
    }

    private bool ApplyTouch(InputEvent input, bool inputLocal)
    {
        double time = Time.GetTicksMsec() / 1000.0;
        if (input is InputEventScreenTouch touch)
        {
            var position = inputLocal ? touch.Position : ViewportToLocal(touch.Position);
            if (touch.Canceled)
            {
                if (!_touch.HasContacts) return false;
                Apply(_touch.Cancel());
                return true;
            }
            if (!touch.Pressed && _touch.HasContacts)
            {
                Apply(_touch.Up((int)touch.Index, new(position.X, position.Y), time));
                return true;
            }
            if (!inputLocal && !new Rect2(Vector2.Zero, Size).HasPoint(position)) return false;
            Apply(touch.Pressed
                ? _touch.Down((int)touch.Index, new(position.X, position.Y), time)
                : _touch.Up((int)touch.Index, new(position.X, position.Y), time));
            return true;
        }
        if (input is InputEventScreenDrag drag)
        {
            var position = inputLocal ? drag.Position : ViewportToLocal(drag.Position);
            if (!_touch.HasContacts && !inputLocal && !new Rect2(Vector2.Zero, Size).HasPoint(position)) return false;
            Apply(_touch.Move((int)drag.Index, new(position.X, position.Y), time));
            return true;
        }
        return false;
    }

    private Vector2 ViewportToLocal(Vector2 viewport) =>
        GetGlobalTransformWithCanvas().AffineInverse() * viewport;

    private void Apply(IReadOnlyList<MapTouchEvent> events)
    {
        foreach (var item in events)
        {
            if (item.Kind == MapTouchEventKind.Cancel) continue;
            if (item.Kind == MapTouchEventKind.Pan)
            {
                _fit = false;
                _camera -= new Vector2((float)(item.Current.X - item.Previous.X),
                    (float)(item.Current.Y - item.Previous.Y)) / _zoom;
                ClampCamera(); QueueRedraw();
            }
            else if (item.Kind == MapTouchEventKind.Transform)
            {
                _fit = false;
                var previous = new Vector2((float)item.Previous.X, (float)item.Previous.Y);
                var current = new Vector2((float)item.Current.X, (float)item.Current.Y);
                float zoom = Math.Clamp(_zoom * (float)item.Scale, _fitZoom, .58f);
                var anchor = _camera + (previous - Size / 2) / _zoom;
                _camera = anchor - (current - Size / 2) / zoom;
                _zoom = zoom; ClampCamera(); QueueRedraw();
            }
            else if (item.Kind is MapTouchEventKind.Tap or MapTouchEventKind.LongPress)
                Pick(new((float)item.Current.X, (float)item.Current.Y));
        }
    }

    private void Pick(Vector2 point)
    {
        if (_installation is null || _scenario is null) return;
        MobileAtlasSite? nearest = null;
        float distance = 30 * 30;
        foreach (var site in _scenario.Sites.Where(site => site.Type is not null))
        {
            float current = WorldToView(SiteWorld(site)).DistanceSquaredTo(point);
            if (current >= distance) continue;
            nearest = site; distance = current;
        }
        if (nearest is not null)
        {
            _selected = nearest.Y * _installation.Map.Width + nearest.X;
            SiteSelected?.Invoke(nearest);
            QueueRedraw();
            return;
        }
        int cell = CellAt(point);
        if (cell < 0) return;
        _selected = cell;
        CellSelected?.Invoke(cell);
        QueueRedraw();
    }

    private int CellAt(Vector2 local)
    {
        if (_installation is null) return -1;
        var map = _installation.Map;
        var world = ViewToWorld(local);
        int best = -1;
        float bestDistance = 28 * 28;
        for (int elevation = 0; elevation <= 7; elevation++)
        {
            float sum = world.Y / 16 + 199 + .625f * (elevation - 1);
            int x = (int)MathF.Round((sum + world.X / 32) / 2);
            int y = (int)MathF.Round((sum - world.X / 32) / 2);
            if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) continue;
            float distance = CellWorld(x, y).DistanceSquaredTo(world);
            if (distance >= bestDistance) continue;
            best = y * map.Width + x; bestDistance = distance;
        }
        return best;
    }

    private Vector2 CellWorld(int x, int y)
    {
        var map = _installation!.Map;
        int index = y * (map.Width + 1) + x;
        float average = (map.CornerY[index] + map.CornerY[index + 1] + map.CornerY[index + map.Width + 1] +
            map.CornerY[index + map.Width + 2]) / 4;
        return new((x - y) * 32f, average);
    }

    private Vector2 SiteWorld(MobileAtlasSite site) => CellWorld(site.X, site.Y);
    private Vector2 WorldToView(Vector2 world) => (world - _camera) * _zoom + Size / 2;
    private Vector2 ViewToWorld(Vector2 view) => (view - Size / 2) / _zoom + _camera;

    private void ResizeView()
    {
        if (_bounds.Width <= 0 || Size.X <= 0 || Size.Y <= 0) return;
        _fitZoom = Math.Min(Size.X / _bounds.Width, Size.Y / _bounds.Height) * .96f;
        if (_fit || _zoom < _fitZoom)
        {
            _zoom = _fitZoom;
            _camera = _bounds.Center;
            _fit = true;
        }
        ClampCamera();
        QueueRedraw();
    }

    private void ClampCamera()
    {
        if (_bounds.Width <= 0) return;
        _camera.X = Math.Clamp(_camera.X, _bounds.X, _bounds.EndX);
        _camera.Y = Math.Clamp(_camera.Y, _bounds.Y, _bounds.EndY);
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("18251f"));
        if (_texture is null || _scenario is null || _installation is null) return;
        var topLeft = WorldToView(new(_bounds.X, _bounds.Y));
        DrawTextureRect(_texture, new Rect2(topLeft, new(_bounds.Width * _zoom, _bounds.Height * _zoom)), false);
        var font = GetThemeFont("font");
        foreach (var site in _scenario.Sites.Where(site => site.Type is not null))
        {
            var point = WorldToView(SiteWorld(site));
            if (!new Rect2(-40, -40, Size.X + 80, Size.Y + 80).HasPoint(point)) continue;
            var color = site.Owner is int owner ? ForceColors[Math.Abs(owner) % ForceColors.Length] : ForceColors[0];
            if (site.Id < 50) DrawCircle(point, 7, color, true, -1, true);
            else DrawRect(new(point - new Vector2(5, 5), new(10, 10)), color, true);
            if (_selected == site.Y * _installation.Map.Width + site.X)
                DrawArc(point, 11, 0, MathF.Tau, 24, new("ffdc75"), 2);
            if (_zoom >= _fitZoom * 1.55f)
                DrawString(font, point + new Vector2(10, -8), site.Name, HorizontalAlignment.Left, -1, 14,
                    new("fff3d9"));
        }
    }
}
