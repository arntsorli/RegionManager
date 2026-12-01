using RegionManager.Core;

namespace RegionManager.Tests;

public class GeometryTests
{
    [Fact]
    public void IntersectionHandlesNegativeCoordinates()
    {
        var monitor = new ScreenRect(-1920, 0, 1920, 1080);
        var window = new ScreenRect(-100, 100, 200, 200);
        Assert.Equal(20_000, monitor.IntersectionArea(window));
    }

    [Fact]
    public void TouchingRectanglesHaveNoIntersection() =>
        Assert.Equal(0, new ScreenRect(0, 0, 100, 100).IntersectionArea(new ScreenRect(100, 0, 50, 50)));
}
