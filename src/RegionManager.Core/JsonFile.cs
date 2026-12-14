using System.Text.Json;

namespace RegionManager.Core;

public static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    // Write in the destination directory so replacement stays on one volume.
    public static void Save<T>(string path, T value, bool overwrite = true)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
            File.Move(temporary, path, overwrite);
        }
        finally { File.Delete(temporary); }
    }
}
