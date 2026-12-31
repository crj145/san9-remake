using Godot;
using San9.Rendering;

namespace San9.Client.Godot;

public partial class MapWorld
{
    private readonly MapTouchController _mapTouch = new();
    public bool CancelTouchInteractionAvailable => TargetPicked is not null || SelectionRectangle is not null;
    public Rect2? TouchControlBounds { get; set; }

    private static double TouchTime => Time.GetTicksMsec() / 1000.0;

    private static bool IsEmulatedTouchMouse(InputEvent input) => input is InputEventMouse { Device: -1 };

    public bool CancelTouchInteraction()
    {
        if (TargetPicked is { } pick)
        {
            ApplyTouchEvents(_mapTouch.Cancel());
            pick(null);
            return true;
        }
        if (!_mapTouch.HasContacts && _selectionGesture.Start is null) return false;
        _mapTouch.Cancel();
        _selectionGesture.Cancel();
        return true;
    }

    private bool HandleTouchPressOrMove(InputEvent input)
    {
        if (_map is null) return false;
        if (input is InputEventScreenTouch { Pressed: true } press)
        {
            if (!CanPickAt(press.Position) || TouchBlockedAt(press.Position)) return false;
            if (!_mapTouch.HasContacts && TargetPicked is null && CanIssueOrders?.Invoke() != false)
                _selectionGesture.Press(new(press.Position.X, press.Position.Y), false);
            ApplyTouchEvents(_mapTouch.Down((int)press.Index, new(press.Position.X, press.Position.Y), TouchTime));
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (input is not InputEventScreenDrag drag || !_mapTouch.HasContacts) return false;
        ApplyTouchEvents(_mapTouch.Move((int)drag.Index, new(drag.Position.X, drag.Position.Y), TouchTime));
        GetViewport().SetInputAsHandled();
        return true;
    }

    private bool HandleTouchRelease(InputEventScreenTouch release)
    {
        if (release.Pressed || !_mapTouch.HasContacts) return false;
        if (release.Canceled)
        {
            ApplyTouchEvents(_mapTouch.Cancel());
            return true;
        }
        ApplyTouchEvents(_mapTouch.Up((int)release.Index, new(release.Position.X, release.Position.Y), TouchTime));
        return true;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut)
        {
            _mapTouch.Cancel();
            _selectionGesture.Cancel();
        }
    }

    private void TickTouch()
    {
        ApplyTouchEvents(_mapTouch.Tick(TouchTime));
        if (_mapTouch.HasContacts && !NavigationAvailable) ApplyTouchEvents(_mapTouch.Cancel());
    }

    private void ApplyTouchEvents(IReadOnlyList<MapTouchEvent> events)
    {
        foreach (var item in events)
        {
            switch (item.Kind)
            {
                case MapTouchEventKind.Cancel:
                    _selectionGesture.Cancel();
                    _edgeScroll.CancelGesture();
                    _edgeCursor.Show(default, false);
                    break;
                case MapTouchEventKind.Pan:
                    MoveWorld(-(item.Current.X - item.Previous.X) / RequestedZoom,
                        -(item.Current.Y - item.Previous.Y) / RequestedZoom);
                    break;
                case MapTouchEventKind.Transform:
                    ApplyTouchTransform(item);
                    break;
                case MapTouchEventKind.Tap:
                    HandleTouchTap(new((float)item.Current.X, (float)item.Current.Y));
                    break;
                case MapTouchEventKind.LongPress:
                    HandleTouchLongPress(new((float)item.Current.X, (float)item.Current.Y));
                    break;
            }
        }
    }

    private void ApplyTouchTransform(MapTouchEvent item)
    {
        double oldZoom = RequestedZoom;
        float zoom = Math.Clamp((float)(oldZoom * item.Scale), .25f, 2);
        var previous = new Vector2((float)item.Previous.X, (float)item.Previous.Y);
        var current = new Vector2((float)item.Current.X, (float)item.Current.Y);
        var center = RequestedPosition + (previous - ViewportSize / 2) / (float)oldZoom -
            (current - ViewportSize / 2) / zoom;
        RequestView(new(center.X, center.Y, zoom));
    }

    private void HandleTouchTap(Vector2 point)
    {
        if (!CanPickAt(point) || TouchBlockedAt(point)) return;
        if (TargetPicked is { } pick)
        {
            if (SitePicked is { } sitePick)
            {
                if (ConstructionHit(point).Cell is { } cell) sitePick(cell);
            }
            else if (ObjectsAtViewport(point) is { Count: > 0 } hits)
                PickObject(point, hits, TargetAllowed, () => TargetPicked == pick, target => pick(target));
            else
            {
                var world = ViewportToWorld(point);
                if (MapGeometry.TrySquare(world.X, world.Y, out int x, out int y, _map!.Width, _map.Height))
                    WaypointPicked?.Invoke(new(x, y));
            }
            return;
        }
        if (CanIssueOrders?.Invoke() == false || _selectionGesture.Start is null) return;
        CompleteSelectionGesture(point);
    }

    private void HandleTouchLongPress(Vector2 point)
    {
        if (TargetPicked is { } pick)
        {
            pick(null);
            return;
        }
        if (!CanPickAt(point) || TouchBlockedAt(point) || CanIssueOrders?.Invoke() == false) return;
        RequestContextAt(point);
    }

    private bool TouchBlockedAt(Vector2 point) => IsInputBlocked?.Invoke(point) == true ||
        TouchControlBounds is { } bounds && bounds.HasPoint(point);
}
