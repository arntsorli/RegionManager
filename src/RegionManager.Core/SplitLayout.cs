using System.Text.Json;
using System.Text.Json.Serialization;

namespace RegionManager.Core;

public enum SplitAxis { Horizontal, Vertical }

public static class SplitGeometry
{
    public static double? RatioFromPointer(double pointer, double start, double extent)
    {
        if (!double.IsFinite(pointer) || !double.IsFinite(start) || !double.IsFinite(extent) || extent <= 0)
            return null;
        var ratio = (pointer - start) / extent;
        return double.IsFinite(ratio) ? Math.Clamp(ratio, .05, .95) : null;
    }
}

/// <summary>A binary partition of a screen. Leaves are stable region identifiers.</summary>
public sealed class SplitNode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public SplitAxis? Axis { get; set; }
    public double Ratio { get; set; } = 0.5;
    public SplitNode? First { get; set; }
    public SplitNode? Second { get; set; }
    public SplitNode Copy() => new()
    {
        Id = Id, Axis = Axis, Ratio = Ratio, First = First?.Copy(), Second = Second?.Copy()
    };

    public bool IsLeaf => Axis is null;

    public void Validate()
    {
        var ids = new HashSet<Guid>();
        Validate(ids);
    }

    private void Validate(HashSet<Guid> ids)
    {
        if (Id == Guid.Empty || !ids.Add(Id)) throw new InvalidDataException("Every node must have a unique identifier.");
        if (IsLeaf)
        {
            if (First is not null || Second is not null) throw new InvalidDataException("A region cannot contain children.");
            return;
        }
        if (!Enum.IsDefined(Axis!.Value) || First is null || Second is null || !double.IsFinite(Ratio) || Ratio < 0.05 || Ratio > 0.95)
            throw new InvalidDataException("Invalid split.");
        First.Validate(ids); Second.Validate(ids);
    }

    public bool Split(Guid id, SplitAxis axis)
    {
        if (!Enum.IsDefined(axis)) return false;
        if (Id == id && IsLeaf)
        {
            var originalRegionId = Id;
            Id = Guid.NewGuid(); Axis = axis; Ratio = 0.5;
            First = new SplitNode { Id = originalRegionId }; Second = new SplitNode(); return true;
        }
        return First?.Split(id, axis) == true || Second?.Split(id, axis) == true;
    }

    public bool SetRatio(Guid id, double ratio)
    {
        if (!double.IsFinite(ratio) || ratio < 0.05 || ratio > 0.95) return false;
        if (Id == id && !IsLeaf) { Ratio = ratio; return true; }
        return First?.SetRatio(id, ratio) == true || Second?.SetRatio(id, ratio) == true;
    }

    /// <summary>Remove a split and its descendants, turning that field into one region.</summary>
    public bool RemoveSplit(Guid id)
    {
        if (Id == id && !IsLeaf)
        {
            Id = First!.FirstLeafId(); Axis = null; First = null; Second = null; Ratio = 0.5; return true;
        }
        return First?.RemoveSplit(id) == true || Second?.RemoveSplit(id) == true;
    }

    private Guid FirstLeafId() => IsLeaf ? Id : First!.FirstLeafId();

    public IReadOnlyList<(Guid Id, RelativeRegion Bounds)> Regions() =>
        MapRegions((left, top, right, bottom) => new RelativeRegion
        {
            X = left, Y = top, Width = right - left, Height = bottom - top
        });

    /// <summary>Round shared edges directly so adjacent regions meet at the same pixel.</summary>
    public IReadOnlyList<(Guid Id, ScreenRect Bounds)> PixelRegions(ScreenRect work) =>
        MapRegions((left, top, right, bottom) =>
        {
            int x1 = (int)Math.Round(left * work.Width);
            int y1 = (int)Math.Round(top * work.Height);
            int x2 = (int)Math.Round(right * work.Width);
            int y2 = (int)Math.Round(bottom * work.Height);
            return new ScreenRect(work.X + x1, work.Y + y1, x2 - x1, y2 - y1);
        });

    private IReadOnlyList<(Guid Id, T Bounds)> MapRegions<T>(Func<double, double, double, double, T> project)
    {
        Validate();
        var result = new List<(Guid, T)>();
        Visit(this, 0, 0, 1, 1);
        return result;

        void Visit(SplitNode node, double left, double top, double right, double bottom)
        {
            if (node.IsLeaf)
                result.Add((node.Id, project(left, top, right, bottom)));
            else if (node.Axis == SplitAxis.Vertical)
            {
                double boundary = left + (right - left) * node.Ratio;
                Visit(node.First!, left, top, boundary, bottom);
                Visit(node.Second!, boundary, top, right, bottom);
            }
            else
            {
                double boundary = top + (bottom - top) * node.Ratio;
                Visit(node.First!, left, top, right, boundary);
                Visit(node.Second!, left, boundary, right, bottom);
            }
        }
    }
}

