using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace RegionManager.App;

public partial class App : System.Windows.Application
{
    private const string InstanceMutexName = @"Local\RegionManager.Instance";
    private const string ActivateEventName = @"Local\RegionManager.Activate";
    private Mutex? instanceMutex;
    private EventWaitHandle? activateEvent;
    private RegisteredWaitHandle? activateWait;
    private System.Drawing.Icon? trayImage;
    private Forms.NotifyIcon? trayIcon;
    private MainWindow? dashboard;
    private StartupNotice? notice;
    private bool ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool background = e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        instanceMutex = new Mutex(true, InstanceMutexName, out ownsMutex);
        if (!ownsMutex)
        {
            if (!background) SignalExistingInstance();
            Shutdown();
            return;
        }

        try
        {
            activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            activateWait = ThreadPool.RegisterWaitForSingleObject(activateEvent, (_, _) =>
            {
                if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(ShowNotice);
            }, null, Timeout.Infinite, false);
            dashboard = new MainWindow();
            MainWindow = dashboard;
            // Initialize hooks and hotkeys even when the dashboard starts hidden.
            _ = new WindowInteropHelper(dashboard).EnsureHandle();
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Åpne dashbord", null, (_, _) => ShowDashboard());
            menu.Items.Add("Gjenopprett vinduer", null, (_, _) => dashboard?.ReapplyWindows());
            menu.Items.Add("Avslutt", null, (_, _) => ExitApplication());
            trayImage = new System.Drawing.Icon(typeof(App), "RegionManager.ico");
            trayIcon = new Forms.NotifyIcon
            {
                Text = "RegionManager",
                Icon = trayImage,
                ContextMenuStrip = menu,
                Visible = true
            };
            trayIcon.DoubleClick += (_, _) => ShowDashboard();
            if (!background) ShowNotice();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"RegionManager kunne ikke starte: {ex.Message}", "RegionManager", MessageBoxButton.OK, MessageBoxImage.Error);
            ExitApplication();
        }
    }

    private static void SignalExistingInstance()
    {
        // The first instance may still be creating its event immediately after taking the mutex.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try { using var signal = EventWaitHandle.OpenExisting(ActivateEventName); signal.Set(); return; }
            catch (WaitHandleCannotBeOpenedException) { Thread.Sleep(50); }
        }
        System.Windows.MessageBox.Show("RegionManager kjører allerede, men kunne ikke åpne meldingen. Finn appen i systemstatusfeltet.", "RegionManager", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ShowNotice()
    {
        if (notice is not null)
        {
            if (notice.WindowState == WindowState.Minimized) notice.WindowState = WindowState.Normal;
            notice.Activate();
            return;
        }
        notice = new StartupNotice(ShowDashboard);
        notice.Closed += (_, _) => notice = null;
        notice.Show();
        notice.Activate();
    }

    private void ShowDashboard()
    {
        if (dashboard is null) return;
        dashboard.Show();
        if (dashboard.WindowState == WindowState.Minimized) dashboard.WindowState = WindowState.Normal;
        dashboard.Activate();
    }

    private void ExitApplication()
    {
        if (dashboard is not null)
        {
            foreach (var editor in dashboard.OwnedWindows.OfType<AreaEditor>().ToArray())
            {
                editor.Close();
                if (editor.IsVisible) return;
            }
            dashboard.AllowClose = true;
            dashboard.Close();
            if (!dashboard.AllowClose) return;
        }
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (dashboard is not null) { dashboard.AllowClose = true; dashboard.IsSessionEnding = true; }
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        activateWait?.Unregister(null);
        activateEvent?.Dispose();
        if (trayIcon is not null)
        {
            trayIcon.Visible = false;
            trayIcon.ContextMenuStrip?.Dispose();
            trayIcon.Dispose();
        }
        trayImage?.Dispose();
        if (ownsMutex) instanceMutex?.ReleaseMutex();
        instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
