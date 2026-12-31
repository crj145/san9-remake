using Godot;

namespace San9.Client.Godot;

/// <summary>Provides an explicit touch cancellation entry while the map owns target input.</summary>
public partial class MapTouchControls : Control
{
    public MapWorld World { get; init; } = null!;
    private Button? _cancel;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        if (!OS.HasFeature("mobile")) return;
        _cancel = new Button
        {
            Name = "CancelMapTarget",
            Text = "取消",
            FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(88, 44),
            AnchorLeft = 1,
            AnchorRight = 1,
            OffsetLeft = -108,
            OffsetRight = -16,
            OffsetTop = 12,
            OffsetBottom = 56,
            TooltipText = "取消当前地图选择",
        };
        _cancel.Pressed += () => World.CancelTouchInteraction();
        AddChild(_cancel);
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(World)) World.TouchControlBounds = null;
    }

    public override void _Process(double delta)
    {
        if (_cancel is null) return;
        bool visible = World.CancelTouchInteractionAvailable;
        _cancel.Visible = visible;
        _cancel.Disabled = !visible;
        World.TouchControlBounds = visible ? _cancel.GetGlobalRect() : null;
    }
}
