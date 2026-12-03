using System.ComponentModel;
using RegionManager.Core;
using static RegionManager.App.NativeMethods;

namespace RegionManager.App;

internal sealed class WindowManager : IDisposable
{
    private readonly WinEventCallback callback;
    private readonly Dictionary<IntPtr, (uint ProcessId, WindowPlacement Placement, ScreenRect Region)> saved = [];
    private readonly HashSet<IntPtr> bypassed = [];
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
            foreach (var eventType in new[] { LocationChange, Destroy })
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
            if (eventType == Destroy) { saved.Remove(hwnd); bypassed.Remove(hwnd); return; }
            if (handling) return;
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
            int style = GetWindowLong(hwnd, -16);
            if (!IsWindowVisible(hwnd) || (style & 0x00C00000) != 0x00C00000 || (style & 0x00010000) == 0) return;
            handling = true;
            try { Constrain(hwnd); }
            finally { handling = false; }
        }
        catch (Exception ex) { log($"Window event error: {ex}"); }
    }

    private void Constrain(IntPtr hwnd)
    {
        var placement = WindowPlacement.Create();
        if (!GetWindowPlacement(hwnd, ref placement)) { LogError("GetWindowPlacement"); return; }
        var monitor = MonitorInfo.Create();
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor)) { LogError("GetMonitorInfo"); return; }
        // NormalPosition uses workspace coordinates for ordinary top-level windows.
        var normal = placement.NormalPosition.ToScreenRect();
        normal = normal with { X = normal.X + monitor.Work.Left - monitor.Monitor.Left, Y = normal.Y + monitor.Work.Top - monitor.Monitor.Top };
        var region = RegionSelector.Select(normal, Configuration.RegionsFor(monitor.Device, monitor.Work.ToScreenRect()));
        if (region is null) { log($"No matching region hwnd=0x{hwnd.ToInt64():X} monitor={monitor.Device}"); return; }
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (!saved.TryGetValue(hwnd, out var original) || original.ProcessId != pid)
        {
            original = (pid, placement, region.Value);
        }
        // Restore first; a normal window can then be positioned without altering other processes.
        var restore = placement;
        restore.ShowCmd = 1;
        if (!SetWindowPlacement(hwnd, ref restore)) { saved.Remove(hwnd); LogError("SetWindowPlacement"); return; }
        var r = region.Value;
        saved[hwnd] = (pid, original.Placement, r);
        if (!SetWindowPos(hwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, NoZOrder | NoActivate))
        {
            var previous = original.Placement; previous.ShowCmd = 1;
            SetWindowPlacement(hwnd, ref previous);
            saved.Remove(hwnd);
            LogError("SetWindowPos"); return;
        }
        log($"Constrained hwnd=0x{hwnd.ToInt64():X} pid={pid} monitor={monitor.Device} region={r}");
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
