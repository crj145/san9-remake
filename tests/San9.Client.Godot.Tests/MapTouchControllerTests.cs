namespace San9.Client.Godot.Tests;

public sealed class MapTouchControllerTests
{
    [Fact]
    public void SmallJitterStillProducesOneTapOnRelease()
    {
        var touch = new MapTouchController();
        Assert.Empty(touch.Down(3, new(100, 100), 10));
        Assert.Empty(touch.Move(3, new(103, 101), 10.1));
        var result = touch.Up(3, new(102, 101), 10.2);
        Assert.Single(result);
        Assert.Equal(MapTouchEventKind.Tap, result[0].Kind);
        Assert.False(touch.HasContacts);
    }

    [Fact]
    public void CrossingSlopCancelsSelectionAndEmitsOnlySubsequentPanSteps()
    {
        var touch = new MapTouchController();
        touch.Down(1, new(100, 100), 1);
        var start = touch.Move(1, new(108, 100), 1.1);
        Assert.Equal(new[] { MapTouchEventKind.Cancel, MapTouchEventKind.Pan }, start.Select(item => item.Kind));
        Assert.Equal(8, start[1].Current.X - start[1].Previous.X);
        var next = touch.Move(1, new(111, 97), 1.2);
        Assert.Single(next);
        Assert.Equal(MapTouchEventKind.Pan, next[0].Kind);
        Assert.Equal(new CanvasPoint(3, -3), new(next[0].Current.X - next[0].Previous.X,
            next[0].Current.Y - next[0].Previous.Y));
        Assert.Empty(touch.Up(1, new(111, 97), 1.3));
    }

    [Fact]
    public void LongPressFiresOnceAndReleaseCannotBecomeATap()
    {
        var touch = new MapTouchController();
        touch.Down(2, new(40, 60), 5);
        Assert.Empty(touch.Tick(5 + MapTouchController.LongPressSeconds - .01));
        var held = touch.Tick(5 + MapTouchController.LongPressSeconds + .01);
        Assert.Single(held);
        Assert.Equal(MapTouchEventKind.LongPress, held[0].Kind);
        Assert.Empty(touch.Tick(6));
        Assert.Empty(touch.Up(2, new(40, 60), 6));
    }

    [Fact]
    public void PinchTransformsAroundTheMovingMidpointAndLiftingOneFingerNeverCommands()
    {
        var touch = new MapTouchController();
        touch.Down(1, new(0, 0), 1);
        var pinch = touch.Down(2, new(100, 0), 1.1);
        Assert.Single(pinch);
        Assert.Equal(MapTouchEventKind.Cancel, pinch[0].Kind);
        var transform = touch.Move(1, new(20, 0), 1.2);
        Assert.Single(transform);
        Assert.Equal(MapTouchEventKind.Transform, transform[0].Kind);
        Assert.Equal(new CanvasPoint(50, 0), transform[0].Previous);
        Assert.Equal(new CanvasPoint(60, 0), transform[0].Current);
        Assert.Equal(.8, transform[0].Scale, 6);
        Assert.Empty(touch.Up(1, new(20, 0), 1.3));
        Assert.Empty(touch.Move(2, new(400, 300), 1.4));
        Assert.Empty(touch.Up(2, new(400, 300), 1.5));
        Assert.False(touch.HasContacts);
    }

    [Fact]
    public void AddingASecondFingerDuringAPanStartsPinchWithoutASecondCancel()
    {
        var touch = new MapTouchController();
        touch.Down(1, new(0, 0), 1);
        touch.Move(1, new(20, 0), 1.1);
        Assert.Empty(touch.Down(2, new(20, 100), 1.2));
        var transform = touch.Move(2, new(20, 140), 1.3);
        Assert.Single(transform);
        Assert.Equal(MapTouchEventKind.Transform, transform[0].Kind);
        Assert.Equal(140d / 100d, transform[0].Scale, 6);
    }

    [Fact]
    public void CancelClearsEveryContactAndSuppressesLaterReleases()
    {
        var touch = new MapTouchController();
        touch.Down(1, new(10, 10), 1);
        touch.Down(2, new(50, 10), 1.1);
        Assert.Single(touch.Cancel());
        Assert.False(touch.HasContacts);
        Assert.Empty(touch.Up(1, new(10, 10), 1.2));
        Assert.Empty(touch.Up(2, new(50, 10), 1.2));
    }
}
