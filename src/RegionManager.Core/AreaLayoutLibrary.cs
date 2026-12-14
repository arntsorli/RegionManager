using System.Text.Json;

namespace RegionManager.Core;

/// <summary>Persistent user-owned layouts; an empty collection is a valid choice.</summary>
public sealed class AreaLayoutLibrary
{
    public List<AreaLayout> Layouts { get; set; } = [];
    public string? SelectedName { get; set; }

    public static AreaLayoutLibrary CreateDefault() => new()
    {
        Layouts = AreaLayouts.Defaults(),
        SelectedName = null
    };

    public void Validate()
    {
        if (Layouts is null || Layouts.Any(layout => layout is null || !layout.IsValid()))
            throw new InvalidDataException("Every layout must have a name and at least one valid area.");
        if (Layouts.Select(layout => layout.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Layouts.Count)
            throw new InvalidDataException("Layout names must be unique.");
        if (SelectedName is not null && !Layouts.Any(layout => string.Equals(layout.Name, SelectedName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The selected layout does not exist.");
    }

    public static AreaLayoutLibrary Load(string path)
    {
        if (!File.Exists(path)) return CreateDefault();
        var library = JsonSerializer.Deserialize<AreaLayoutLibrary>(File.ReadAllText(path))
            ?? throw new InvalidDataException("The layout library is empty.");
        library.Validate();
        return library;
    }

    public void Save(string path)
    {
        Validate();
        JsonFile.Save(path, this);
    }
}
