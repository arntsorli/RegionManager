namespace RegionManager.Core;

/// <summary>A named, editable collection of screen areas.</summary>
public sealed class AreaLayout
{
    public string Name { get; set; } = "";
    public List<RelativeRegion> Areas { get; set; } = [];

    public bool IsValid() => !string.IsNullOrWhiteSpace(Name) && Areas is { Count: > 0 }
        && Areas.All(area => area is not null && area.IsValid());
}

public static class AreaLayouts
{
    /// <summary>Cycle through areas under a point from topmost to bottommost.</summary>
    public static int SelectAt(IReadOnlyList<RelativeRegion> areas, double x, double y, int selected)
    {
        var hits = Enumerable.Range(0, areas.Count).Reverse().Where(i => x >= areas[i].X && x <= areas[i].X + areas[i].Width
            && y >= areas[i].Y && y <= areas[i].Y + areas[i].Height).ToArray();
        if (hits.Length == 0) return -1;
        var previous = Array.IndexOf(hits, selected);
        return hits[(previous + 1) % hits.Length];
    }
    /// <summary>Snap a normalized coordinate to a nearby screen or existing area edge.</summary>
    public static double SnapEdge(double value, IEnumerable<double> edges, double tolerance = .015)
    {
        value = Math.Clamp(value, 0, 1);
        var nearest = value;
        var distance = tolerance;
        foreach (var edge in edges.Prepend(0).Append(1))
        {
            if (!double.IsFinite(edge) || edge < 0 || edge > 1) continue;
            var delta = Math.Abs(value - edge);
            if (delta <= distance) { nearest = edge; distance = delta; }
        }
        return nearest;
    }

    public static RelativeRegion? FromDrag(double x1, double y1, double x2, double y2, IReadOnlyList<RelativeRegion> existing)
    {
        if (!double.IsFinite(x1) || !double.IsFinite(y1) || !double.IsFinite(x2) || !double.IsFinite(y2)) return null;
        var xEdges = existing.SelectMany(a => new[] { a.X, a.X + a.Width }).ToArray();
        var yEdges = existing.SelectMany(a => new[] { a.Y, a.Y + a.Height }).ToArray();
        x1 = SnapEdge(x1, xEdges); x2 = SnapEdge(x2, xEdges);
        y1 = SnapEdge(y1, yEdges); y2 = SnapEdge(y2, yEdges);
        var result = new RelativeRegion { X = Math.Min(x1, x2), Y = Math.Min(y1, y2), Width = Math.Abs(x2 - x1), Height = Math.Abs(y2 - y1) };
        return result.IsValid() ? result : null;
    }
    public static List<AreaLayout> Defaults() =>
    [
        Columns("Ultrawide 25 / 50 / 25", 0.25, 0.5, 0.25),
        Columns("To like deler", 0.5, 0.5),
        Columns("Tre like deler", 1.0 / 3, 1.0 / 3, 1.0 / 3)
    ];

    private static AreaLayout Columns(string name, params double[] widths)
    {
        double x = 0;
        var layout = new AreaLayout { Name = name };
        foreach (var width in widths)
        {
            layout.Areas.Add(new RelativeRegion { X = x, Y = 0, Width = width, Height = 1 });
            x += width;
        }
        return layout;
    }
}

public enum AreaDirection { Left, Right, Up, Down }

public static class AreaNavigation
{
    /// <summary>Find the nearest area in the requested direction. Ties follow layout order.</summary>
    public static ScreenRect? Next(ScreenRect window, IReadOnlyList<ScreenRect> areas, AreaDirection direction)
    {
        var current = RegionSelector.Select(window, areas);
        double originX = (current?.X ?? window.X) + (current?.Width ?? window.Width) / 2.0;
        double originY = (current?.Y ?? window.Y) + (current?.Height ?? window.Height) / 2.0;
        ScreenRect? best = null;
        double bestDistance = double.PositiveInfinity;
        foreach (var area in areas)
        {
            if (current == area || area.Width <= 0 || area.Height <= 0) continue;
            double dx = area.X + area.Width / 2.0 - originX;
            double dy = area.Y + area.Height / 2.0 - originY;
            double forward = direction switch { AreaDirection.Left => -dx, AreaDirection.Right => dx, AreaDirection.Up => -dy, _ => dy };
            if (forward <= 0) continue;
            double lateral = direction is AreaDirection.Left or AreaDirection.Right ? Math.Abs(dy) : Math.Abs(dx);
            double score = forward * forward + 2 * lateral * lateral;
            if (score < bestDistance) { bestDistance = score; best = area; }
        }
        return best;
    }
}
