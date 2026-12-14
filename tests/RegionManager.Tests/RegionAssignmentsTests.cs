using RegionManager.Core;

namespace RegionManager.Tests;

public class RegionAssignmentsTests
{
    [Fact]
    public void RestoreDoesNotProduceAnEmptyWindowWhenRegionRoundsToZeroPixels()
    {
        var root = new SplitNode();
        root.Split(root.Id, SplitAxis.Vertical);
        root.SetRatio(root.Id, .05);
        var layout = new ResolutionLayout { Width = 100, Height = 100, Root = root };
        var layouts = new ResolutionLayouts { Layouts = [layout] };
        var assignment = new RegionAssignment { Application = "app", WindowClass = "main", Width = 100, Height = 100, RegionId = root.First!.Id };
        Assert.Null(RegionAssignments.Resolve(assignment, layouts, new ScreenRect(0, 0, 5, 100)));
        Assert.Null(RegionAssignments.Resolve(assignment, layouts, new ScreenRect(0, 0, 0, 100)));
        Assert.Equal(new ScreenRect(0, 0, 5, 100), RegionAssignments.Resolve(assignment, layouts, new ScreenRect(0, 0, 100, 100)));
    }

    [Fact]
    public void StableRegionReferenceFollowsAdjustedSplitAndRejectsRemovedRegion()
    {
        var root = new SplitNode(); root.Split(root.Id, SplitAxis.Vertical);
        var region = root.Second!.Id;
        var layouts = new ResolutionLayouts { Layouts = [new() { Width = 3440, Height = 1440, Root = root }] };
        var assignment = new RegionAssignment { Application = "app", WindowClass = "main", Width = 3440, Height = 1440, RegionId = region };
        var work = new ScreenRect(-3440, 0, 3440, 1400);
        Assert.Equal(new ScreenRect(-1720, 0, 1720, 1400), RegionAssignments.Resolve(assignment, layouts, work));
        root.SetRatio(root.Id, .25);
        Assert.Equal(new ScreenRect(-2580, 0, 2580, 1400), RegionAssignments.Resolve(assignment, layouts, work));
        root.RemoveSplit(root.Id);
        Assert.Null(RegionAssignments.Resolve(assignment, layouts, work));
    }

    [Fact]
    public void SplittingKeepsOriginalReferenceForFirstChild()
    {
        var root = new SplitNode(); var original = root.Id;
        Assert.True(root.Split(original, SplitAxis.Vertical));
        Assert.Equal(original, root.First!.Id);
        Assert.NotEqual(original, root.Id);
        Assert.True(root.RemoveSplit(root.Id));
        Assert.Equal(original, root.Id);
        root.Validate();
    }

    [Fact]
    public void SameApplicationCanHaveSeparateAssignmentsPerResolution()
    {
        var entries = new RegionAssignments { Entries = [
            new() { Application = "App", WindowClass = "Main", Width = 3440, Height = 1440, RegionId = Guid.NewGuid() },
            new() { Application = "App", WindowClass = "Main", Width = 1920, Height = 1080, RegionId = Guid.NewGuid() }
        ] };
        entries.Validate();
        Assert.Same(entries.Entries[0], entries.Find("app", "MAIN", 3440, 1440));
        entries.Entries.Add(entries.Entries[0]);
        Assert.Throws<InvalidDataException>(entries.Validate);
    }

    [Fact]
    public void AssignmentsFollowActiveLayoutAndLegacyEntriesStayWithTheirOriginalRegion()
    {
        var first = new ResolutionLayout { Width = 1920, Height = 1080, Name = "Arbeid" };
        first.Root.Split(first.Root.Id, SplitAxis.Vertical);
        var second = new ResolutionLayout { Width = 1920, Height = 1080, Name = "Spill", IsActive = false };
        second.Root.Split(second.Root.Id, SplitAxis.Horizontal);
        var layouts = new ResolutionLayouts { Layouts = [first, second] };
        layouts.Validate();
        var legacy = new RegionAssignment { Application = "app", WindowClass = "main", Width = 1920, Height = 1080, RegionId = first.Root.Second!.Id };
        var other = new RegionAssignment { Application = "app", WindowClass = "main", Width = 1920, Height = 1080, LayoutId = second.Id, RegionId = second.Root.Second!.Id };
        var assignments = new RegionAssignments { Entries = [legacy, other] };
        assignments.Validate();
        var path = Path.Combine(Path.GetTempPath(), $"layout-assignments-{Guid.NewGuid():N}.json");
        try
        {
            assignments.Save(path);
            assignments = RegionAssignments.Load(path);
            legacy = assignments.Entries[0];
            Assert.Equal(Guid.Empty, legacy.LayoutId);
            Assert.Equal(second.Id, assignments.Entries[1].LayoutId);
        }
        finally { File.Delete(path); }
        RegionScreen[] screens = [new("A", 1920, 1080, new ScreenRect(0, 0, 1920, 1040))];
        var window = new ScreenRect(0, 0, 100, 100);
        Assert.Same(first, RegionAssignments.LayoutFor(legacy, layouts));
        Assert.Equal(new ScreenRect(960, 0, 960, 1040), RegionRestorePlanner.Plan("app", "main", "A", window, screens, layouts, assignments).Bounds);
        Assert.True(layouts.Activate(second.Id));
        Assert.Equal(new ScreenRect(0, 520, 1920, 520), RegionRestorePlanner.Plan("app", "main", "A", window, screens, layouts, assignments).Bounds);
        Assert.True(layouts.Activate(first.Id));
        Assert.Equal(new ScreenRect(960, 0, 960, 1040), RegionRestorePlanner.Plan("app", "main", "A", window, screens, layouts, assignments).Bounds);
        first.Root.RemoveSplit(first.Root.Id);
        var orphaned = new RegionAssignments { Entries = [legacy] };
        Assert.Null(RegionRestorePlanner.Plan("app", "main", "A", window, screens, layouts, orphaned).Bounds);
    }

