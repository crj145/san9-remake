using Godot;
using San9.Rendering;

namespace San9.Client.Godot;

public partial class InformationMenuButton : BaseButton
{
    public string SkinPrefix { get; init; } = "information-menu-button";
    public Vector4 TextInsets { get; init; }
    public HorizontalAlignment TextAlignment { get; init; } = HorizontalAlignment.Center;
    private string _title = "";
    public string Title
    {
        get => _title;
        set { _title = value; if (_label is not null) _label.Text = value; }
    }
    public string HintText { get; set; } = "";
    public bool ClipTitle { get; init; }
    public string? RichTitle { get; init; }
    public string DisplayText => _richLabel?.GetParsedText() ?? Title;
    public Func<bool, bool, bool, GameTextStyle> TextStyle { get; init; } = GameTextStyles.InformationMenu;
    public TextureScope Textures { get; init; } = null!;
    private readonly GameTextPresenter _text = new();
    private Label? _label;
    private GameRichTextLabel? _richLabel;
    private (bool Hovered, bool Pressed, bool Disabled)? _state;
    public int VisualFrame { get; private set; }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        if (RichTitle is not null)
        {
            _richLabel = new() { Textures = Textures, MouseFilter = MouseFilterEnum.Ignore };
            AddChild(_richLabel);
            Resized += LayoutRichTitle;
        }
        else
        {
            _label = new Label { Text = Title, Size = Size, ClipText = ClipTitle,
                TextOverrunBehavior = ClipTitle ? TextServer.OverrunBehavior.TrimEllipsis : TextServer.OverrunBehavior.NoTrimming,
                HorizontalAlignment = TextAlignment,
                VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            AddChild(_label);
            _label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        RefreshVisual();
    }

    public override void _Process(double delta) => RefreshVisual();
    public void RefreshVisual()
    {
        bool pressed = !Disabled && GetDrawMode() is DrawMode.Pressed or DrawMode.HoverPressed;
        var state = (IsHovered(), pressed, Disabled);
        if (_state == state) return;
        _state = state;
        var style = TextStyle(state.Item1, pressed, Disabled);
        var offset = pressed ? new Vector2(2, 2) : Vector2.Zero;
        if (_label is not null)
        {
            _text.Apply(_label, style);
            _label.OffsetLeft = TextInsets.X + offset.X;
            _label.OffsetTop = TextInsets.Y + offset.Y;
            _label.OffsetRight = -TextInsets.Z + offset.X;
            _label.OffsetBottom = -TextInsets.W + offset.Y;
        }
        if (_richLabel is not null)
        {
            _richLabel.Present("[center]" + RichTitle + "[/center]", style);
            LayoutRichTitle();
        }
        VisualFrame = ButtonVisualState.Frame(false, state.Item1, pressed, Disabled);
        QueueRedraw();
    }

    private void LayoutRichTitle()
    {
        if (_richLabel is null) return;
        bool pressed = _state?.Pressed == true;
        var offset = pressed ? new Vector2(2, 2) : Vector2.Zero;
        float height = _richLabel.GetThemeFont("normal_font").GetHeight(_richLabel.Style.FontSize);
        _richLabel.Position = new Vector2(TextInsets.X, (Size.Y - height + TextInsets.Y - TextInsets.W) / 2) + offset;
        _richLabel.Size = new(Size.X - TextInsets.X - TextInsets.Z, height);
    }

    public override void _Draw()
    {
        string suffix = VisualFrame == 0 ? "" : $"-{VisualFrame}";
        var left = Textures.Get(SkinPrefix + "-left" + suffix, this);
        var middle = Textures.Get(SkinPrefix + "-middle" + suffix, this);
        var right = Textures.Get(SkinPrefix + "-right" + suffix, this);
        float leftWidth = left.GetWidth(), rightWidth = right.GetWidth();
        float end = Size.X - rightWidth;
        bool command = MobileUi.Enabled &&
            (SkinPrefix.StartsWith("command-primary-", StringComparison.Ordinal) ||
             SkinPrefix.StartsWith("command-secondary-", StringComparison.Ordinal));
        if (!command)
        {
            DrawTextureRect(left, new(0, 0, leftWidth, Size.Y), false);
            for (float x = leftWidth; x < end; x += middle.GetWidth())
            {
                float width = Math.Min(middle.GetWidth(), end - x);
                DrawTextureRect(middle, new(x, 0, width, Size.Y), false);
            }
            DrawTextureRect(right, new(end, 0, rightWidth, Size.Y), false);
            return;
        }
        const float borderRows = 2;
        float sourceHeight = left.GetHeight() - borderRows * 2;
        float capScale = Size.X / (leftWidth + rightWidth);
        float scaledLeft = leftWidth * capScale;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("121a22"));
        DrawTextureRectRegion(left, new(0, 0, scaledLeft, Size.Y),
            new(0, borderRows, leftWidth, sourceHeight));
        DrawTextureRectRegion(right, new(scaledLeft, 0, Size.X - scaledLeft, Size.Y),
            new(0, borderRows, rightWidth, sourceHeight));
    }

    public override void _ExitTree() { _text.Dispose(); }
}
