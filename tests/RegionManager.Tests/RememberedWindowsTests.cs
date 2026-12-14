using RegionManager.Core;

namespace RegionManager.Tests;

public class RememberedWindowsTests
{
    [Fact]
    public void RestoresRelativePositionOnChangedWorkArea()
    {
        var saved = RememberedWindow.Capture("app:example", "MainWindow", "display", new ScreenRect(-960, 100, 480, 400), new ScreenRect(-1920, 0, 1920, 1000));
        Assert.NotNull(saved);
        Assert.Equal(new ScreenRect(1000, 80, 400, 320), saved.ToScreenRect(new ScreenRect(200, 0, 1600, 800)));
    }

    [Fact]
    public void RejectsWindowsOutsideWorkAreaAndInvalidValues()
    {
        Assert.Null(RememberedWindow.Capture("app", "class", "display", new ScreenRect(-101, 0, 100, 100), new ScreenRect(0, 0, 100, 100)));
        Assert.NotNull(RememberedWindow.Capture("app", "class", "display", new ScreenRect(-7, 0, 107, 100), new ScreenRect(0, 0, 100, 100)));
        var invalid = new RememberedWindow { Application = "app", WindowClass = "class", Monitor = "display", X = double.NaN, Width = 1, Height = 1 };
        Assert.Null(invalid.ToScreenRect(new ScreenRect(0, 0, 100, 100)));
    }
}
