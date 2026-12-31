namespace San9.Client.Godot;

/// <summary>A native touch event interpreted for map navigation and selection.</summary>
public enum MapTouchEventKind
{
    Cancel,
    Pan,
    Transform,
    Tap,
    LongPress,
}

/// <summary>One completed or incremental map touch operation in logical canvas coordinates.</summary>
public readonly record struct MapTouchEvent(MapTouchEventKind Kind, CanvasPoint Previous, CanvasPoint Current,
    double Scale = 1);

/// <summary>Owns a two-contact map gesture and suppresses commands after pinch or cancellation.</summary>
public sealed class MapTouchController
{
    public const double TapSlop = 6;
    public const double LongPressSeconds = .55;
    public const double MinimumPinchSpan = 12;

    private enum Phase
    {
        Idle,
        Pressed,
        Panning,
        Pinching,
        LongPressed,
        Suppressed,
    }

    private sealed record Contact(CanvasPoint Current);

    private readonly Dictionary<int, Contact> _contacts = [];
    private Phase _phase;
    private int _primary;
    private CanvasPoint _origin;
    private CanvasPoint _previous;
    private double _pressedAt;
    private CanvasPoint _pinchFocus;
    private double _pinchSpan;

    public bool HasContacts => _contacts.Count > 0;
    public bool IsPressed => _phase is Phase.Pressed or Phase.Panning or Phase.LongPressed;
    public bool IsMultiTouch => (_phase is Phase.Pinching or Phase.Suppressed) && _contacts.Count > 1;

    public IReadOnlyList<MapTouchEvent> Down(int index, CanvasPoint point, double time)
    {
        if (_contacts.ContainsKey(index)) return [];
        _contacts.Add(index, new(point));
        if (_phase == Phase.Idle && _contacts.Count == 1)
        {
            _primary = index;
            _origin = _previous = point;
            _pressedAt = time;
            _phase = Phase.Pressed;
            return [];
        }

        bool wasCommand = _phase is Phase.Pressed or Phase.LongPressed;
        bool canPinch = wasCommand || _phase == Phase.Panning;
        _phase = _contacts.Count == 2 && canPinch ? Phase.Pinching : Phase.Suppressed;
        if (_phase == Phase.Pinching) AnchorPinch();
        return wasCommand ? [new(MapTouchEventKind.Cancel, point, point)] : [];
    }

    public IReadOnlyList<MapTouchEvent> Move(int index, CanvasPoint point, double time)
    {
        if (!_contacts.ContainsKey(index)) return [];
        _contacts[index] = new(point);
        if (_phase == Phase.Pressed && index == _primary)
        {
            double dx = point.X - _origin.X, dy = point.Y - _origin.Y;
            if (dx * dx + dy * dy <= TapSlop * TapSlop) return [];

            _phase = Phase.Panning;
            var previous = _previous;
            _previous = point;
            return [new(MapTouchEventKind.Cancel, _origin, _origin),
                new(MapTouchEventKind.Pan, previous, point, 1)];
        }
        if (_phase == Phase.Panning && index == _primary)
        {
            var previous = _previous;
            _previous = point;
            return [new(MapTouchEventKind.Pan, previous, point, 1)];
        }
        if (_phase == Phase.Pinching)
        {
            var previousFocus = _pinchFocus;
            double previousSpan = _pinchSpan;
            if (!TryPinch(out var focus, out double span)) return [];
            _pinchFocus = focus;
            _pinchSpan = span;
            double scale = previousSpan >= MinimumPinchSpan && span >= MinimumPinchSpan
                ? span / previousSpan : 1;
            return [new(MapTouchEventKind.Transform, previousFocus, focus, Math.Clamp(scale, .5, 2))];
        }
        return [];
    }

    public IReadOnlyList<MapTouchEvent> Up(int index, CanvasPoint point, double time)
    {
        if (!_contacts.Remove(index)) return [];
        if (_phase == Phase.Pressed && index == _primary && _contacts.Count == 0)
        {
            _phase = Phase.Idle;
            double dx = point.X - _origin.X, dy = point.Y - _origin.Y;
            if (time - _pressedAt <= LongPressSeconds && dx * dx + dy * dy <= TapSlop * TapSlop)
                return [new(MapTouchEventKind.Tap, _origin, point)];
            return [];
        }
        if (_contacts.Count == 0)
        {
            _phase = Phase.Idle;
            return [];
        }
        // After a pinch, a remaining finger never becomes a fresh tap, pan, or command.
        if (_phase is Phase.Pinching or Phase.Suppressed) _phase = Phase.Suppressed;
        return [];
    }

    public IReadOnlyList<MapTouchEvent> Tick(double time)
    {
        if (_phase != Phase.Pressed || time - _pressedAt < LongPressSeconds) return [];
        _phase = Phase.LongPressed;
        return [new(MapTouchEventKind.LongPress, _origin, _origin)];
    }

    public IReadOnlyList<MapTouchEvent> Cancel()
    {
        if (_phase == Phase.Idle && _contacts.Count == 0) return [];
        var point = _contacts.Values.FirstOrDefault()?.Current ?? _origin;
        _contacts.Clear();
        _phase = Phase.Idle;
        return [new(MapTouchEventKind.Cancel, point, point)];
    }

    private void AnchorPinch()
    {
        if (TryPinch(out _pinchFocus, out _pinchSpan)) return;
        _pinchFocus = _origin;
        _pinchSpan = 0;
    }

    private bool TryPinch(out CanvasPoint focus, out double span)
    {
        if (_contacts.Count < 2)
        {
            focus = default;
            span = 0;
            return false;
        }
        var enumerator = _contacts.Values.GetEnumerator();
        enumerator.MoveNext();
        var first = enumerator.Current.Current;
        enumerator.MoveNext();
        var second = enumerator.Current.Current;
        focus = new((first.X + second.X) / 2, (first.Y + second.Y) / 2);
        double dx = first.X - second.X, dy = first.Y - second.Y;
        span = Math.Sqrt(dx * dx + dy * dy);
        return true;
    }
}
