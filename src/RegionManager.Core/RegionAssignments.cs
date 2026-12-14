using System.Text.Json;

namespace RegionManager.Core;

/// <summary>A window's last region in a layout for a specific physical resolution.</summary>
public sealed class RegionAssignment
{
    public string Application { get; set; } = "";
    public string WindowClass { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    // Empty for entries written before layouts had separate identities.
    public Guid LayoutId { get; set; }
    public Guid RegionId { get; set; }

    public bool IsValid() => !string.IsNullOrWhiteSpace(Application) && !string.IsNullOrWhiteSpace(WindowClass)
        && Width > 0 && Height > 0 && RegionId != Guid.Empty;
}

public sealed class RegionAssignments
{
    public List<RegionAssignment> Entries { get; set; } = [];
    public void Validate()
    {
        if (Entries is null || Entries.Any(x => x is null || !x.IsValid())) throw new InvalidDataException("Invalid region assignment.");
        var keys = new HashSet<(string, string, int, int, Guid)>();
        foreach (var entry in Entries)
            if (!keys.Add((entry.Application.ToUpperInvariant(), entry.WindowClass.ToUpperInvariant(), entry.Width, entry.Height, entry.LayoutId)))
                throw new InvalidDataException("Duplicate region assignment.");
    }
    public static RegionAssignments Load(string path)
    {
        if (!File.Exists(path)) return new();
        var result = JsonSerializer.Deserialize<RegionAssignments>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty assignments.");
        result.Validate(); return result;
    }
    public void Save(string path)
    {
        Validate();
        JsonFile.Save(path, this);
    }
    public RegionAssignment? Find(string application, string windowClass, int width, int height) =>
        Entries.FirstOrDefault(x => x.Width == width && x.Height == height
            && string.Equals(x.Application, application, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.WindowClass, windowClass, StringComparison.OrdinalIgnoreCase));

    public static ResolutionLayout? LayoutFor(RegionAssignment assignment, ResolutionLayouts layouts)
    {
        var choices = layouts.Layouts.Where(x => x.Width == assignment.Width && x.Height == assignment.Height).ToArray();
        if (assignment.LayoutId != Guid.Empty) return choices.SingleOrDefault(x => x.StableId == assignment.LayoutId);
        if (choices.Length == 1) return choices[0];
        var matching = choices.Where(x => x.Root.Regions().Any(region => region.Id == assignment.RegionId)).ToArray();
        return matching.Length == 1 ? matching[0] : null;
    }

    public RegionAssignment? FindForLayout(string application, string windowClass, ResolutionLayout layout, ResolutionLayouts layouts)
    {
        var matching = Entries.Where(x => x.Width == layout.Width && x.Height == layout.Height
            && string.Equals(x.Application, application, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.WindowClass, windowClass, StringComparison.OrdinalIgnoreCase)).ToArray();
        return matching.FirstOrDefault(x => x.LayoutId == layout.StableId)
            ?? matching.FirstOrDefault(x => x.LayoutId == Guid.Empty && LayoutFor(x, layouts)?.StableId == layout.StableId);
    }

    public static ScreenRect? Resolve(RegionAssignment assignment, ResolutionLayouts layouts, ScreenRect workArea)
    {
        var layout = LayoutFor(assignment, layouts);
        if (layout is null || workArea.Width <= 0 || workArea.Height <= 0) return null;
        foreach (var region in layout.Root.PixelRegions(workArea))
            if (region.Id == assignment.RegionId)
            {
                var bounds = region.Bounds;
                return bounds.Width > 0 && bounds.Height > 0 ? bounds : null;
            }
        return null;
    }
}

public sealed record RegionScreen(string Device, int Width, int Height, ScreenRect WorkArea);
public sealed record RegionRestorePlan(bool Managed, string? Device, ScreenRect? Bounds, bool IsNewAssignment);

public static class RegionRestorePlanner
{
    public static RegionRestorePlan Plan(string application, string windowClass, string? currentDevice, ScreenRect currentBounds,
        IReadOnlyList<RegionScreen> screens, ResolutionLayouts layouts, RegionAssignments assignments,
        IReadOnlySet<string>? newlyConnectedDevices = null)
    {
        var candidates = screens.Select(screen => (Screen: screen, Layout: layouts.Find(screen.Width, screen.Height)))
            .Where(x => x.Layout is not null)
            .Select(x => (x.Screen, Assignment: assignments.FindForLayout(application, windowClass, x.Layout!, layouts)))
            .Where(x => x.Assignment is not null).ToArray();
        if (candidates.Length > 0)
        {
            var currentScreen = screens.FirstOrDefault(x => string.Equals(x.Device, currentDevice, StringComparison.OrdinalIgnoreCase));
            // Prefer a single newly connected resolution with a saved assignment. Screens
            // of the same resolution remain ambiguous, so retain the current-screen rule.
            var reconnected = candidates.Where(x => newlyConnectedDevices?.Contains(x.Screen.Device) == true
                && (currentScreen is null || x.Screen.Width != currentScreen.Width || x.Screen.Height != currentScreen.Height)
                && screens.Count(s => s.Width == x.Screen.Width && s.Height == x.Screen.Height) == 1).ToArray();
            if (reconnected.Length == 1)
                return new(true, reconnected[0].Screen.Device, RegionAssignments.Resolve(reconnected[0].Assignment!, layouts, reconnected[0].Screen.WorkArea), false);
            var preferred = candidates.Where(x => string.Equals(x.Screen.Device, currentDevice, StringComparison.OrdinalIgnoreCase)).ToArray();
            var choice = preferred.Length == 1 ? preferred[0] : candidates.Length == 1 ? candidates[0] : default;
            if (choice.Assignment is null) return new(true, null, null, false);
            return new(true, choice.Screen.Device, RegionAssignments.Resolve(choice.Assignment, layouts, choice.Screen.WorkArea), false);
        }
        var current = screens.FirstOrDefault(x => string.Equals(x.Device, currentDevice, StringComparison.OrdinalIgnoreCase));
        if (current is null) return new(false, null, null, false);
        if (assignments.Entries.Any(x => x.LayoutId == Guid.Empty && x.Width == current.Width && x.Height == current.Height
            && string.Equals(x.Application, application, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.WindowClass, windowClass, StringComparison.OrdinalIgnoreCase) && RegionAssignments.LayoutFor(x, layouts) is null))
            return new(true, null, null, false);
        var regions = layouts.RegionsFor(current.Width, current.Height, current.WorkArea);
        if (regions is null) return new(false, null, null, false);
        return new(true, current.Device, RegionSelector.Select(currentBounds, regions), true);
    }
}
