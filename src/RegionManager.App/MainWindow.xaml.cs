using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using RegionManager.Core;
using static RegionManager.App.NativeMethods;

namespace RegionManager.App;

public partial class MainWindow : Window
{
    private const int RestoreHotkey = 1;
    private const int PlaceHotkey = 2;
    private const uint PrimaryMonitor = 1;
    private DirectionKeyboardHook? directionHook;
    private readonly string dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RegionManager");
    private string ConfigPath => Path.Combine(dataDirectory, "layouts.json");
    private string AreaLibraryPath => Path.Combine(dataDirectory, "area-library.json");
    private string ResolutionPath => Path.Combine(dataDirectory, "resolution-layouts.json");
    private WindowManager? manager;
    private LayoutConfiguration? fallbackConfiguration;
    private readonly ResolutionEditor resolutionEditor = new();
    private readonly List<MonitorInfo> monitorInfos = [];
    private HashSet<string> displayDevices = new(StringComparer.OrdinalIgnoreCase);
    private bool updatingMonitors;
    private bool updatingLayouts;
    private string? selectedDevice;
    private (int Width, int Height)? editorResolution;
    private Guid? selectedLayoutId;
    private HwndSource? source;
    private bool hotkeyRegistered;
    private bool placeHotkeyRegistered;
    internal bool AllowClose { get; set; }
    internal bool IsSessionEnding { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        EditorHost.Content = resolutionEditor;
        resolutionEditor.ApplyRequested += SaveResolutionLayout;
        resolutionEditor.DiscardRequested += () =>
        {
            if (!ConfirmDiscardDraft()) return;
            editorResolution = null;
            resolutionEditor.LoadResolution(0, 0, null);
            RefreshMonitors();
        };
        ConfigText.Text = dataDirectory;
        UpdateLayoutChoices(null);
        SourceInitialized += OnSourceInitialized;
        Closing += OnClosing;
        Closed += OnClosed;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (AllowClose)
        {
            if (!IsSessionEnding && resolutionEditor.IsDirty && System.Windows.MessageBox.Show(this, "Du har et ulagret skjermoppsett. Vil du avslutte og forkaste endringene?", "Ulagret oppsett", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                e.Cancel = true; AllowClose = false;
            }
            return;
        }
        e.Cancel = true;
        Hide();
    }

    private void OnSourceInitialized(object? sender, EventArgs e) => StartManagement();

    private (LayoutConfiguration Config, ResolutionLayouts Resolutions, AreaLayout? Fallback) ReadLayouts()
    {
        var config = LayoutConfiguration.Load(ConfigPath);
        var resolutions = ResolutionLayouts.Load(ResolutionPath);
        var library = AreaLayoutLibrary.Load(AreaLibraryPath);
        var active = library.Layouts.FirstOrDefault(x => string.Equals(x.Name, library.SelectedName, StringComparison.OrdinalIgnoreCase));
        return (config, resolutions, active);
    }

    private void StartManagement()
    {
        try
        {
            Directory.CreateDirectory(dataDirectory);
            if (!File.Exists(ConfigPath))
                JsonFile.Save(ConfigPath, FromAreas(AreaLayouts.Defaults()[0]), overwrite: false);

            var layouts = ReadLayouts();
            fallbackConfiguration = layouts.Config;
            manager = new WindowManager(layouts.Config, dataDirectory, Log) { ResolutionLayouts = layouts.Resolutions };
            manager.Memory.Changed += RefreshRemembered;
            RefreshRemembered();
            source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)
                ?? throw new InvalidOperationException("Fant ikke vindushåndtaket.");
            source.AddHook(WindowMessage);
            ApplyAreaLayout(layouts.Fallback);
            displayDevices = monitorInfos.Select(info => info.Device).ToHashSet(StringComparer.OrdinalIgnoreCase);
            EnabledBox.IsEnabled = true;
            if (EnabledBox.IsChecked == true) UpdateShortcuts();
            else EnabledBox.IsChecked = true;
        }
        catch (Exception ex)
        {
            StopWindowManagement();
            EnabledBox.IsChecked = false;
            EnabledBox.IsEnabled = false;
            WarningText.Text = "Kunne ikke starte. " + ex.Message;
            StatusText.Text = "Rett feilen og velg Innstillinger → Last inn på nytt.";
            Log("Startup error: " + ex);
        }
    }

