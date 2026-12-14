using RegionManager.Core;

namespace RegionManager.Tests;

public class SplitLayoutTests
{
    [Theory]
    [InlineData(120, 100, 200, .1)]
    [InlineData(50, 100, 200, .05)]
    [InlineData(400, 100, 200, .95)]
    public void DragRatioUsesParentOffsetAndClampsToUsableRange(double pointer, double start, double extent, double expected)
    {
        Assert.Equal(expected, SplitGeometry.RatioFromPointer(pointer, start, extent)!.Value, 10);
    }

    [Fact]
    public void DragRatioRejectsInvalidGeometry()
    {
        Assert.Null(SplitGeometry.RatioFromPointer(double.NaN, 0, 100));
        Assert.Null(SplitGeometry.RatioFromPointer(10, 0, 0));
        Assert.Null(SplitGeometry.RatioFromPointer(10, double.PositiveInfinity, 100));
    }
    [Fact]
    public void NestedSplitsCoverScreenAndCanBeAdjustedAndRemoved()
    {
        var root = new SplitNode();
        Assert.True(root.Split(root.Id, SplitAxis.Vertical));
        Assert.True(root.SetRatio(root.Id, .25));
        var right = root.Second!;
        Assert.True(right.Split(right.Id, SplitAxis.Vertical));
        Assert.True(right.SetRatio(right.Id, 2.0 / 3));
        var areas = root.Regions();
        Assert.Equal(new ScreenRect(0, 0, 860, 1440), areas[0].Bounds.ToPixels(new ScreenRect(0, 0, 3440, 1440)));
        Assert.Equal(new ScreenRect(860, 0, 1720, 1440), areas[1].Bounds.ToPixels(new ScreenRect(0, 0, 3440, 1440)));
        Assert.Equal(new ScreenRect(2580, 0, 860, 1440), areas[2].Bounds.ToPixels(new ScreenRect(0, 0, 3440, 1440)));
        Assert.True(root.RemoveSplit(right.Id));
        Assert.Equal(2, root.Regions().Count);
    }

    [Fact]
    public void RejectsInvalidRatiosAndDuplicateResolutions()
    {
        var root = new SplitNode(); root.Split(root.Id, SplitAxis.Horizontal);
        Assert.False(root.SetRatio(root.Id, double.NaN));
        Assert.False(root.SetRatio(root.Id, .01));
        var layouts = new ResolutionLayouts { Layouts = [new() { Width = 3440, Height = 1440 }, new() { Width = 3440, Height = 1440 }] };
        Assert.Throws<InvalidDataException>(layouts.Validate);
    }

