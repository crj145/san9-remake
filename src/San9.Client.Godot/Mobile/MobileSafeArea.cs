using Godot;

namespace San9.Client.Godot;

/// <summary>Projects physical display insets into the logical canvas rectangle.</summary>
public static class SafeAreaGeometry
{
    public static CanvasRectangle Resolve(int screenWidth, int screenHeight, int safeLeft, int safeTop,
        int safeRight, int safeBottom, double logicalWidth, double logicalHeight)
    {
        if (screenWidth <= 0 || screenHeight <= 0 || logicalWidth <= 0 || logicalHeight <= 0)
            return new(0, 0, Math.Max(0, logicalWidth), Math.Max(0, logicalHeight));

        double scaleX = logicalWidth / screenWidth;
        double scaleY = logicalHeight / screenHeight;
        double left = Math.Clamp(safeLeft * scaleX, 0, logicalWidth);
        double top = Math.Clamp(safeTop * scaleY, 0, logicalHeight);
        double right = Math.Clamp((screenWidth - safeRight) * scaleX, 0, logicalWidth - left);
        double bottom = Math.Clamp((screenHeight - safeBottom) * scaleY, 0, logicalHeight - top);
        return new(left, top, Math.Max(0, logicalWidth - left - right),
            Math.Max(0, logicalHeight - top - bottom));
    }
}

/// <summary>Keeps interactive client controls inside system bars and display cutouts.</summary>
public partial class MobileSafeArea : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        GetViewport().SizeChanged += Refresh;
        Refresh();
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Refresh;

    public override void _Notification(int what)
    {
        if (what == NotificationResized) Refresh();
    }

    private void Refresh()
    {
        Vector2 viewport = GetViewportRect().Size;
        Rect2 safe = ViewportSafeRect(GetWindow(), viewport);
        if (viewport.X <= 0 || viewport.Y <= 0) return;
        AnchorLeft = safe.Position.X / viewport.X;
        AnchorTop = safe.Position.Y / viewport.Y;
        AnchorRight = safe.End.X / viewport.X;
        AnchorBottom = safe.End.Y / viewport.Y;
        OffsetLeft = OffsetTop = OffsetRight = OffsetBottom = 0;
    }

    public static Rect2 ViewportSafeRect(Window window, Vector2 viewport)
    {
        Rect2 full = new(Vector2.Zero, viewport);
        if (!OS.HasFeature("mobile") || DisplayServer.GetName() == "headless") return full;
        int screenIndex = window.CurrentScreen;
        Vector2I screen = DisplayServer.ScreenGetSize(screenIndex);
        Rect2I safe = DisplayServer.GetDisplaySafeArea();
        if (safe.Size.X <= 0 || safe.Size.Y <= 0) return full;
        int right = safe.End.X, bottom = safe.End.Y;
        var resolved = SafeAreaGeometry.Resolve(screen.X, screen.Y, safe.Position.X, safe.Position.Y, right, bottom,
            viewport.X, viewport.Y);
        return new((float)resolved.X, (float)resolved.Y, (float)resolved.Width, (float)resolved.Height);
    }
}