public sealed class ResolutionLayout
{
    // Older files did not have layout IDs. Their root ID provides a stable migration key.
    public Guid Id { get; set; }
    [JsonIgnore] public Guid StableId => Id == Guid.Empty ? Root.Id : Id;
    public string Name { get; set; } = "Oppsett";
    public bool IsActive { get; set; } = true;
    public int Width { get; set; }
    public int Height { get; set; }
    public SplitNode Root { get; set; } = new();

    public ResolutionLayout Copy() => new()
    {
        Id = StableId, Name = Name, Width = Width, Height = Height, IsActive = IsActive, Root = Root.Copy()
    };

    // Only copy a fallback when it tiles the work area in full-height columns.
    // Overlapping or freehand areas stay in the original library.
    public static ResolutionLayout CreateDraft(int width, int height, IReadOnlyList<RelativeRegion> areas)
    {
        var draft = new ResolutionLayout { Width = width, Height = height };
        var root = new SplitNode();
        var next = root;
        double left = 0;
        for (int i = 0; i < areas.Count; i++)
        {
            var area = areas[i];
            if (!area.IsValid() || area.Y != 0 || area.Height != 1 || Math.Abs(area.X - left) > 1e-9)
                return draft;
            if (i < areas.Count - 1)
            {
                double ratio = area.Width / (1 - left);
                if (!next.Split(next.Id, SplitAxis.Vertical) || !next.SetRatio(next.Id, ratio)) return draft;
                next = next.Second!;
            }
            left += area.Width;
        }
        if (Math.Abs(left - 1) < 1e-9) draft.Root = root;
        return draft;
    }

    public void Validate()
    {
        if (Width <= 0 || Height <= 0 || Root is null) throw new InvalidDataException("Resolution and root are required.");
        Root.Validate();
        if (Id == Guid.Empty) Id = Root.Id;
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidDataException("A layout name is required.");
    }
}

public sealed class ResolutionLayouts
{
    public List<ResolutionLayout> Layouts { get; set; } = [];
    public static ResolutionLayouts Load(string path)
    {
        if (!File.Exists(path)) return new();
        var result = JsonSerializer.Deserialize<ResolutionLayouts>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Resolution layouts are empty.");
        result.Validate();
        return result;
    }

    // Build a separate candidate so a rejected edit or failed write leaves the active layout intact.
    public ResolutionLayouts WithActive(ResolutionLayout draft, string name)
    {
        var saved = draft.Copy();
        saved.Name = name.Trim();
        saved.IsActive = true;
        var updated = new ResolutionLayouts();
        foreach (var layout in Layouts)
        {
            if (layout.StableId == saved.Id) continue;
            var copy = layout.Copy();
            if (copy.Width == saved.Width && copy.Height == saved.Height) copy.IsActive = false;
            updated.Layouts.Add(copy);
        }
        updated.Layouts.Add(saved);
        updated.Validate();
        return updated;
    }

    public ResolutionLayouts Without(Guid id)
    {
        var removed = FindById(id) ?? throw new InvalidDataException("Unknown layout.");
        var updated = new ResolutionLayouts { Layouts = Layouts.Where(x => x != removed).Select(x => x.Copy()).ToList() };
        if (removed.IsActive)
        {
            var replacement = updated.Layouts.LastOrDefault(x => x.Width == removed.Width && x.Height == removed.Height);
            if (replacement is not null) replacement.IsActive = true;
        }
        updated.Validate();
        return updated;
    }

    public void Save(string path)
    {
        Validate();
        JsonFile.Save(path, this);
    }
    public void Validate()
    {
        if (Layouts is null) throw new InvalidDataException("Layouts are required.");
        var ids = new HashSet<Guid>();
        var names = new HashSet<(int, int, string)>();
        foreach (var layout in Layouts)
        {
            if (layout is null) throw new InvalidDataException("Invalid layout.");
            layout.Validate();
            if (!ids.Add(layout.Id)) throw new InvalidDataException("Layout identifiers must be unique.");
            if (!names.Add((layout.Width, layout.Height, layout.Name.Trim().ToUpperInvariant()))) throw new InvalidDataException("Layout names must be unique per resolution.");
        }
        if (Layouts.GroupBy(layout => (layout.Width, layout.Height)).Any(group => group.Count(layout => layout.IsActive) != 1))
            throw new InvalidDataException("Exactly one layout per resolution must be active.");
    }
    public ResolutionLayout? Find(int width, int height) => Layouts.FirstOrDefault(x => x.Width == width && x.Height == height && x.IsActive);
    public ResolutionLayout? FindById(Guid id) => Layouts.FirstOrDefault(x => x.StableId == id);
    public bool Activate(Guid id)
    {
        Validate();
        var selected = FindById(id);
        if (selected is null) return false;
        foreach (var layout in Layouts.Where(x => x.Width == selected.Width && x.Height == selected.Height))
            layout.IsActive = layout.Id == id;
        return true;
    }

    public IReadOnlyList<ScreenRect>? RegionsFor(int width, int height, ScreenRect workArea)
    {
        var layout = Find(width, height);
        return layout?.Root.PixelRegions(workArea).Select(region => region.Bounds)
            .Where(region => region.Width > 0 && region.Height > 0).ToArray();
    }
}
