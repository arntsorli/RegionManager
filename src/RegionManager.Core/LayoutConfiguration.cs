using System.Text.Json;

namespace RegionManager.Core;

public sealed class LayoutConfiguration
{
    public List<MonitorLayout> Monitors { get; set; } = [];

    public static LayoutConfiguration Load(string path)
    {
        var config = JsonSerializer.Deserialize<LayoutConfiguration>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        }) ?? throw new InvalidDataException("The configuration is empty.");
        config.Validate();
        return config;
    }

    public void Validate()
    {
        if (Monitors is null || Monitors.Count == 0)
            throw new InvalidDataException("At least one monitor layout is required.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var monitor in Monitors)
        {
            if (monitor is null || string.IsNullOrWhiteSpace(monitor.Device) || !names.Add(monitor.Device))
                throw new InvalidDataException("Monitor device names must be present and unique.");
            if (monitor.Regions is null || monitor.Regions.Count == 0)
                throw new InvalidDataException($"Monitor {monitor.Device} must contain at least one region.");
            foreach (var region in monitor.Regions)
                if (region is null || !region.IsValid())
                    throw new InvalidDataException($"Monitor {monitor.Device} has an invalid region; coordinates must be between 0 and 1 and stay within the work area.");
        }
    }

    public IReadOnlyList<RelativeRegion> AreasFor(string device) =>
        (Monitors.FirstOrDefault(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase))
            ?? Monitors.FirstOrDefault(m => m.Device == "*"))?.Regions ?? [];

    public IReadOnlyList<ScreenRect> RegionsFor(string device, ScreenRect workArea)
    {
        return AreasFor(device).Select(r => r.ToPixels(workArea)).Where(r => r.Width > 0 && r.Height > 0).ToArray();
    }
}

public sealed class MonitorLayout
{
    public string Device { get; set; } = "";
    public List<RelativeRegion> Regions { get; set; } = [];
}

public sealed class RelativeRegion
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    public bool IsValid() => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height)
        && X >= 0 && Y >= 0 && Width > 0 && Height > 0 && X + Width <= 1.000000001 && Y + Height <= 1.000000001;

    public ScreenRect ToPixels(ScreenRect area)
    {
        int left = area.X + (int)Math.Round(X * area.Width);
        int top = area.Y + (int)Math.Round(Y * area.Height);
        int right = area.X + (int)Math.Round((X + Width) * area.Width);
        int bottom = area.Y + (int)Math.Round((Y + Height) * area.Height);
        return new ScreenRect(left, top, right - left, bottom - top);
    }
}

public static class RegionSelector
{
    public static bool IsMoveWithoutResize(ScreenRect start, ScreenRect end) =>
        start.Width == end.Width && start.Height == end.Height && start != end;

    public static ScreenRect? SelectAtPoint(int x, int y, IReadOnlyList<ScreenRect> regions)
    {
        foreach (var region in regions)
            if (x >= region.X && y >= region.Y && (long)x < (long)region.X + region.Width && (long)y < (long)region.Y + region.Height)
                return region;
        return null;
    }

    public static ScreenRect? Select(ScreenRect window, IReadOnlyList<ScreenRect> regions)
    {
        ScreenRect? best = null;
        long max = 0;
        foreach (var region in regions)
        {
            var overlap = region.IntersectionArea(window);
            if (overlap > max) { max = overlap; best = region; }
        }
        return best;
    }
}
