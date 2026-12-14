using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using RegionManager.Core;
using static RegionManager.App.NativeMethods;

namespace RegionManager.App;

// All methods and timer callbacks run on the window manager's dispatcher thread.
internal sealed class WindowMemory : IDisposable
{
    private readonly string path;
    private readonly string regionPath;
    private readonly Action<string> log;
    private readonly Func<bool> enabled;
    private readonly Func<ResolutionLayouts> resolutionLayouts;
    private readonly Func<IntPtr, bool>? includeWindow;
    private readonly DispatcherTimer timer;
    internal WindowPositioner Positioner { get; }
    internal Func<IntPtr, bool>? IsMoving { get; init; }
    private readonly record struct Observation(uint Pid, (string App, string Class)? Identity, DateTimeOffset Since, bool Attempted);
    private readonly Dictionary<IntPtr, Observation> observed = [];
    private readonly HashSet<string> recentlyConnectedDevices = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset connectedPreferenceUntil;
    private List<RememberedWindow> entries = [];
    private RegionAssignments assignments = new();
    private bool writable = true;
    private bool assignmentsWritable = true;
    public string? Error { get; private set; }
    public event Action? Changed;
    public IReadOnlyList<RememberedWindow> Entries => entries;
    public IReadOnlyList<RegionAssignment> RegionEntries => assignments.Entries;

    public WindowMemory(string directory, Func<bool> enabled, Action<string> log)
        : this(directory, enabled, log, () => new ResolutionLayouts()) { }

    public WindowMemory(string directory, Func<bool> enabled, Action<string> log, Func<ResolutionLayouts> resolutionLayouts)
        : this(directory, enabled, log, resolutionLayouts, null) { }

    internal WindowMemory(string directory, Func<bool> enabled, Action<string> log, Func<ResolutionLayouts> resolutionLayouts, Func<IntPtr, bool>? includeWindow)
    {
        path = Path.Combine(directory, "window-placements.json");
        regionPath = Path.Combine(directory, "window-regions.json");
        this.enabled = enabled;
        this.log = log;
        Positioner = new WindowPositioner(log);
        this.resolutionLayouts = resolutionLayouts;
        this.includeWindow = includeWindow;
        try
        {
            if (File.Exists(path))
            {
                entries = JsonSerializer.Deserialize<List<RememberedWindow>>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty placements file.");
                if (entries.Any(x => x is null || !x.IsValid()) || entries.GroupBy(x => (x.Application.ToUpperInvariant(), x.WindowClass.ToUpperInvariant())).Any(g => g.Count() != 1))
                    throw new InvalidDataException("Invalid or duplicate placements.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            writable = false;
            entries = [];
            Error = "Kunne ikke lese vindusplasseringer. Se diagnostics.log.";
            log("Window placements could not be loaded; the file will not be overwritten: " + ex.Message);
        }
        try { assignments = RegionAssignments.Load(regionPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            assignmentsWritable = false;
            Error = (Error + " Kunne ikke lese regionkoblinger. Se diagnostics.log.").Trim();
            log("Region assignments could not be loaded; the file will not be overwritten: " + ex.Message);
        }
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += OnTick;
        timer.Start();
    }

    private static string? ApplicationId(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            uint length = 0;
            if (GetApplicationUserModelId(process.Handle, ref length, null) == 122 && length is > 1 and < 32768)
            {
                var id = new StringBuilder((int)length);
                if (GetApplicationUserModelId(process.Handle, ref length, id) == 0) return "app:" + id;
            }
            var file = process.MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(file)) return null;
            // Version-only directory names (including Electron's app-1.2.3) change on update.
            return "exe:" + WindowIdentity.NormalizeExecutablePath(file);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException) { return null; }
    }

    private (string App, string Class)? Identity(IntPtr hwnd, out uint pid)
    {
        GetWindowThreadProcessId(hwnd, out pid);
        var name = new StringBuilder(256);
        if (pid == 0 || GetClassName(hwnd, name, name.Capacity) == 0) return null;
        var processId = ApplicationId(pid);
        var windowId = WindowApplicationId(hwnd);
        var className = name.ToString();
        bool HasHistory(string? id) => id is not null && (entries.Any(x => Same((x.Application, x.WindowClass), (id, className)))
            || assignments.Entries.Any(x => Same((x.Application, x.WindowClass), (id, className))));
        var app = string.IsNullOrWhiteSpace(windowId) ? processId :
            WindowIdentity.SelectApplicationId(processId, windowId, HasHistory(processId), HasHistory("app:" + windowId));
        return app is null ? null : (app, className);
    }

    private static bool Same((string App, string Class) a, (string App, string Class) b) =>
        string.Equals(a.App, b.App, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Class, b.Class, StringComparison.OrdinalIgnoreCase);

    private List<(IntPtr Hwnd, uint Pid, (string App, string Class) Id)> Windows()
    {
        var handles = new List<IntPtr>();
        if (!EnumWindows((hwnd, _) => { handles.Add(hwnd); return true; }, IntPtr.Zero)) return [];
        var result = new List<(IntPtr, uint, (string, string))>();
        foreach (var hwnd in handles)
        {
            if (includeWindow?.Invoke(hwnd) == false || !WindowManager.IsEligible(hwnd, includeMinimized: true)) continue;
            var id = Identity(hwnd, out uint pid);
            if (id is not null) result.Add((hwnd, pid, id.Value));
        }
        return result;
    }

    public void Remember(IntPtr hwnd)
    {
        if (!enabled() || !WindowManager.IsEligible(hwnd) || IsZoomed(hwnd)) return;
        var id = Identity(hwnd, out uint pid);
        // Even without an identity, do not undo an explicit user move later.
        observed[hwnd] = new(pid, id, DateTimeOffset.UtcNow, true);
        if (id is null || !GetWindowRect(hwnd, out var bounds)) return;
        var matching = Windows().Where(w => Same(w.Id, id.Value)).ToArray();
        if (matching.Length != 1 || matching[0].Hwnd != hwnd || matching[0].Pid != pid) return;
        var monitor = MonitorInfo.Create();
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor)) return;
        RememberRegion(id.Value, monitor, bounds.ToScreenRect());
        var entry = RememberedWindow.Capture(id.Value.App, id.Value.Class, monitor.Device, bounds.ToScreenRect(), monitor.Work.ToScreenRect());
        if (entry is null || !writable) return;
        try { Save(entries.Where(x => !Same((x.Application, x.WindowClass), id.Value)).Append(entry).ToList()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log("Could not save window placement: " + ex.Message); }
    }

