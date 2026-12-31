using Godot;

namespace San9.Client.Godot;

/// <summary>Touch density for the fixed desktop canvas; desktop and headless layouts remain unchanged.</summary>
public static class MobileUi
{
    public const float TouchScale = 1.75f;
    public const float FontScale = 1.6f;
    public const float DesignWidth = 1024;
    public const float DesignHeight = 768;

    public static bool Enabled => OS.HasFeature("mobile") && DisplayServer.GetName() != "headless";

    public static float Pixels(float value) => Pixels(value, Enabled);

    public static Vector2 Size(Vector2 size) => Enabled
        ? new(MathF.Ceiling(size.X * TouchScale), MathF.Ceiling(size.Y * TouchScale))
        : size;

    public static int Font(int size) => Enabled ? Math.Max(size, (int)MathF.Ceiling(size * FontScale)) : size;

    public static Vector2 AnchoredPosition(Vector2 position, bool right, bool bottom) =>
        AnchoredPosition(position, right, bottom, Enabled);

    internal static float Pixels(float value, bool enabled) =>
        enabled ? MathF.Ceiling(value * TouchScale) : value;

    internal static Vector2 AnchoredPosition(Vector2 position, bool right, bool bottom, bool enabled)
    {
        if (!enabled) return position;
        float x = right ? DesignWidth - (DesignWidth - position.X) * TouchScale : position.X * TouchScale;
        float y = bottom ? DesignHeight - (DesignHeight - position.Y) * TouchScale : position.Y * TouchScale;
        return new(x, y);
    }
}