namespace San9.Rendering;

/// <summary>Menu-local dimensions within the actual logical viewport; reserve the command summary at the left.</summary>
public static class CommandMenuGeometry
{
    public const int ButtonWidth = 68, ButtonHeight = 28, PrimaryWidth = 90;
    public static (float X, float Y) Primary(float clickX, float clickY, int count, float width, float height,
        int buttonHeight = ButtonHeight, int primaryWidth = PrimaryWidth, int verticalPadding = 32) =>
        (Math.Clamp(clickX - 13, Math.Min(268, Math.Max(0, width - primaryWidth)), Math.Max(0, width - primaryWidth)),
         Math.Clamp(clickY - 18, 0, Math.Max(0, height - Math.Max(278, verticalPadding + count * buttonHeight))));

    public static OverlayBounds PlacePrimary(float clickX, float clickY, int count, float width, float height,
        IReadOnlyList<OverlayBounds> occupied, int buttonHeight = ButtonHeight,
        int primaryWidth = PrimaryWidth, int verticalPadding = 32)
    {
        var (x, y) = Primary(clickX, clickY, count, width, height, buttonHeight, primaryWidth, verticalPadding);
        return OverlayLayout.Place(new(x, y, primaryWidth, verticalPadding + count * buttonHeight),
            new(Math.Min(268, Math.Max(0, width - primaryWidth)), 0,
                Math.Max(primaryWidth, width - 268), height), occupied);
    }

    public static (float X, float Y) Secondary(float buttonX, float buttonY, int count, float viewportWidth,
        float viewportHeight, int buttonWidth = ButtonWidth, int buttonHeight = ButtonHeight)
    {
        int height = count * buttonHeight;
        foreach (var point in new[] { (buttonX + buttonWidth, buttonY), (buttonX + buttonWidth, buttonY + buttonHeight - height),
            (buttonX - buttonWidth, buttonY), (buttonX - buttonWidth, buttonY + buttonHeight - height) })
            if (point.Item1 >= 0 && point.Item1 + buttonWidth <= viewportWidth && point.Item2 >= 0 && point.Item2 + height <= viewportHeight) return point;
        throw new ArgumentOutOfRangeException(nameof(count), "Command column does not fit the gameplay viewport.");
    }

    public static (float X, float Y) Illustration(float primaryX, float primaryY, float viewportWidth,
        int primaryWidth = PrimaryWidth)
    {
        float x = primaryX + 144;
        if (x + 188 > viewportWidth) x = primaryX + primaryWidth - 332 + (primaryX + primaryWidth + 58 <= viewportWidth ? 58 : 0);
        return (x, primaryY);
    }
}
