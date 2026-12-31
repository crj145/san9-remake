using Godot;
using San9.Application.Presentation;
using San9.Content.Text;
using San9.Rendering;

namespace San9.Client.Godot;

/// <summary>The shared framed map command list, independent of popup or persistent selection ownership.</summary>
public partial class MapCommandList : Control
{
    public TextureScope Textures { get; init; } = null!;
    public TextCatalog Texts { get; init; } = null!;
    public Action<MapCommandEntry, InformationMenuButton>? Activated { get; init; }
    private readonly List<(InformationMenuButton Button, MapCommandEntry Entry)> _items = [];
    public IReadOnlyList<(InformationMenuButton Button, MapCommandEntry Entry)> Items => _items;
    private static int PrimaryWidth => MobileUi.Enabled
        ? (int)MathF.Ceiling(MobileUi.Pixels(CommandMenuGeometry.PrimaryWidth)) : CommandMenuGeometry.PrimaryWidth;
    private static int RowHeight => MobileUi.Enabled
        ? (int)MathF.Ceiling(MobileUi.Pixels(CommandMenuGeometry.ButtonHeight)) : CommandMenuGeometry.ButtonHeight;
    private static int CapHeight => MobileUi.Enabled ? (int)MathF.Ceiling(MobileUi.Pixels(16)) : 16;

    public void SetEntries(IReadOnlyList<MapCommandEntry> entries)
    {
        foreach (var item in _items) { RemoveChild(item.Button); item.Button.QueueFree(); }
        _items.Clear();
        Size = new(PrimaryWidth, 2 * CapHeight + entries.Count * RowHeight);
        MouseFilter = MouseFilterEnum.Stop;
        foreach (var entry in entries)
        {
            var button = new InformationMenuButton
            {
                Title = CommandText.Resolve(Texts, "title." + entry.Id), Disabled = !entry.Enabled,
                Textures = Textures,
                Position = MobileUi.Enabled
                    ? new Vector2((int)MathF.Ceiling(MobileUi.Pixels(11)), CapHeight + _items.Count * RowHeight)
                    : new(11, 16 + _items.Count * 28),
                Size = MobileUi.Enabled
                    ? new Vector2((int)MathF.Ceiling(MobileUi.Pixels(CommandMenuGeometry.ButtonWidth)), RowHeight)
                    : new(CommandMenuGeometry.ButtonWidth, CommandMenuGeometry.ButtonHeight),
                SkinPrefix = $"command-primary-{entry.Tone.ToString().ToLowerInvariant()}"
            };
            button.Pressed += () => { if (entry.Enabled) Activated?.Invoke(entry, button); };
            AddChild(button); _items.Add((button, entry));
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_items.Count == 0) return;
        if (!MobileUi.Enabled)
        {
            DrawTexture(Textures.Get("command-top", this), Vector2.Zero);
            for (int i = 0; i < _items.Count; i++)
                DrawTexture(Textures.Get("command-middle", this), new(0, 16 + i * 28));
            DrawTexture(Textures.Get("command-bottom", this), new(0, Size.Y - 16));
            return;
        }
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("121a22"));
        DrawTextureRect(Textures.Get("command-top", this), new(0, 0, Size.X, CapHeight), false);
        DrawTextureRect(Textures.Get("command-bottom", this),
            new(0, Size.Y - CapHeight, Size.X, CapHeight), false);
    }
}
