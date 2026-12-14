using System.ComponentModel;
using System.Windows.Threading;
using RegionManager.Core;
using static RegionManager.App.NativeMethods;

namespace RegionManager.App;

// SetWindowPos and SetWindowPlacement can wait for a foreign window's message pump.
// Keep the calls off the hook dispatcher and serialize changes per window.
internal sealed class WindowPositioner(Action<string> log) : IDisposable
{
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Dictionary<IntPtr, CancellationTokenSource> pending = [];
    private bool disposed;

    public bool IsBusy(IntPtr hwnd) => pending.ContainsKey(hwnd);

    public void Move(IntPtr hwnd, uint pid, ScreenRect target, Action<ScreenRect> onSuccess) =>
        Queue(hwnd, pid, target, default, onSuccess);

    public void Restore(IntPtr hwnd, uint pid, WindowPlacement placement, Action<ScreenRect> onSuccess) =>
        Queue(hwnd, pid, null, placement, onSuccess);

    public void Cancel(IntPtr hwnd)
    {
        if (!pending.Remove(hwnd, out var operation)) return;
        operation.Cancel();
        operation.Dispose();
    }

    private void Queue(IntPtr hwnd, uint pid, ScreenRect? target, WindowPlacement placement, Action<ScreenRect> onSuccess)
    {
        if (disposed || IsBusy(hwnd)) return;
        var operation = new CancellationTokenSource();
        var token = operation.Token;
        pending.Add(hwnd, operation);
        _ = Task.Run(() =>
        {
            string? error = null;
            try { Apply(hwnd, pid, target, placement, token); }
            catch (Exception ex) { error = ex.Message; }
            dispatcher.BeginInvoke(() =>
            {
                if (token.IsCancellationRequested) return;
                pending.Remove(hwnd);
                operation.Dispose();
                if (error is not null) { log($"Window placement failed hwnd=0x{hwnd:X}: {error}"); return; }
                try
                {
                    if (IsTarget(hwnd, pid) && GetWindowRect(hwnd, out var actual)) onSuccess(actual.ToScreenRect());
                }
                catch (Exception ex) { log("Could not record placement: " + ex.Message); }
            });
        });
    }

    private static bool IsTarget(IntPtr hwnd, uint pid) =>
        GetWindowThreadProcessId(hwnd, out var actual) != 0 && actual == pid && WindowManager.IsEligible(hwnd);

    private static void Apply(IntPtr hwnd, uint pid, ScreenRect? target, WindowPlacement placement, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!IsTarget(hwnd, pid)) throw new OperationCanceledException();
        if (target is null)
        {
            placement.ShowCmd = 1;
            if (!SetWindowPlacement(hwnd, ref placement)) throw new Win32Exception();
            return;
        }

        var original = WindowPlacement.Create();
        bool maximized = IsZoomed(hwnd);
        if (maximized)
        {
            if (!GetWindowPlacement(hwnd, ref original)) throw new Win32Exception();
            var normal = original;
            normal.ShowCmd = 1;
            if (!SetWindowPlacement(hwnd, ref normal)) throw new Win32Exception();
        }
        var b = target.Value;
        token.ThrowIfCancellationRequested();
        if (!IsTarget(hwnd, pid)) throw new OperationCanceledException();
        if (SetWindowPos(hwnd, IntPtr.Zero, b.X, b.Y, b.Width, b.Height, NoZOrder | NoActivate)) return;
        var error = new Win32Exception();
        if (maximized && IsTarget(hwnd, pid)) SetWindowPlacement(hwnd, ref original);
        throw error;
    }

    public void CancelAll()
    {
        foreach (var hwnd in pending.Keys.ToArray()) Cancel(hwnd);
    }

    public void Dispose()
    {
        disposed = true;
        CancelAll();
    }
}