    [Fact]
    public void PlannerPrefersCurrentScreenAndAvoidsAmbiguousOrRemovedRegions()
    {
        var root = new SplitNode(); root.Split(root.Id, SplitAxis.Vertical);
        var layouts = new ResolutionLayouts { Layouts = [new() { Width = 1920, Height = 1080, Root = root }] };
        var assignments = new RegionAssignments { Entries = [new() { Application = "app", WindowClass = "main", Width = 1920, Height = 1080, RegionId = root.Second!.Id }] };
        RegionScreen[] screens = [new("A", 1920, 1080, new ScreenRect(0, 0, 1920, 1040)), new("B", 1920, 1080, new ScreenRect(-1920, 0, 1920, 1040))];
        var chosen = RegionRestorePlanner.Plan("app", "main", "B", new ScreenRect(-1000, 0, 500, 500), screens, layouts, assignments);
        Assert.Equal("B", chosen.Device);
        Assert.Equal(new ScreenRect(-960, 0, 960, 1040), chosen.Bounds);
        Assert.Null(RegionRestorePlanner.Plan("app", "main", "other", new ScreenRect(0, 0, 500, 500), screens, layouts, assignments).Bounds);
        root.RemoveSplit(root.Id);
        Assert.Null(RegionRestorePlanner.Plan("app", "main", "B", new ScreenRect(-1000, 0, 500, 500), screens, layouts, assignments).Bounds);
    }

    [Fact]
    public void PlannerAssignsNewWindowByOverlapOnlyForConfiguredResolution()
    {
        var root = new SplitNode(); root.Split(root.Id, SplitAxis.Vertical);
        var layouts = new ResolutionLayouts { Layouts = [new() { Width = 1920, Height = 1080, Root = root }] };
        RegionScreen[] screens = [new("A", 1920, 1080, new ScreenRect(0, 0, 1920, 1040))];
        var result = RegionRestorePlanner.Plan("new", "main", "A", new ScreenRect(1200, 20, 400, 400), screens, layouts, new());
        Assert.True(result.IsNewAssignment);
        Assert.Equal(new ScreenRect(960, 0, 960, 1040), result.Bounds);
        Assert.False(RegionRestorePlanner.Plan("new", "main", "A", new ScreenRect(0, 0, 100, 100), screens, new(), new()).Managed);
    }

    [Fact]
    public void ReconnectedResolutionTakesPrecedenceOverCurrentScreenWhenUnambiguous()
    {
        var first = new SplitNode(); first.Split(first.Id, SplitAxis.Vertical);
        var second = new SplitNode(); second.Split(second.Id, SplitAxis.Horizontal);
        var layouts = new ResolutionLayouts { Layouts = [new() { Width = 1920, Height = 1080, Root = first }, new() { Width = 3440, Height = 1440, Root = second }] };
        var assignments = new RegionAssignments { Entries = [
            new() { Application = "app", WindowClass = "main", Width = 1920, Height = 1080, RegionId = first.First!.Id },
            new() { Application = "app", WindowClass = "main", Width = 3440, Height = 1440, RegionId = second.Second!.Id }
        ] };
        RegionScreen[] screens = [new("A", 1920, 1080, new ScreenRect(0, 0, 1920, 1040)), new("B", 3440, 1440, new ScreenRect(-3440, 0, 3440, 1400))];
        var bounds = new ScreenRect(10, 10, 400, 400);
        Assert.Equal("A", RegionRestorePlanner.Plan("app", "main", "A", bounds, screens, layouts, assignments).Device);
        var reconnected = RegionRestorePlanner.Plan("app", "main", "A", bounds, screens, layouts, assignments, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "B" });
        Assert.Equal("B", reconnected.Device);
        Assert.Equal(new ScreenRect(-3440, 700, 3440, 700), reconnected.Bounds);
        RegionScreen[] ambiguous = [.. screens, new("C", 3440, 1440, new ScreenRect(1920, 0, 3440, 1400))];
        Assert.Equal("A", RegionRestorePlanner.Plan("app", "main", "A", bounds, ambiguous, layouts, assignments, new HashSet<string> { "B", "C" }).Device);
        Assert.Equal("A", RegionRestorePlanner.Plan("app", "main", "A", bounds, ambiguous, layouts, assignments, new HashSet<string> { "B" }).Device);
        RegionScreen[] sameResolution = [screens[0], new("D", 1920, 1080, new ScreenRect(-1920, 0, 1920, 1040))];
        Assert.Equal("A", RegionRestorePlanner.Plan("app", "main", "A", bounds, sameResolution, layouts, assignments, new HashSet<string> { "D" }).Device);
    }
}