    [Fact]
    public void LegacyLayoutGetsStableIdentityWithoutChangingRegionIds()
    {
        var regionId = Guid.NewGuid();
        var path = Path.Combine(Path.GetTempPath(), $"legacy-resolution-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { Layouts = new[] { new { Width = 1920, Height = 1080, Root = new { Id = regionId } } } }));
            var layouts = ResolutionLayouts.Load(path);
            var original = Assert.Single(layouts.Layouts);
            Assert.Equal(regionId, original.Id);
            Assert.Equal(regionId, Assert.Single(original.Root.Regions()).Id);
            Assert.True(original.Root.Split(regionId, SplitAxis.Vertical));
            layouts.Save(path);
            var reloaded = ResolutionLayouts.Load(path);
            Assert.Equal(regionId, Assert.Single(reloaded.Layouts).Id);
            Assert.Equal(regionId, reloaded.Find(1920, 1080)!.Root.Regions()[0].Id);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SeveralNamedLayoutsCanShareAResolutionButOnlyOneIsActive()
    {
        var first = new ResolutionLayout { Width = 1920, Height = 1080, Name = "Arbeid" };
        var second = new ResolutionLayout { Width = 1920, Height = 1080, Name = "Spill", IsActive = false };
        var other = new ResolutionLayout { Width = 3440, Height = 1440, Name = "Arbeid" };
        var layouts = new ResolutionLayouts { Layouts = [first, second, other] };
        layouts.Validate();
        Assert.Same(first, layouts.Find(1920, 1080));
        Assert.True(layouts.Activate(second.Id));
        Assert.Same(second, layouts.Find(1920, 1080));
        Assert.Same(other, layouts.Find(3440, 1440));
        Assert.False(layouts.Activate(Guid.NewGuid()));
        Assert.Same(second, layouts.Find(1920, 1080));
        var path = Path.Combine(Path.GetTempPath(), $"layout-alternatives-{Guid.NewGuid():N}.json");
        try
        {
            layouts.Save(path);
            var loaded = ResolutionLayouts.Load(path);
            Assert.Equal(3, loaded.Layouts.Count);
            Assert.Equal(second.Id, loaded.Find(1920, 1080)!.Id);
            Assert.Equal(other.Id, loaded.Find(3440, 1440)!.Id);
        }
        finally { File.Delete(path); }
        first.IsActive = true;
        Assert.Throws<InvalidDataException>(layouts.Validate);
        first.IsActive = false; second.IsActive = false;
        Assert.Throws<InvalidDataException>(layouts.Validate);
    }

    [Fact]
    public void ResolutionMatchingUsesFullResolutionAndAppliesToWorkArea()
    {
        var root = new SplitNode(); root.Split(root.Id, SplitAxis.Vertical); root.SetRatio(root.Id, .25);
        var layouts = new ResolutionLayouts { Layouts = [new() { Width = 3440, Height = 1440, Root = root }] };
        var path = Path.Combine(Path.GetTempPath(), $"resolution-layout-{Guid.NewGuid():N}.json");
        try
        {
            layouts.Save(path);
            var loaded = ResolutionLayouts.Load(path);
            var regions = loaded.RegionsFor(3440, 1440, new ScreenRect(-3440, 40, 3440, 1400));
            Assert.NotNull(regions);
            Assert.Equal(new ScreenRect(-3440, 40, 860, 1400), regions[0]);
            Assert.Null(loaded.RegionsFor(3440, 1400, new ScreenRect(0, 0, 3440, 1400)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MixedNestedSplitsRoundTripAndTileAnOffsetWorkArea()
    {
        var root = new SplitNode();
        root.Split(root.Id, SplitAxis.Vertical);
        root.SetRatio(root.Id, .37);
        var left = root.First!;
        left.Split(left.Id, SplitAxis.Horizontal);
        left.SetRatio(left.Id, .63);
        var right = root.Second!;
        right.Split(right.Id, SplitAxis.Horizontal);
        right.SetRatio(right.Id, .29);
        var ids = root.Regions().Select(region => region.Id).ToArray();
        var layouts = new ResolutionLayouts { Layouts = [new() { Width = 1920, Height = 1080, Root = root }] };
        var path = Path.Combine(Path.GetTempPath(), $"resolution-layout-{Guid.NewGuid():N}.json");
        try
        {
            layouts.Save(path);
            var loaded = ResolutionLayouts.Load(path);
            Assert.Equal(ids, loaded.Find(1920, 1080)!.Root.Regions().Select(region => region.Id));
            var work = new ScreenRect(-153, 40, 153, 101);
            var areas = loaded.RegionsFor(1920, 1080, work)!;
            Assert.Equal(4, areas.Count);
            Assert.All(areas, area => Assert.Equal((long)area.Width * area.Height, area.IntersectionArea(work)));
            Assert.Equal((long)work.Width * work.Height, areas.Sum(area => (long)area.Width * area.Height));
            for (int i = 0; i < areas.Count; i++)
                for (int j = i + 1; j < areas.Count; j++)
                    Assert.Equal(0, areas[i].IntersectionArea(areas[j]));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void NestedSplitUsesSameRoundedBoundaryForAllAdjacentRegions()
    {
        var root = new SplitNode();
        root.Split(root.Id, SplitAxis.Vertical);
        root.SetRatio(root.Id, .625);
        var right = root.Second!;
        right.Split(right.Id, SplitAxis.Vertical);
        right.SetRatio(right.Id, .85);
        var middle = right.First!;
        middle.Split(middle.Id, SplitAxis.Vertical);
        var regions = root.PixelRegions(new ScreenRect(0, 0, 3440, 100)).Select(x => x.Bounds).ToArray();
        for (int i = 1; i < regions.Length; i++)
            Assert.Equal(regions[i - 1].X + regions[i - 1].Width, regions[i].X);
        Assert.Equal(3440, regions.Sum(region => region.Width));
    }

    [Fact]
    public void VariedLayoutsTileWorkAreaAndResolveAssignmentsToTheSameBounds()
    {
        var random = new Random(56321);
        for (int run = 0; run < 100; run++)
        {
            var root = new SplitNode();
            var leaves = new List<SplitNode> { root };
            for (int split = 0; split < 8; split++)
            {
                var chosen = leaves[random.Next(leaves.Count)];
                leaves.Remove(chosen);
                Assert.True(root.Split(chosen.Id, random.Next(2) == 0 ? SplitAxis.Horizontal : SplitAxis.Vertical));
                Assert.True(root.SetRatio(chosen.Id, random.Next(5, 96) / 100.0));
                leaves.Add(chosen.First!);
                leaves.Add(chosen.Second!);
            }
            var work = new ScreenRect(-random.Next(2000), random.Next(100), random.Next(100, 5000), random.Next(100, 2500));
            var layouts = new ResolutionLayouts { Layouts = [new() { Width = 5120, Height = 1440, Root = root }] };
            var regions = root.PixelRegions(work);
            Assert.Equal((long)work.Width * work.Height, regions.Sum(region => (long)region.Bounds.Width * region.Bounds.Height));
            for (int i = 0; i < regions.Count; i++)
            {
                var current = regions[i];
                var assignment = new RegionAssignment { Application = "app", WindowClass = "main", Width = 5120, Height = 1440, RegionId = current.Id };
                var expected = current.Bounds.Width > 0 && current.Bounds.Height > 0 ? current.Bounds : (ScreenRect?)null;
                Assert.Equal(expected, RegionAssignments.Resolve(assignment, layouts, work));
                Assert.Equal((long)current.Bounds.Width * current.Bounds.Height, current.Bounds.IntersectionArea(work));
                for (int j = i + 1; j < regions.Count; j++)
                    Assert.Equal(0, current.Bounds.IntersectionArea(regions[j].Bounds));
            }
        }
    }
}
