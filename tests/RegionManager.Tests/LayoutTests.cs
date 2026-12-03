using RegionManager.Core;

namespace RegionManager.Tests;

public class LayoutTests
{
    [Fact]
    public void DragMustMoveWithoutResizingToBeEligibleForSnapping()
    {
        var start = new ScreenRect(10, 10, 400, 300);
        Assert.True(RegionSelector.IsMoveWithoutResize(start, new ScreenRect(20, 10, 400, 300)));
        Assert.False(RegionSelector.IsMoveWithoutResize(start, start));
        Assert.False(RegionSelector.IsMoveWithoutResize(start, new ScreenRect(20, 10, 390, 300)));
    }

    [Fact]
    public void SelectsPointOnNegativeMonitorAndResolvesSharedEdges()
    {
        ScreenRect[] regions = [new(-1000, 0, 500, 800), new(-500, 0, 500, 800)];
        Assert.Equal(regions[0], RegionSelector.SelectAtPoint(-750, 1, regions));
        Assert.Equal(regions[1], RegionSelector.SelectAtPoint(-500, 1, regions));
        Assert.Null(RegionSelector.SelectAtPoint(0, 1, regions));
    }

    [Fact]
    public void ConvertsRelativeCoordinatesAgainstNegativeWorkArea()
    {
        var r = new RelativeRegion { X = 0.25, Y = 0.5, Width = 0.5, Height = 0.5 };
        Assert.Equal(new ScreenRect(-1500, 560, 800, 500), r.ToPixels(new ScreenRect(-1900, 60, 1600, 1000)));
    }

    [Fact]
    public void SelectsLargestOverlapAndDoesNotSelectOffScreenWindow()
    {
        ScreenRect[] regions = [new(0, 0, 500, 1000), new(500, 0, 500, 1000)];
        Assert.Equal(regions[1], RegionSelector.Select(new ScreenRect(400, 0, 400, 300), regions));
        Assert.Null(RegionSelector.Select(new ScreenRect(-200, 0, 100, 100), regions));
    }

    [Fact]
    public void SpecificMonitorOverridesDefaultRegardlessOfOrder()
    {
        var config = new LayoutConfiguration { Monitors = [
            new() { Device = "*", Regions = [new() { Width = 1, Height = 1 }] },
            new() { Device = "display2", Regions = [new() { Width = 0.5, Height = 1 }] }
        ] };
        config.Validate();
        Assert.Equal(new ScreenRect(0, 0, 500, 500), Assert.Single(config.RegionsFor("DISPLAY2", new ScreenRect(0, 0, 1000, 500))));
        Assert.Equal(new ScreenRect(0, 0, 1000, 500), Assert.Single(config.RegionsFor("other", new ScreenRect(0, 0, 1000, 500))));
    }

    [Theory]
    [InlineData(-0.1, 0.5)]
    [InlineData(0.8, 0.5)]
    [InlineData(0.0, 0.0)]
    public void RejectsInvalidRegions(double x, double width)
    {
        var config = new LayoutConfiguration { Monitors = [new() { Device = "*", Regions = [new() { X = x, Width = width, Height = 1 }] }] };
        Assert.Throws<InvalidDataException>(config.Validate);
    }

    [Fact]
    public void RejectsDuplicateDevicesIgnoringCase()
    {
        var config = new LayoutConfiguration { Monitors = [
            new() { Device = "display", Regions = [new() { Width = 1, Height = 1 }] },
            new() { Device = "DISPLAY", Regions = [new() { Width = 1, Height = 1 }] }
        ] };
        Assert.Throws<InvalidDataException>(config.Validate);
    }
}