    private static LayoutConfiguration FromAreas(AreaLayout layout) =>
        new() { Monitors = [new MonitorLayout { Device = "*", Regions = layout.Areas }] };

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
        else if (message == 0x007E || (message == 0x001A && wParam.ToInt64() == 0x002F)) Dispatcher.BeginInvoke(() =>
        {
            RefreshMonitors();
            var current = monitorInfos.Select(info => info.Device).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = current.Except(displayDevices, StringComparer.OrdinalIgnoreCase).ToArray();
            displayDevices = current;
            manager?.Memory.ReapplyAfterDisplayChange(added);
        });
        return IntPtr.Zero;
    }

    private void RefreshMonitors()
    {
        if (MonitorList is null) return;
        var detected = GetMonitors();
        if (detected is null) { StatusText.Text = "Kunne ikke hente skjermene."; return; }
        updatingMonitors = true;
        monitorInfos.Clear();
        monitorInfos.AddRange(detected.OrderBy(m => m.Monitor.Left).ThenBy(m => m.Monitor.Top));
        MonitorList.Items.Clear();
        for (int i = 0; i < monitorInfos.Count; i++)
        {
            var info = monitorInfos[i];
            var screen = info.Monitor.ToScreenRect();
            var work = info.Work.ToScreenRect();
            var regions = manager?.RegionsFor(info) ?? [];
            MonitorList.Items.Add(new
            {
                Name = $"Skjerm {i + 1}" + ((info.Flags & PrimaryMonitor) != 0 ? "  ·  Primær" : ""),
                Target = $"{screen.Width} × {screen.Height}",
                Details = $"{info.Device}  ·  Posisjon {screen.X}, {screen.Y}\nArbeidsområde {work.Width} × {work.Height}  ·  {regions.Count} regioner",
                Preview = RegionPreview.Thumbnail(work, regions)
            });
        }
        int index = monitorInfos.FindIndex(x => string.Equals(x.Device, selectedDevice, StringComparison.OrdinalIgnoreCase));
        if (index < 0 && monitorInfos.Count > 0 && !resolutionEditor.IsDirty)
            index = Math.Max(0, monitorInfos.FindIndex(info => (info.Flags & PrimaryMonitor) != 0));
        MonitorList.SelectedIndex = index;
        if (index >= 0) MonitorList.ScrollIntoView(MonitorList.Items[index]);
        updatingMonitors = false;
        if (index >= 0) SelectMonitor(index, false);
        else if (!resolutionEditor.IsDirty)
        {
            selectedDevice = null; editorResolution = null; selectedLayoutId = null;
            UpdateLayoutChoices(null); resolutionEditor.LoadResolution(0, 0, null);
        }
        else { selectedDevice = null; StatusText.Text = "Skjermen ble frakoblet. Ulagret oppsett er beholdt i redigereren."; }
    }

    private void MonitorSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (updatingMonitors || manager is null || MonitorList.SelectedIndex < 0) return;
        SelectMonitor(MonitorList.SelectedIndex, true);
    }

    private void SelectMonitor(int index, bool confirmDiscard)
    {
        if (index < 0 || index >= monitorInfos.Count || manager is null) return;
        var monitor = monitorInfos[index]; var screen = monitor.Monitor.ToScreenRect();
        var size = (screen.Width, screen.Height);
        if (editorResolution != size && resolutionEditor.IsDirty)
        {
            if (!confirmDiscard)
            {
                selectedDevice = null;
                updatingMonitors = true; MonitorList.SelectedIndex = -1; updatingMonitors = false;
                StatusText.Text = "Skjermoppløsningen er endret. Ulagret oppsett er beholdt; velg en skjerm for å fortsette.";
                return;
            }
            if (!ConfirmDiscardDraft())
            {
                updatingMonitors = true;
                MonitorList.SelectedIndex = monitorInfos.FindIndex(x => string.Equals(x.Device, selectedDevice, StringComparison.OrdinalIgnoreCase));
                updatingMonitors = false;
                return;
            }
        }
        var previousDevice = selectedDevice;
        selectedDevice = monitor.Device;
        if (editorResolution == size && (resolutionEditor.IsDirty || selectedLayoutId is not null || previousDevice == selectedDevice)) return;
        editorResolution = size;
        var active = manager.ResolutionLayouts.Find(size.Width, size.Height);
        UpdateLayoutChoices(active?.StableId);
        LoadLayoutDraft(active);
    }

    private void UpdateLayoutChoices(Guid? selected)
    {
        if (LayoutChoice is null || LayoutName is null) return;
        updatingLayouts = true;
        LayoutChoice.Items.Clear();
        if (manager is not null && editorResolution is { } size)
        {
            foreach (var layout in manager.ResolutionLayouts.Layouts.Where(x => x.Width == size.Width && x.Height == size.Height))
            {
                var item = new System.Windows.Controls.ComboBoxItem { Content = layout.Name + (layout.IsActive ? " (aktivt)" : ""), Tag = layout.StableId };
                LayoutChoice.Items.Add(item);
                if (layout.StableId == selected) LayoutChoice.SelectedItem = item;
            }
        }
        selectedLayoutId = selected;
        LayoutChoice.IsEnabled = LayoutChoice.HasItems;
        DeleteLayoutButton.IsEnabled = LayoutChoice.SelectedItem is not null;
        LayoutName.IsEnabled = editorResolution is not null;
        updatingLayouts = false;
    }

    private void LoadLayoutDraft(ResolutionLayout? layout)
    {
        if (editorResolution is not { } size) return;
        updatingLayouts = true;
        LayoutName.Text = layout?.Name ?? "Oppsett";
        updatingLayouts = false;
        if (layout is null && manager is not null && selectedDevice is not null)
            layout = ResolutionLayout.CreateDraft(size.Width, size.Height, manager.Configuration.AreasFor(selectedDevice));
        resolutionEditor.LoadResolution(size.Width, size.Height, layout, selectedLayoutId is null);
    }

    private bool ConfirmDiscardDraft() => !resolutionEditor.IsDirty || System.Windows.MessageBox.Show(this,
        "Du har ulagrede endringer. Vil du forkaste dem?", "Ulagret oppsett", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private void LayoutSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (updatingLayouts || manager is null || editorResolution is null
            || (LayoutChoice.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag is not Guid id || selectedLayoutId == id) return;
        if (!ConfirmDiscardDraft()) { UpdateLayoutChoices(selectedLayoutId); return; }
        var layout = manager.ResolutionLayouts.FindById(id);
        if (layout is null) return;
        selectedLayoutId = id;
        DeleteLayoutButton.IsEnabled = true;
        LoadLayoutDraft(layout);
    }

    private void NewLayoutClicked(object sender, RoutedEventArgs e)
    {
        if (manager is null || editorResolution is not { } size) { StatusText.Text = "Velg en skjerm først."; return; }
        if (!ConfirmDiscardDraft()) return;
        var names = manager.ResolutionLayouts.Layouts.Where(x => x.Width == size.Width && x.Height == size.Height)
            .Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int number = 1;
        while (names.Contains($"Oppsett {number}")) number++;
        UpdateLayoutChoices(null);
        resolutionEditor.LoadResolution(size.Width, size.Height, null, true);
        updatingLayouts = true; LayoutName.Text = $"Oppsett {number}"; updatingLayouts = false;
        resolutionEditor.MarkDirty();
    }

    private void LayoutNameChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!updatingLayouts && editorResolution is not null) resolutionEditor.MarkDirty();
    }

    private void SaveResolutionLayout(ResolutionLayout layout)
    {
        if (manager is null) throw new InvalidOperationException("Regionbehandleren er ikke tilgjengelig.");
        var name = LayoutName.Text.Trim();
        if (name.Length == 0) throw new InvalidDataException("Gi oppsettet et navn.");
        if (manager.ResolutionLayouts.Layouts.Any(x => x.StableId != layout.StableId && x.Width == layout.Width &&
            x.Height == layout.Height && string.Equals(x.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Et oppsett med dette navnet finnes allerede for oppløsningen.");
        var updated = manager.ResolutionLayouts.WithActive(layout, name);
        CommitLayouts(updated, layout.StableId);
    }

    private void DeleteLayoutClicked(object sender, RoutedEventArgs e)
    {
        if (manager is null || selectedLayoutId is not Guid id) return;
        var layout = manager.ResolutionLayouts.FindById(id);
        if (layout is null) return;
        var updated = manager.ResolutionLayouts.Without(id);
        var next = updated.Find(layout.Width, layout.Height);
        var target = next is null ? "Reserveoppsettet brukes." : $"«{next.Name}» blir aktivt.";
        if (System.Windows.MessageBox.Show(this,
            $"Slette «{layout.Name}» og forkaste eventuelle endringer? {target} Lagrede vinduskoblinger beholdes.",
            "Slett oppsett", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            CommitLayouts(updated, next?.StableId);
            LoadLayoutDraft(next);
            StatusText.Text = "Oppsettet er slettet. " + target;
        }
        catch (Exception ex) { StatusText.Text = "Kunne ikke slette oppsettet. " + ex.Message; }
    }

    private void CommitLayouts(ResolutionLayouts updated, Guid? selected)
    {
        updated.Save(ResolutionPath);
        manager!.ResolutionLayouts = updated;
        UpdateLayoutChoices(selected);
        RefreshRemembered();
        RefreshMonitors();
        manager.Memory.ReapplyAfterDisplayChange();
    }

    private void ReloadClicked(object sender, RoutedEventArgs e)
    {
        if (manager is null) { StartManagement(); return; }
        try
        {
            var layouts = ReadLayouts();
            fallbackConfiguration = layouts.Config;
            manager.ResolutionLayouts = layouts.Resolutions;
            if (!resolutionEditor.IsDirty) editorResolution = null;
            else UpdateLayoutChoices(selectedLayoutId);
            ApplyAreaLayout(layouts.Fallback);
            manager.Memory.ReapplyAfterDisplayChange();
            RefreshRemembered();
            StatusText.Text = resolutionEditor.IsDirty ? "Oppsett lastet på nytt. Ulagret utkast er beholdt." : "Oppsett lastet på nytt.";
        }
        catch (Exception ex) { StatusText.Text = "Oppsettet er uendret. " + ex.Message; Log("Reload error: " + ex.Message); }
    }

    private void FolderClicked(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dataDirectory) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = "Kunne ikke åpne mappen. " + ex.Message; }
    }

    private void ReapplyClicked(object sender, RoutedEventArgs e) => ReapplyWindows();
    private void RefreshClicked(object sender, RoutedEventArgs e) => RefreshMonitors();
    internal void ReapplyWindows()
    {
        if (manager?.Enabled != true) { StatusText.Text = "Aktiver regioner før vinduer gjenopprettes."; return; }
        manager.Memory.ReapplyAfterDisplayChange();
        StatusText.Text = "Gjenoppretter vinduer til lagrede regioner.";
    }
    private void AreasClicked(object sender, RoutedEventArgs e)
    {
        try { new AreaEditor(AreaLibraryPath, ApplyAreaLayout) { Owner = this }.ShowDialog(); }
        catch (Exception ex) { StatusText.Text = "Kunne ikke åpne oppsett: " + ex.Message; }
    }
    private void ApplyAreaLayout(AreaLayout? layout)
    {
        if (manager is null) return;
        manager.Configuration = layout is not null ? FromAreas(layout) : fallbackConfiguration
            ?? throw new InvalidOperationException("Ingen gyldig konfigurasjon er tilgjengelig.");
        FallbackText.Text = "Aktivt: " + (layout?.Name ?? "layouts.json");
        if (selectedLayoutId is null && !resolutionEditor.IsDirty) editorResolution = null;
        RefreshMonitors();
    }
    private sealed record WindowRow(string Application, string WindowClass, string Target, RegionAssignment? Assignment = null)
    {
        public string Name => Application.StartsWith("exe:", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(Application[4..]) : Application;
        public string Details => $"{Application}\n{WindowClass}\n{Target}";
    }

    private void RefreshRemembered()
    {
        if (manager is null) return;
        var memory = manager.Memory;
        var previous = (RememberedList.SelectedItem as WindowRow);
        var assignment = (RegionAssignmentList.SelectedItem as WindowRow)?.Assignment;
        RememberedList.ItemsSource = memory.Entries.Select(entry => new WindowRow(entry.Application, entry.WindowClass,
            $"{entry.Monitor}   ·   {entry.X:P0}, {entry.Y:P0}   ·   {entry.Width:P0} × {entry.Height:P0}")).ToList();
        RememberedList.SelectedItem = RememberedList.Items.Cast<WindowRow>().FirstOrDefault(row =>
            row.Application == previous?.Application && row.WindowClass == previous.WindowClass);

        RegionAssignmentList.ItemsSource = memory.RegionEntries.Select(entry =>
        {
            var layout = RegionAssignments.LayoutFor(entry, manager.ResolutionLayouts);
            int index = layout?.Root.Regions().ToList().FindIndex(r => r.Id == entry.RegionId) ?? -1;
            var region = index < 0 ? "Mangler region" : $"Region {index + 1}";
            var name = layout is null ? "Ukjent oppsett" : layout.Name + (layout.IsActive ? " (aktivt)" : "");
            return new WindowRow(entry.Application, entry.WindowClass, $"{entry.Width} × {entry.Height}   ·   {name}   ·   {region}", entry);
        }).ToList();
        if (assignment is not null)
            RegionAssignmentList.SelectedItem = RegionAssignmentList.Items.Cast<WindowRow>().FirstOrDefault(row =>
                row.Application == assignment.Application && row.WindowClass == assignment.WindowClass &&
                row.Assignment!.Width == assignment.Width && row.Assignment.Height == assignment.Height &&
                row.Assignment.LayoutId == assignment.LayoutId);
    }

    private void PlacementChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        ForgetPlacement.IsEnabled = RememberedList.SelectedIndex >= 0;

    private void ForgetClicked(object sender, RoutedEventArgs e)
    {
        if (manager is null || RememberedList.SelectedItem is not WindowRow row) { StatusText.Text = "Velg en plassering først."; return; }
        if (System.Windows.MessageBox.Show(this, $"Glem plasseringen og alle regionkoblinger for «{row.Name}»?",
            "Glem vindu", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            if (!ReferenceEquals(RememberedList.SelectedItem, row)) { StatusText.Text = "Listen er endret. Velg plasseringen på nytt."; return; }
            manager.Memory.RemoveAt(RememberedList.SelectedIndex);
            StatusText.Text = "Plasseringen og regionkoblingene er fjernet.";
        }
        catch (Exception ex) { StatusText.Text = "Kunne ikke glemme vinduet. " + ex.Message; }
    }

    private void RegionAssignmentChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (RegionChoice is null) return;
        RegionChoice.Items.Clear();
        RemoveLink.IsEnabled = RegionAssignmentList.SelectedIndex >= 0;
        if (manager is null || (RegionAssignmentList.SelectedItem as WindowRow)?.Assignment is not RegionAssignment entry) return;
        var regions = RegionAssignments.LayoutFor(entry, manager.ResolutionLayouts)?.Root.Regions();
        if (regions is null) return;
        for (int i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            var item = new System.Windows.Controls.ComboBoxItem { Content = $"Region {i + 1} ({region.Bounds.Width:P0} × {region.Bounds.Height:P0})", Tag = region.Id };
            RegionChoice.Items.Add(item);
            if (region.Id == entry.RegionId) RegionChoice.SelectedItem = item;
        }
    }
    private void SetRegionClicked(object sender, RoutedEventArgs e)
    {
        if (manager is null || (RegionChoice.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag is not Guid regionId) { StatusText.Text = "Velg en vinduskobling og en region."; return; }
        try { manager.Memory.SetRegionAt(RegionAssignmentList.SelectedIndex, regionId); manager.Memory.ReapplyAfterDisplayChange(); StatusText.Text = "Regionen er lagret. Det aktive oppsettet brukes ved gjenoppretting."; }
        catch (Exception ex) { StatusText.Text = "Kunne ikke lagre region: " + ex.Message; }
    }
    private void RemoveRegionClicked(object sender, RoutedEventArgs e)
    {
        if (manager is null || RegionAssignmentList.SelectedIndex < 0) { StatusText.Text = "Velg en vinduskobling først."; return; }
        try { manager.Memory.RemoveRegionAt(RegionAssignmentList.SelectedIndex); StatusText.Text = "Regionkoblingen er fjernet. Vinduet kan tildeles på nytt senere."; }
        catch (Exception ex) { StatusText.Text = "Kunne ikke fjerne region: " + ex.Message; }
    }
    private void EnabledChanged(object sender, RoutedEventArgs e)
    {
        if (manager is null) return;
        manager.Enabled = EnabledBox.IsChecked == true;
        UpdateShortcuts();
    }

    private void UpdateShortcuts()
    {
        if (source is null || manager is null) return;
        ReleaseShortcuts();
        var warnings = new List<string>();
        if (manager.Memory.Error is not null) warnings.Add(manager.Memory.Error);
        if (manager.Enabled)
        {
            const uint modifiers = 0x0002 | 0x0001 | 0x4000; // Ctrl + Alt, no repeat
            hotkeyRegistered = RegisterHotKey(source.Handle, RestoreHotkey, modifiers, 0x52);
            placeHotkeyRegistered = RegisterHotKey(source.Handle, PlaceHotkey, modifiers, 0x4D);
            if (!hotkeyRegistered) warnings.Add("Ctrl + Alt + R er opptatt.");
            if (!placeHotkeyRegistered) warnings.Add("Ctrl + Alt + M er opptatt.");
            try { directionHook = new DirectionKeyboardHook(manager, Dispatcher, Log); }
            catch (Exception ex) { warnings.Add("Win + piltast er utilgjengelig. " + ex.Message); }
        }
        StatusText.Text = manager.Enabled ? "Win + piltast flytter et vindu mellom regioner." : "Regionstyring er satt på pause. Snarveiene er frigitt.";
        WarningText.Text = string.Join(" ", warnings);
        Log($"Enabled={manager.Enabled}, restore={hotkeyRegistered}, place={placeHotkeyRegistered}, arrows={directionHook is not null}");
    }

    private void ReleaseShortcuts()
    {
        directionHook?.Dispose();
        directionHook = null;
        if (source is not null && hotkeyRegistered) UnregisterHotKey(source.Handle, RestoreHotkey);
        if (source is not null && placeHotkeyRegistered) UnregisterHotKey(source.Handle, PlaceHotkey);
        hotkeyRegistered = placeHotkeyRegistered = false;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        StopWindowManagement();
        Log("Stopped.");
    }

    private void StopWindowManagement()
    {
        ReleaseShortcuts();
        source?.RemoveHook(WindowMessage);
        source = null;
        if (manager is not null) manager.Memory.Changed -= RefreshRemembered;
        manager?.Dispose();
        manager = null;
    }

    private void Log(string message)
    {
        try { File.AppendAllText(Path.Combine(dataDirectory, "diagnostics.log"), $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}"); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
