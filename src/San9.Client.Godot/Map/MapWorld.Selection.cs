using Godot;
using San9.Rendering;

namespace San9.Client.Godot;

public partial class MapWorld
{
    private readonly MapSelectionGesture _selectionGesture = new();
    private bool _selectionRightCancel;
    public Rect2? SelectionRectangle => _selectionGesture.IsDragging && _selectionGesture.Start is { } start
        ? new Rect2(new((float)start.X, (float)start.Y), new((float)(_selectionGesture.End.X-start.X),
            (float)(_selectionGesture.End.Y-start.Y))).Abs() : null;
    public IReadOnlyList<int>? BoxSelectionPreview => SelectionRectangle is { } box ? UnitsInSelectionBox(box) : null;
    public bool BoxSelectionAppends => _selectionGesture.Append;
    public event Action<IReadOnlyList<int>, bool, Vector2>? UnitsBoxSelected;

    private int[] UnitsInSelectionBox(Rect2 box) => _display?.Presented?.Region.Units.Where(unit =>
    {
        var point = WorldToViewport(new(unit.AnchorX, unit.AnchorY));
        return box.HasPoint(point) && IsInputBlocked?.Invoke(point) != true;
    }).Select(unit => unit.Id).ToArray() ?? [];
    public event Action<IReadOnlyList<MapObjectTarget>, Vector2>? UnitGroupPickRequested;

    private bool HandleSelectionGesture(InputEvent input)
    {
        if (_selectionRightCancel && input is InputEventMouseButton { ButtonIndex: MouseButton.Right } right)
        {
            _selectionRightCancel = right.Pressed;
            GetViewport().SetInputAsHandled(); return true;
        }
        if (_selectionGesture.Start is null) return false;
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } ||
            input is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            _selectionRightCancel = input is InputEventMouseButton;
            _selectionGesture.Cancel(); GetViewport().SetInputAsHandled(); return true;
        }
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        { _selectionGesture.Cancel(); return false; }
        if (input is InputEventMouseMotion motion)
        {
            _selectionGesture.Move(new(motion.Position.X, motion.Position.Y));
            if (_selectionGesture.IsDragging) GetViewport().SetInputAsHandled();
            return true;
        }
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release) return false;
        CompleteSelectionGesture(release.Position);
        GetViewport().SetInputAsHandled();
        return true;
    }

    private void CompleteSelectionGesture(Vector2 point)
    {
        _selectionGesture.Move(new(point.X, point.Y));
        bool append = _selectionGesture.Append;
        var rectangle = SelectionRectangle;
        _selectionGesture.Cancel();
        if (!NavigationAvailable || TargetPicked is not null || CanIssueOrders?.Invoke() == false ||
            !CanPickAt(point) || IsInputBlocked?.Invoke(point) == true) return;
        if (rectangle is { } box)
        {
            var units = UnitsInSelectionBox(box);
            UnitsBoxSelected?.Invoke(units, append, point);
        }
        else if (append) UnitGroupPickRequested?.Invoke(ObjectsAtViewport(point), point);
        else
        {
            UnitsBoxSelected?.Invoke([], false, point);
            PickObject(point, ObjectsAtViewport(point), CommandSourceAllowed,
                () => TargetPicked is null, target => CommandMenuRequested?.Invoke(target, point));
        }
    }
}
