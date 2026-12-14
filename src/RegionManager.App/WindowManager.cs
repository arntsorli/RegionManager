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
    public WindowMemory Memory { get; }
    private WindowPositioner Positioner => Memory.Positioner;
    public bool Enabled
    {
        get;
        set
        {
            field = value;
            if (!value)
            {
                moving.Clear();
                Positioner.CancelAll();
            }
        }
    } = true;
    public LayoutConfiguration Configuration { get; set; }
    public ResolutionLayouts ResolutionLayouts { get; set; } = new();

    public IReadOnlyList<ScreenRect> RegionsFor(MonitorInfo monitor)
    {
        var bounds = monitor.Monitor.ToScreenRect();
        var work = monitor.Work.ToScreenRect();
        return ResolutionLayouts.RegionsFor(bounds.Width, bounds.Height, work) ?? Configuration.RegionsFor(monitor.Device, work);
    }

    public WindowManager(LayoutConfiguration config, string dataDirectory, Action<string> log)
    {
        Configuration = config;
        this.log = log;
        Memory = new WindowMemory(dataDirectory, () => Enabled, log, () => ResolutionLayouts)
        {
            IsMoving = moving.ContainsKey
        };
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
            if (eventType == Destroy) { saved.Remove(hwnd); bypassed.Remove(hwnd); moving.Remove(hwnd); Memory.ForgetWindow(hwnd); return; }
            if (Positioner.IsBusy(hwnd)) return;
            if (IsIconic(hwnd)) { moving.Remove(hwnd); return; }
            if (eventType == MoveSizeStart) { BeginMove(hwnd); return; }
            if (eventType == MoveSizeEnd) { EndMove(hwnd); return; }
            if (!IsZoomed(hwnd))
            {
                bypassed.Remove(hwnd);
                if (saved.TryGetValue(hwnd, out var entry) && GetWindowRect(hwnd, out var actual) && actual.ToScreenRect() != entry.Region)
                    saved.Remove(hwnd);
                return;
            }
            if (!Enabled || bypassed.Contains(hwnd)) return;
            if ((GetAsyncKeyState(0x10) & 0x8000) != 0) { bypassed.Add(hwnd); log($"Bypassed hwnd=0x{hwnd.ToInt64():X}"); return; }
            if (!IsEligible(hwnd)) return;
            PlaceByOverlap(hwnd);
        }
        catch (Exception ex) { log($"Window event error: {ex}"); }
    }

    internal static bool IsEligible(IntPtr hwnd, bool includeMinimized = false)
    {
        if (!IsWindowVisible(hwnd) || (!includeMinimized && IsIconic(hwnd)) || GetAncestor(hwnd, 2) != hwnd) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        int style = GetWindowLong(hwnd, -16);
        return pid != 0 && pid != (uint)Environment.ProcessId && !IsHungAppWindow(hwnd) && (style & 0x00C00000) == 0x00C00000 && (style & 0x00010000) != 0 && (style & 0x00040000) != 0;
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
        if (pid != start.ProcessId || !GetWindowRect(hwnd, out var current)) return;
        var bounds = current.ToScreenRect();
        if (bounds == start.Bounds) return;
        saved.Remove(hwnd);
        // Shift-resizing must still remember the new bounds without snapping.
        var monitor = MonitorInfo.Create();
        if (RegionSelector.IsMoveWithoutResize(start.Bounds, bounds)
            && (GetAsyncKeyState(0x10) & 0x8000) != 0 && GetCursorPos(out var cursor)
            && GetMonitorInfo(MonitorFromPoint(cursor, 0), ref monitor)
            && RegionSelector.SelectAtPoint(cursor.X, cursor.Y, RegionsFor(monitor)) is { } region)
            ApplyRegion(hwnd, monitor.Device, region, start.Placement);
        else Memory.Remember(hwnd);
    }

    public void PlaceForeground()
    {
        var hwnd = GetForegroundWindow();
        if (Enabled && IsEligible(hwnd)) PlaceByOverlap(hwnd);
    }

    private void PlaceByOverlap(IntPtr hwnd)
    {
        var placement = WindowPlacement.Create();
        var monitor = MonitorInfo.Create();
        if (!GetWindowPlacement(hwnd, ref placement) || !GetWindowRect(hwnd, out var bounds)
            || !GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor)) return;
        var source = IsZoomed(hwnd) ? NormalScreenRect(placement, monitor) : bounds.ToScreenRect();
        if (RegionSelector.Select(source, RegionsFor(monitor)) is { } region)
            ApplyRegion(hwnd, monitor.Device, region, placement);
    }

    public Action? PrepareMove(IntPtr hwnd, AreaDirection direction)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (Positioner.IsBusy(hwnd) || FindMove(hwnd, direction) is not { } move) return null;
        return () =>
        {
            GetWindowThreadProcessId(hwnd, out uint currentPid);
            if (!Enabled || currentPid != pid || GetForegroundWindow() != hwnd) return;
            ApplyRegion(hwnd, move.Device, move.Target, move.Placement);
        };
    }

    private (ScreenRect Target, WindowPlacement Placement, string Device)? FindMove(IntPtr hwnd, AreaDirection direction)
    {
        if (!Enabled || !IsEligible(hwnd) || !GetWindowRect(hwnd, out var bounds)) return null;
        var placement = WindowPlacement.Create();
        if (!GetWindowPlacement(hwnd, ref placement)) return null;
        var monitor = MonitorInfo.Create();
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor)) return null;
        var source = IsZoomed(hwnd) ? NormalScreenRect(placement, monitor) : bounds.ToScreenRect();
        var monitors = GetMonitors();
        if (monitors is null) return null;
        var areas = monitors.SelectMany(info => RegionsFor(info).Select(region => (Bounds: region, info.Device))).ToArray();
        var target = AreaNavigation.Next(source, areas.Select(area => area.Bounds).ToArray(), direction);
        if (target is null) return null;
        var device = areas.First(area => area.Bounds == target.Value).Device;
        return (target.Value, placement, device);
    }

    private static ScreenRect NormalScreenRect(WindowPlacement placement, MonitorInfo monitor)
    {
        var normal = placement.NormalPosition.ToScreenRect();
        return normal with { X = normal.X + monitor.Work.Left - monitor.Monitor.Left, Y = normal.Y + monitor.Work.Top - monitor.Monitor.Top };
    }

    private void ApplyRegion(IntPtr hwnd, string device, ScreenRect region, WindowPlacement placement)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (!saved.TryGetValue(hwnd, out var original) || original.ProcessId != pid)
            original = (pid, placement, region);
        Positioner.Move(hwnd, pid, region, actual =>
        {
            saved[hwnd] = (pid, original.Placement, actual);
            log($"Placed hwnd=0x{hwnd:X} pid={pid} monitor={device} requested={region} actual={actual}");
            Memory.Remember(hwnd);
        });
    }

    public void RestoreForeground() => RestoreWindow(GetForegroundWindow());

    private void RestoreWindow(IntPtr hwnd)
    {
        if (!Enabled) return;
        if (!saved.TryGetValue(hwnd, out var entry) || !IsWindow(hwnd)) { log("No saved placement for foreground window."); return; }
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (entry.ProcessId != pid) { saved.Remove(hwnd); return; }
        Positioner.Restore(hwnd, pid, entry.Placement, _ =>
        {
            saved.Remove(hwnd);
            Memory.Remember(hwnd);
            log($"Restored hwnd=0x{hwnd:X}");
        });
    }

    public void Dispose()
    {
        Enabled = false;
        Memory.Dispose();
        foreach (var hook in hooks) UnhookWinEvent(hook);
        hooks.Clear();
        GC.KeepAlive(callback);
    }
}
