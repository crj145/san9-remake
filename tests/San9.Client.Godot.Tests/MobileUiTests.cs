using Godot;

namespace San9.Client.Godot.Tests;

public sealed class MobileUiTests
{
    [Fact]
    public void DesktopGeometryRemainsUnchanged()
    {
        var position = new Vector2(842, 7);
        Assert.Equal(position, MobileUi.AnchoredPosition(position, right: true, bottom: false, enabled: false));
        Assert.Equal(16, MobileUi.Pixels(16, enabled: false));
    }

    [Fact]
    public void TouchScaleGrowsControlsFromTheirScreenEdges()
    {
        Assert.Equal(28, MobileUi.Pixels(16, enabled: true));
        Assert.Equal(new Vector2(705.5f, 12.25f),
            MobileUi.AnchoredPosition(new(842, 7), right: true, bottom: false, enabled: true));
        Assert.Equal(new Vector2(882.25f, 586),
            MobileUi.AnchoredPosition(new(943, 664), right: true, bottom: true, enabled: true));
        Assert.Equal(new Vector2(1053.5f, 17.5f),
            MobileUi.AnchoredPosition(new(602, 10), right: false, bottom: false, enabled: true));
    }
}