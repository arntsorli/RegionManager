using RegionManager.Core;

namespace RegionManager.Tests;

public class AreaLayoutsTests
{
    [Fact]
    public void RepeatedSelectionCanReachAreasHiddenByOverlaps()
    {
        RelativeRegion[] areas = [new() { X = 0, Y = 0, Width = 1, Height = 1 }, new() { X = .25, Y = .25, Width = .5, Height = .5 }];
        Assert.Equal(1, AreaLayouts.SelectAt(areas, .5, .5, -1));
        Assert.Equal(0, AreaLayouts.SelectAt(areas, .5, .5, 1));
        Assert.Equal(1, AreaLayouts.SelectAt(areas, .5, .5, 0));
        Assert.Equal(-1, AreaLayouts.SelectAt(areas, 1.1, .5, 1));
    }
    [Fact]
    public void UltrawideAreasRespectNegativeMonitorAndTaskbarOffset()
    {
        var workArea = new ScreenRect(-3440, 40, 3440, 1400);
        var areas = AreaLayouts.Defaults()[0].Areas.Select(area => area.ToPixels(workArea)).ToArray();
        Assert.Equal(new ScreenRect(-3440, 40, 860, 1400), areas[0]);
        Assert.Equal(new ScreenRect(-2580, 40, 1720, 1400), areas[1]);
        Assert.Equal(new ScreenRect(-860, 40, 860, 1400), areas[2]);
        Assert.Equal(areas[1], AreaNavigation.Next(areas[0], areas, AreaDirection.Right));
        Assert.Equal(areas[2], AreaNavigation.Next(areas[1], areas, AreaDirection.Right));
    }
    [Fact]
    public void DrawingInReverseClampsAndAlignsToExistingAreas()
    {
        var left = new RelativeRegion { X = 0, Y = 0, Width = .25, Height = 1 };
        var result = AreaLayouts.FromDrag(1.1, .99, .26, .01, [left]);
        Assert.NotNull(result);
        Assert.Equal(.25, result.X);
        Assert.Equal(0, result.Y);
        Assert.Equal(.75, result.Width);
        Assert.Equal(1, result.Height);
        Assert.Null(AreaLayouts.FromDrag(.1, .1, .1, .9, []));
        Assert.Null(AreaLayouts.FromDrag(double.NaN, 0, 1, 1, []));
    }
    [Fact]
    public void DrawingSnapsOnlyNearScreenOrExistingEdges()
    {
        Assert.Equal(0, AreaLayouts.SnapEdge(.01, []));
        Assert.Equal(1, AreaLayouts.SnapEdge(.99, []));
        Assert.Equal(.25, AreaLayouts.SnapEdge(.26, [.25, .5]));
        Assert.Equal(.3, AreaLayouts.SnapEdge(.3, [.25, .5]));
    }
    [Fact]
    public void DefaultsAreValidIndependentAndIncludeUltrawide()
    {
        var layouts = AreaLayouts.Defaults();
        Assert.Equal(3, layouts.Count);
        Assert.All(layouts, layout => Assert.True(layout.IsValid()));
        Assert.Equal(new[] { .25, .5, .25 }, layouts[0].Areas.Select(a => a.Width));
        layouts.Clear();
        Assert.Equal(3, AreaLayouts.Defaults().Count);
    }

    [Fact]
    public void NavigationMovesBetweenAreasAndStopsAtEdges()
    {
        ScreenRect[] areas = [new(0, 0, 250, 500), new(250, 0, 500, 500), new(750, 0, 250, 500)];
        Assert.Equal(areas[1], AreaNavigation.Next(areas[0], areas, AreaDirection.Right));
        Assert.Equal(areas[0], AreaNavigation.Next(areas[1], areas, AreaDirection.Left));
        Assert.Null(AreaNavigation.Next(areas[2], areas, AreaDirection.Right));
        Assert.Null(AreaNavigation.Next(areas[1], areas, AreaDirection.Up));
    }

    [Fact]
    public void EmptyLibraryRoundTripsWithoutRestoringDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"regions-{Guid.NewGuid():N}.json");
        try
        {
            Assert.Equal(3, AreaLayoutLibrary.Load(path).Layouts.Count);
            new AreaLayoutLibrary().Save(path);
            var loaded = AreaLayoutLibrary.Load(path);
            Assert.Empty(loaded.Layouts);
            Assert.Null(loaded.SelectedName);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void InvalidOrDuplicateLayoutsAreRejected()
    {
        var library = AreaLayoutLibrary.CreateDefault();
        library.Layouts.Add(library.Layouts[0]);
        Assert.Throws<InvalidDataException>(library.Validate);
        library.Layouts.RemoveAt(3);
        library.SelectedName = "missing";
        Assert.Throws<InvalidDataException>(library.Validate);
    }

    [Fact]
    public void NavigationPrefersAlignedAreaAndSupportsVerticalLayouts()
    {
        ScreenRect[] areas = [new(0, 0, 100, 100), new(100, 0, 100, 100), new(100, 100, 100, 100), new(0, 100, 100, 100)];
        Assert.Equal(areas[1], AreaNavigation.Next(areas[0], areas, AreaDirection.Right));
        Assert.Equal(areas[3], AreaNavigation.Next(areas[0], areas, AreaDirection.Down));
        Assert.Equal(areas[0], AreaNavigation.Next(areas[3], areas, AreaDirection.Up));
    }

    [Fact]
    public void NavigationCrossesScreensWithNegativeAndOffsetCoordinates()
    {
        ScreenRect[] areas = [new(-1920, 100, 960, 980), new(-960, 100, 960, 980),
            new(0, 0, 960, 1040), new(960, 0, 960, 1040), new(0, -900, 960, 900)];
        Assert.Equal(areas[2], AreaNavigation.Next(areas[1], areas, AreaDirection.Right));
        Assert.Equal(areas[1], AreaNavigation.Next(areas[2], areas, AreaDirection.Left));
        Assert.Equal(areas[4], AreaNavigation.Next(areas[2], areas, AreaDirection.Up));
        Assert.Null(AreaNavigation.Next(areas[3], areas, AreaDirection.Right));
    }

    [Fact]
    public void CustomLayoutAndSelectionSurviveReload()
    {
        var path = Path.Combine(Path.GetTempPath(), $"regions-{Guid.NewGuid():N}.json");
        try
        {
            var library = new AreaLayoutLibrary { SelectedName = "Eget", Layouts = [new AreaLayout { Name = "Eget", Areas = [new RelativeRegion { X = .1, Y = .2, Width = .3, Height = .4 }] }] };
            library.Save(path);
            var restored = AreaLayoutLibrary.Load(path);
            Assert.Equal("Eget", restored.SelectedName);
            Assert.Equal(.3, Assert.Single(Assert.Single(restored.Layouts).Areas).Width);
        }
        finally { File.Delete(path); }
    }
}