    private void RememberRegion((string App, string Class) id, MonitorInfo monitor, ScreenRect bounds)
    {
        if (!assignmentsWritable) return;
        var screen = monitor.Monitor.ToScreenRect();
        var layouts = resolutionLayouts();
        var layout = layouts.Find(screen.Width, screen.Height);
        if (layout is null) return;
        var regions = layout.Root.PixelRegions(monitor.Work.ToScreenRect());
        var selected = RegionSelector.Select(bounds, regions.Select(r => r.Bounds).ToArray());
        if (selected is null) return;
        var match = regions.First(r => r.Bounds == selected.Value);
        var updated = new RegionAssignments { Entries = assignments.Entries.Where(x => !(x.Width == screen.Width && x.Height == screen.Height
            && Same((x.Application, x.WindowClass), id) && RegionAssignments.LayoutFor(x, layouts)?.StableId == layout.StableId))
            .Append(new RegionAssignment { Application = id.App, WindowClass = id.Class,
                Width = screen.Width, Height = screen.Height, LayoutId = layout.StableId, RegionId = match.Id }).ToList() };
        try { updated.Save(regionPath); assignments = updated; Changed?.Invoke(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log("Could not save region assignment: " + ex.Message); }
    }

    public void SetRegionAt(int index, Guid regionId)
    {
        if (!assignmentsWritable || index < 0 || index >= assignments.Entries.Count) throw new InvalidOperationException("Regiontilknytningen er ikke tilgjengelig.");
        var entry = assignments.Entries[index];
        var layout = RegionAssignments.LayoutFor(entry, resolutionLayouts());
        if (layout is null || !layout.Root.Regions().Any(x => x.Id == regionId)) throw new InvalidOperationException("Regionen finnes ikke i oppsettet.");
        var updated = new RegionAssignments { Entries = assignments.Entries.ToList() };
        updated.Entries[index] = new RegionAssignment { Application = entry.Application, WindowClass = entry.WindowClass,
            Width = entry.Width, Height = entry.Height, LayoutId = layout.StableId, RegionId = regionId };
        updated.Save(regionPath); assignments = updated; Changed?.Invoke();
    }

    public void RemoveRegionAt(int index)
    {
        if (!assignmentsWritable || index < 0 || index >= assignments.Entries.Count) throw new InvalidOperationException("Regiontilknytningen er ikke tilgjengelig.");
        var updated = new RegionAssignments { Entries = assignments.Entries.ToList() };
        updated.Entries.RemoveAt(index);
        updated.Save(regionPath); assignments = updated; Changed?.Invoke();
    }

    public void RemoveAt(int index)
    {
        if (!writable || index < 0 || index >= entries.Count) return;
        if (!assignmentsWritable) throw new InvalidOperationException("Regionkoblingene kan ikke leses.");
        var entry = entries[index];
        var remaining = new RegionAssignments { Entries = assignments.Entries.Where(x => !Same((x.Application, x.WindowClass), (entry.Application, entry.WindowClass))).ToList() };
        var updated = entries.ToList();
        updated.RemoveAt(index);
        if (remaining.Entries.Count == assignments.Entries.Count) { Save(updated); return; }

        // A forget spans two files. Roll back the first if the second is locked.
        remaining.Save(regionPath);
        try { JsonFile.Save(path, updated); }
        catch
        {
            try { assignments.Save(regionPath); }
            catch { assignments = remaining; Changed?.Invoke(); throw; }
            throw;
        }
        assignments = remaining;
        entries = updated;
        Changed?.Invoke();
    }

    private void Save(List<RememberedWindow> updated)
    {
        JsonFile.Save(path, updated);
        entries = updated;
        Changed?.Invoke();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!enabled() || (entries.Count == 0 && resolutionLayouts().Layouts.Count == 0)) return;
        try { RestoreWindows(Windows()); }
        catch (Exception ex) { log("Window observation failed: " + ex.Message); }
    }

