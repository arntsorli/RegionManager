using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using RegionManager.Core;
using static RegionManager.App.NativeMethods;

namespace RegionManager.App;

/// <summary>Intercept only actionable Win+arrow combinations; leave all other keys to Windows.</summary>
internal sealed class DirectionKeyboardHook : IDisposable
{
    private readonly KeyboardCallback callback;
    private readonly HashSet<int> consumed = [];
    private readonly WindowManager manager;
    private readonly Dispatcher dispatcher;
    private readonly Action<string> log;
    private IntPtr hook;

    public DirectionKeyboardHook(WindowManager manager, Dispatcher dispatcher, Action<string> log)
    {
        this.manager = manager; this.dispatcher = dispatcher; this.log = log;
        callback = OnKey;
        hook = SetWindowsHookEx(13, callback, IntPtr.Zero, 0);
        if (hook == IntPtr.Zero) throw new Win32Exception();
    }

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        try
        {
            if (code < 0) return CallNextHookEx(hook, code, message, data);
            int key = Marshal.ReadInt32(data);
            int flags = Marshal.ReadInt32(data, 8);
            int msg = message.ToInt32();
            if (key is < 0x25 or > 0x28 || (flags & 0x10) != 0) return CallNextHookEx(hook, code, message, data);
            if (msg is 0x0101 or 0x0105 && consumed.Remove(key)) return new IntPtr(1);
            if (msg is not (0x0100 or 0x0104)) return CallNextHookEx(hook, code, message, data);
            var direction = DirectionFor(key, manager.Enabled, IsDown(0x5B) || IsDown(0x5C),
                IsDown(0x10), IsDown(0x11), IsDown(0x12));
            if (direction is null)
                return consumed.Contains(key) ? new IntPtr(1) : CallNextHookEx(hook, code, message, data);
            var hwnd = GetForegroundWindow();
            var move = manager.PrepareMove(hwnd, direction.Value);
            if (move is null) return consumed.Contains(key) ? new IntPtr(1) : CallNextHookEx(hook, code, message, data);
            consumed.Add(key);
            dispatcher.BeginInvoke(move);
            return new IntPtr(1);
        }
        catch (Exception ex) { log("Keyboard hook error: " + ex.Message); return CallNextHookEx(hook, code, message, data); }
    }

    private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    internal static AreaDirection? DirectionFor(int key, bool enabled, bool win, bool shift, bool control, bool alt)
    {
        if (!enabled || !win || shift || control || alt) return null;
        return key switch { 0x25 => AreaDirection.Left, 0x27 => AreaDirection.Right,
            0x26 => AreaDirection.Up, 0x28 => AreaDirection.Down, _ => null };
    }

    public void Dispose()
    {
        if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        consumed.Clear(); GC.KeepAlive(callback);
    }
}
