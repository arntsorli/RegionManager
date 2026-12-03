using System.ComponentModel;
using RegionManager.Core;
using static RegionManager.App.NativeMethods;

namespace RegionManager.App;

internal sealed class WindowManager : IDisposable
{
    private readonly WinEventCallback callback;
    private readonly Dictionary<IntPtr, (uint ProcessId, WindowPlacement Placement, ScreenRect Region)> saved = [];
    private readonly HashSet<IntPtr> bypassed = [];
    private readonly Dictionary<IntPtr, (uint ProcessId, WindowPlacement Placement, ScreenRect Bounds)> moving = [];
    private readonly List<IntPtr> hooks = [];
    private readonly Action<string> log;
    private bool handling;
    public bool Enabled { get; set; } = true;
    public LayoutConfiguration Configuration { get; set; }

    public WindowManager(LayoutConfiguration config, Action<string> log)
    {
        Configuration = config;
        this.log = log;
        callback = OnWinEvent;
        try
        {
            foreach (var eventType in new[] { LocationChange, Destroy, MoveSizeStart, MoveSizeEnd })
            {
                var hook = SetWinEventHook(eventType, eventType, IntPtr.Zero, callback, 0, 0, SkipOwnProcess);
                if (hook == IntPtr.Zero) throw new Win32Exception();
                hooks.Add(hook);
            }
        }
        catch { Dispose(); throw; }
    }

    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero || objectId != 0 || childId != 0) return;
        try
        {
            if (eventType == Destroy) { saved.Remove(hwnd); bypassed.Remove(hwnd); moving.Remove(hwnd); return; }
            if (handling) return;
            if (eventType == MoveSizeStart) { BeginMove(hwnd); return; }
            if (eventType == MoveSizeEnd) { EndMove(hwnd); return; }
            if (!IsZoomed(hwnd))
            {
                bypassed.Remove(hwnd);
                if (saved.TryGetValue(hwnd, out var entry) && GetWindowRect(hwnd, out var actual) && actual.ToScreenRect() != entry.Region)
                    saved.Remove(hwnd);
                return;
            }
            if (!Enabled) return;
            if (bypassed.Contains(hwnd)) return;
            if ((GetAsyncKeyState(0x10) & 0x8000) != 0) { bypassed.Add(hwnd); log($"Bypassed hwnd=0x{hwnd.ToInt64():X}"); return; }
            if (!IsEligible(hwnd)) return;
            handling = true;
            try { Constrain(hwnd); }
            finally { handling = false; }
        }
        catch (Exception ex) { log($"Window event error: {ex}"); }
    }

    private static bool IsEligible(IntPtr hwnd)
    {
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || GetAncestor(hwnd, 2) != hwnd) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        int style = GetWindowLong(hwnd, -16);
        return pid != (uint)Environment.ProcessId && (style & 0x00C00000) == 0x00C00000 && (style & 0x00010000) != 0 && (style & 0x00040000) != 0;
    }

    private void BeginMove(IntPtr hwnd)
    {
        moving.Remove(hwnd);
        if (!Enabled || !IsEligible(hwnd) || IsZoomed(hwnd) || !GetWindowRect(hwnd, out var bounds)) return;
        var placement = WindowPlacement.Create();
        if (!GetWindowPlacement(hwnd, ref placement)) return;
        GetWindowThreadProcessId(hwnd, out uint pid);
        moving[hwnd] = (pid, placement, bounds.ToScreenRect());
    }

    private void EndMove(IntPtr hwnd)
    {
        if (!moving.Remove(hwnd, out var start) || !Enabled || !IsEligible(hwnd) || IsZoomed(hwnd)) return;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != start.ProcessId || (GetAsyncKeyState(0x10) & 0x8000) == 0 || !GetWindowRect(hwnd, out var current)) return;
        var bounds = current.ToScreenRect();
        // Do not turn Shift-resizing or merely opening and cancelling a move into a snap.
        if (!RegionSelector.IsMoveWithoutResize(start.Bounds, bounds)) return;
        if (!GetCursorPos(out var cursor)) return;
        var monitor = MonitorInfo.Create();
        if (!GetMonitorInfo(MonitorFromPoint(cursor, 0), ref monitor)) return;
        var region = RegionSelector.SelectAtPoint(cursor.X, cursor.Y, Configuration.RegionsFor(monitor.Device, monitor.Work.ToScreenRect()));
        if (region is null) return;
        handling = true;
        try { ApplyRegion(hwnd, monitor.Device, region.Value, start.Placement); }
        finally { handling = false; }
    }

    public void PlaceForeground()
    {
        if (!Enabled) { log("Direct placement ignored while disabled."); return; }
        var hwnd = GetForegroundWindow();
        if (!IsEligible(hwnd) || !GetWindowRect(hwnd, out var bounds)) return;
        var placement = WindowPlacement.Create();
        if (!GetWindowPlacement(hwnd, ref placement)) { LogError("GetWindowPlacement"); return; }
        var monitor = MonitorInfo.Create();
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor)) { LogError("GetMonitorInfo"); return; }
        var source = IsZoomed(hwnd) ? NormalScreenRect(placement, monitor) : bounds.ToScreenRect();
        var region = RegionSelector.Select(source, Configuration.RegionsFor(monitor.Device, monitor.Work.ToScreenRect()));
        if (region is null) { log("No matching region for foreground window."); return; }
        handling = true;
        try { ApplyRegion(hwnd, monitor.Device, region.Value, placement); }
        finally { handling = false; }
    }

    private static ScreenRect NormalScreenRect(WindowPlacement placement, MonitorInfo monitor)
    {
        var normal = placement.NormalPosition.ToScreenRect();
        return normal with { X = normal.X + monitor.Work.Left - monitor.Monitor.Left, Y = normal.Y + monitor.Work.Top - monitor.Monitor.Top };
    }

    private void Constrain(IntPtr hwnd)
    {
        var placement = WindowPlacement.Create();
        if (!GetWindowPlacement(hwnd, ref placement)) { LogError("GetWindowPlacement"); return; }
        var monitor = MonitorInfo.Create();
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor)) { LogError("GetMonitorInfo"); return; }
        // NormalPosition uses workspace coordinates for ordinary top-level windows.
        var normal = NormalScreenRect(placement, monitor);
        var region = RegionSelector.Select(normal, Configuration.RegionsFor(monitor.Device, monitor.Work.ToScreenRect()));
        if (region is null) { log($"No matching region hwnd=0x{hwnd.ToInt64():X} monitor={monitor.Device}"); return; }
        ApplyRegion(hwnd, monitor.Device, region.Value, placement);
    }

    private void ApplyRegion(IntPtr hwnd, string device, ScreenRect region, WindowPlacement placement)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (!saved.TryGetValue(hwnd, out var original) || original.ProcessId != pid)
            original = (pid, placement, region);
        if (IsZoomed(hwnd))
        {
            var restore = placement;
            restore.ShowCmd = 1;
            if (!SetWindowPlacement(hwnd, ref restore)) { LogError("SetWindowPlacement"); return; }
        }
        saved[hwnd] = (pid, original.Placement, region);
        if (!SetWindowPos(hwnd, IntPtr.Zero, region.X, region.Y, region.Width, region.Height, NoZOrder | NoActivate))
        {
            var previous = placement;
            SetWindowPlacement(hwnd, ref previous);
            saved.Remove(hwnd);
            LogError("SetWindowPos"); return;
        }
        log($"Placed hwnd=0x{hwnd.ToInt64():X} pid={pid} monitor={device} region={region}");
    }

    public void RestoreForeground()
    {
        var hwnd = GetForegroundWindow();
        if (!saved.TryGetValue(hwnd, out var entry) || !IsWindow(hwnd)) { log("No saved placement for foreground window."); return; }
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (entry.ProcessId != pid) { saved.Remove(hwnd); return; }
        var placement = entry.Placement;
        placement.ShowCmd = 1;
        if (!SetWindowPlacement(hwnd, ref placement)) { LogError("Restore"); return; }
        saved.Remove(hwnd);
        log($"Restored hwnd=0x{hwnd.ToInt64():X}");
    }

    private void LogError(string operation) => log($"{operation} failed: {new Win32Exception().Message}");
    public void Dispose() { foreach (var hook in hooks) UnhookWinEvent(hook); hooks.Clear(); GC.KeepAlive(callback); }
}
