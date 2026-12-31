namespace San9.Client.Godot.Tests;

public sealed class SafeAreaGeometryTests
{
    [Fact]
    public void PhysicalInsetsMapIntoExpandedLogicalCanvas()
    {
        var rect = SafeAreaGeometry.Resolve(2688, 1216, 96, 40, 2640, 1192, 1700, 768);
        Assert.Equal(1700d * 96 / 2688, rect.X, 6);
        Assert.Equal(768d * 40 / 1216, rect.Y, 6);
        Assert.Equal(1700d * (2688 - 96 - 48) / 2688, rect.Width, 6);
        Assert.Equal(768d * 24 / 1216, 768 - (rect.Y + rect.Height), 6);
    }

    [Fact]
    public void InvalidOrOversizedInsetsNeverProduceNegativeAreas()
    {
        Assert.Equal(new CanvasRectangle(0, 0, 1024, 768),
            SafeAreaGeometry.Resolve(0, 1216, 10, 10, 2600, 1200, 1024, 768));
        var rect = SafeAreaGeometry.Resolve(100, 100, 80, 80, 10, 10, 1000, 700);
        Assert.True(rect.Width >= 0);
        Assert.True(rect.Height >= 0);
        Assert.True(rect.X + rect.Width <= 1000);
        Assert.True(rect.Y + rect.Height <= 700);
    }
}