    private void RestoreWindows(List<(IntPtr Hwnd, uint Pid, (string App, string Class) Id)> windows)
    {
        if (!enabled()) return;
        if (DateTimeOffset.UtcNow > connectedPreferenceUntil) recentlyConnectedDevices.Clear();
        var monitors = GetMonitors();
        if (monitors is null) return;
        var screens = monitors.Select(m => { var b = m.Monitor.ToScreenRect(); return new RegionScreen(m.Device, b.Width, b.Height, m.Work.ToScreenRect()); }).ToArray();
        foreach (var window in windows)
        {
            if (Positioner.IsBusy(window.Hwnd) || IsMoving?.Invoke(window.Hwnd) == true || IsIconic(window.Hwnd)) continue;
            if (!observed.TryGetValue(window.Hwnd, out var state) || state.Pid != window.Pid
                || (state.Identity is not null && !Same(state.Identity.Value, window.Id)))
            {
                observed[window.Hwnd] = new(window.Pid, window.Id, DateTimeOffset.UtcNow, false);
                continue;
            }
            if (state.Identity is null && !state.Attempted)
            {
                state = state with { Identity = window.Id };
                observed[window.Hwnd] = state;
            }
            if (state.Attempted || DateTimeOffset.UtcNow - state.Since < TimeSpan.FromSeconds(3)) continue;
            if (windows.Count(w => Same(w.Id, window.Id)) != 1) continue;
            // A newly opened window may not have usable bounds yet, or may have
            // been minimized since enumeration. Retry rather than consuming its one attempt.
            if (IsIconic(window.Hwnd) || !GetWindowRect(window.Hwnd, out var currentBounds)) continue;
            observed[window.Hwnd] = state with { Attempted = true };
            var current = MonitorInfo.Create();
            var currentDevice = GetMonitorInfo(MonitorFromWindow(window.Hwnd, 2), ref current) ? current.Device : null;
            var layouts = resolutionLayouts();
            var plan = assignmentsWritable
                ? RegionRestorePlanner.Plan(window.Id.App, window.Id.Class, currentDevice, currentBounds.ToScreenRect(), screens, layouts, assignments, recentlyConnectedDevices)
                : new RegionRestorePlan(false, null, null, false);
            ScreenRect? bounds = plan.Bounds;
            if (!plan.Managed)
            {
                var entry = entries.SingleOrDefault(x => Same((x.Application, x.WindowClass), window.Id));
                if (entry is null) continue;
                var target = monitors.FindIndex(m => string.Equals(m.Device, entry.Monitor, StringComparison.OrdinalIgnoreCase));
                bounds = target < 0 ? null : entry.ToScreenRect(monitors[target].Work.ToScreenRect());
            }
            if (bounds is null) continue;
            if (IsIconic(window.Hwnd)) { observed[window.Hwnd] = state with { Attempted = false }; continue; }
            var b = bounds.Value;
            Positioner.Move(window.Hwnd, window.Pid, b, actual =>
            {
                if (!enabled() || !plan.IsNewAssignment || !ReferenceEquals(layouts, resolutionLayouts())) return;
                var target = monitors.FindIndex(m => string.Equals(m.Device, plan.Device, StringComparison.OrdinalIgnoreCase));
                if (target >= 0) RememberRegion(window.Id, monitors[target], actual);
            });
        }
    }

    public void ReapplyAfterDisplayChange(IEnumerable<string>? connectedDevices = null)
    {
        if (connectedDevices is null)
        {
            // Explicit user requests should not inherit a previous reconnect preference.
            recentlyConnectedDevices.Clear();
            connectedPreferenceUntil = default;
        }
        else
        {
            recentlyConnectedDevices.UnionWith(connectedDevices);
            if (recentlyConnectedDevices.Count > 0) connectedPreferenceUntil = DateTimeOffset.UtcNow.AddSeconds(8);
        }
        foreach (var pair in observed.ToArray()) observed[pair.Key] = pair.Value with { Since = DateTimeOffset.UtcNow, Attempted = false };
    }

    public void ForgetWindow(IntPtr hwnd) { observed.Remove(hwnd); Positioner.Cancel(hwnd); }
    public void Dispose() { timer.Stop(); timer.Tick -= OnTick; Positioner.Dispose(); }
}
