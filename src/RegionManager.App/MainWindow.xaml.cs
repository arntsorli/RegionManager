using System.IO;
using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using RegionManager.Core;
using static RegionManager.App.NativeMethods;

namespace RegionManager.App;

public partial class MainWindow : Window
{
    private const int RestoreHotkey = 1;
    private const int PlaceHotkey = 2;
    private readonly string dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RegionManager");
    private string ConfigPath => Path.Combine(dataDirectory, "layouts.json");
    private WindowManager? manager;
    private HwndSource? source;
    private bool hotkeyRegistered;
    private bool placeHotkeyRegistered;
    internal bool AllowClose { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        ConfigText.Text = $"Configuration: {ConfigPath}";
        SourceInitialized += OnSourceInitialized;
        Closing += OnClosing;
        Closed += OnClosed;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (AllowClose) return;
        e.Cancel = true;
        Hide();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            Directory.CreateDirectory(dataDirectory);
            if (!File.Exists(ConfigPath))
            {
                var defaultConfig = new LayoutConfiguration { Monitors = [new MonitorLayout { Device = "*", Regions = [
                    new RelativeRegion { X = 0, Y = 0, Width = 0.5, Height = 1 },
                    new RelativeRegion { X = 0.5, Y = 0, Width = 0.5, Height = 1 }
                ] }] };
                File.WriteAllText(ConfigPath, JsonSerializer.Serialize(defaultConfig, new JsonSerializerOptions { WriteIndented = true }));
            }
            var config = LayoutConfiguration.Load(ConfigPath);
            manager = new WindowManager(config, Log) { Enabled = EnabledBox.IsChecked == true };
            source = (HwndSource)PresentationSource.FromVisual(this);
            source.AddHook(WindowMessage);
            hotkeyRegistered = RegisterHotKey(source.Handle, RestoreHotkey, 0x0002 | 0x0001 | 0x4000, 0x52);
            placeHotkeyRegistered = RegisterHotKey(source.Handle, PlaceHotkey, 0x0002 | 0x0001 | 0x4000, 0x4D);
            StatusText.Text = $"Enabled. Ctrl+Alt+M: {(placeHotkeyRegistered ? "available" : "unavailable")}; Ctrl+Alt+R: {(hotkeyRegistered ? "available" : "unavailable")}.";
            Log($"Started; restore hotkey={hotkeyRegistered}; place hotkey={placeHotkeyRegistered}");
            RefreshMonitors();
        }
        catch (Exception ex)
        {
            EnabledBox.IsChecked = false;
            StatusText.Text = "Could not start: " + ex.Message;
            Log("Startup error: " + ex);
        }
    }

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == HotkeyMessage && wParam.ToInt32() == RestoreHotkey)
        {
            manager?.RestoreForeground(); handled = true;
        }
        else if (message == HotkeyMessage && wParam.ToInt32() == PlaceHotkey)
        {
            manager?.PlaceForeground(); handled = true;
        }
        else if (message is 0x007E or 0x001A) Dispatcher.BeginInvoke(RefreshMonitors);
        return IntPtr.Zero;
    }

    private void RefreshMonitors()
    {
        if (MonitorList is null) return;
        MonitorList.Items.Clear();
        MonitorCallback callback = (IntPtr monitor, IntPtr hdc, ref NativeMethods.Rect rect, IntPtr data) =>
        {
            var info = MonitorInfo.Create();
            if (!GetMonitorInfo(monitor, ref info)) return true;
            var work = info.Work.ToScreenRect();
            int regions = manager?.Configuration.RegionsFor(info.Device, work).Count ?? 0;
            MonitorList.Items.Add($"{info.Device} | screen {info.Monitor.ToScreenRect()} | work {work} | {regions} regions");
            return true;
        };
        if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero)) Log("EnumDisplayMonitors failed.");
        GC.KeepAlive(callback);
    }

    private void ReloadClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var config = LayoutConfiguration.Load(ConfigPath);
            if (manager is null) { StatusText.Text = "Restart the application after fixing the configuration."; return; }
            manager.Configuration = config;
            StatusText.Text = "Configuration reloaded.";
            Log("Configuration reloaded.");
            RefreshMonitors();
        }
        catch (Exception ex) { StatusText.Text = "Configuration not changed: " + ex.Message; Log("Reload error: " + ex.Message); }
    }

    private void RefreshClicked(object sender, RoutedEventArgs e) => RefreshMonitors();
    private void EnabledChanged(object sender, RoutedEventArgs e)
    {
        if (manager is null) return;
        manager.Enabled = EnabledBox.IsChecked == true;
        StatusText.Text = manager.Enabled ? "Region management enabled." : "Region management disabled. Ctrl+Alt+R can still restore a saved placement.";
        Log("Enabled=" + manager.Enabled);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (source is not null && hotkeyRegistered) UnregisterHotKey(source.Handle, RestoreHotkey);
        if (source is not null && placeHotkeyRegistered) UnregisterHotKey(source.Handle, PlaceHotkey);
        source?.RemoveHook(WindowMessage);
        manager?.Dispose();
        Log("Stopped.");
    }

    private void Log(string message)
    {
        try { File.AppendAllText(Path.Combine(dataDirectory, "diagnostics.log"), $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}"); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
