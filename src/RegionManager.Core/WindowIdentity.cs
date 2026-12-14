using System.Text.RegularExpressions;

namespace RegionManager.Core;

public static class WindowIdentity
{
    /// <summary>Prefer a window-specific ID when it does not displace existing process-based history.</summary>
    public static string? SelectApplicationId(string? processId, string? windowId, bool hasProcessHistory, bool hasWindowHistory)
    {
        if (string.IsNullOrWhiteSpace(windowId)) return processId;
        if (hasWindowHistory || !hasProcessHistory || string.IsNullOrWhiteSpace(processId)) return "app:" + windowId;
        return processId;
    }

    // Preserve the installation path and executable name, but ignore common version-only folders.
    public static string NormalizeExecutablePath(string path) => string.Join('\\', path.Split('\\')
        .Where(part => !Regex.IsMatch(part, @"^(?:app-)?v?\d+(?:\.\d+){1,5}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
}
