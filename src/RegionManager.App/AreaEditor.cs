using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RegionManager.Core;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace RegionManager.App;

internal sealed partial class AreaEditor : Window
{
    private readonly string path;
    private readonly AreaLayoutLibrary library;
    private readonly Action<AreaLayout?> apply;
    private readonly List<RelativeRegion> draft = [];
    private Point? start;
    private int selected = -1;
    private bool changing;
    private AreaLayout? editing;

    public AreaEditor(string path, Action<AreaLayout?> apply)
    {
        this.path = path;
        this.apply = apply;
        library = AreaLayoutLibrary.Load(path);
        InitializeComponent();
        layouts.SelectionChanged += (_, _) =>
        {
            if (changing) return;
            if (!CanDiscard()) { changing = true; layouts.SelectedItem = editing; changing = false; return; }
            SelectLayout();
        };
        canvas.SizeChanged += (_, _) => Draw();
        canvas.MouseLeftButtonDown += CanvasDown;
        canvas.MouseMove += CanvasMove;
        canvas.MouseLeftButtonUp += CanvasUp;
        canvas.LostMouseCapture += (_, _) => { start = null; Draw(); };
        RefreshList(library.SelectedName ?? library.Layouts.FirstOrDefault()?.Name);
        if (layouts.SelectedItem is null) NewDraft();
        Closing += (_, e) => { if (!CanDiscard()) e.Cancel = true; };
    }

    private void NewClicked(object sender, RoutedEventArgs e) { if (CanDiscard()) NewDraft(); }
    private void DeleteClicked(object sender, RoutedEventArgs e)
    {
        if (layouts.SelectedItem is AreaLayout layout && System.Windows.MessageBox.Show(this,
            $"Slette «{layout.Name}» og forkaste eventuelle endringer?", "Slett oppsett",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) DeleteLayout();
    }
    private void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (selected < 0 || selected >= draft.Count) return;
        draft.RemoveAt(selected);
        selected = -1;
        Draw();
    }
    private void SaveClicked(object sender, RoutedEventArgs e) => SaveDraft();
    private void UseClicked(object sender, RoutedEventArgs e) => UseLayout();

    private void RefreshList(string? selectedName)
    {
        UpdateActiveLabel();
        changing = true; layouts.ItemsSource = null; layouts.ItemsSource = library.Layouts;
        layouts.SelectedItem = library.Layouts.FirstOrDefault(x => string.Equals(x.Name, selectedName, StringComparison.OrdinalIgnoreCase));
        changing = false; SelectLayout();
    }
    private void SelectLayout()
    {
        if (changing || layouts.SelectedItem is not AreaLayout layout) return;
        editing = layout;
        name.Text = layout.Name; draft.Clear();
        draft.AddRange(layout.Areas.Select(a => new RelativeRegion { X = a.X, Y = a.Y, Width = a.Width, Height = a.Height }));
        selected = -1; Draw();
        message.Text = string.Equals(library.SelectedName, layout.Name, StringComparison.OrdinalIgnoreCase) ? "Dette oppsettet er aktivt." : "Velg Bruk oppsett for å aktivere.";
    }
    private void NewDraft() { changing = true; layouts.SelectedItem = null; changing = false; editing = null; name.Text = ""; draft.Clear(); selected = -1; Draw(); message.Text = "Tegn ett eller flere områder og gi oppsettet et navn."; }
    private void Draw()
    {
        canvas.Children.Clear();
        foreach (int i in Enumerable.Range(0, draft.Count).Where(i => i != selected).Concat(selected >= 0 && selected < draft.Count ? new[] { selected } : []))
        {
            var area = draft[i];
            var rect = new Rect(area.X * canvas.ActualWidth, area.Y * canvas.ActualHeight,
                area.Width * canvas.ActualWidth, area.Height * canvas.ActualHeight);
            RegionPreview.Draw(canvas, rect, i + 1, i == selected, area.Width, area.Height);
        }
    }
    private void CanvasDown(object sender, MouseButtonEventArgs e) { start = e.GetPosition(canvas); canvas.CaptureMouse(); }
    private void CanvasMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (start is null || e.LeftButton != MouseButtonState.Pressed || canvas.ActualWidth <= 0 || canvas.ActualHeight <= 0) return;
        var end = e.GetPosition(canvas);
        var area = DragArea(start.Value, end);
        Draw();
        if (area is null) return;
        var preview = new Rectangle
        {
            Width = area.Width * canvas.ActualWidth, Height = area.Height * canvas.ActualHeight,
            Fill = new SolidColorBrush(Color.FromArgb(90, 123, 116, 240)), Stroke = Brushes.MidnightBlue,
            StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false
        };
        Canvas.SetLeft(preview, area.X * canvas.ActualWidth);
        Canvas.SetTop(preview, area.Y * canvas.ActualHeight);
        canvas.Children.Add(preview);
    }
    private RelativeRegion? DragArea(Point origin, Point end) => AreaLayouts.FromDrag(
        origin.X / canvas.ActualWidth, origin.Y / canvas.ActualHeight,
        end.X / canvas.ActualWidth, end.Y / canvas.ActualHeight, draft);

    private void CanvasUp(object sender, MouseButtonEventArgs e)
    {
        if (start is null || canvas.ActualWidth <= 0 || canvas.ActualHeight <= 0) return;
        var end = e.GetPosition(canvas); var origin = start.Value; start = null; canvas.ReleaseMouseCapture();
        double x1 = Math.Clamp(origin.X / canvas.ActualWidth, 0, 1), y1 = Math.Clamp(origin.Y / canvas.ActualHeight, 0, 1);
        double x2 = Math.Clamp(end.X / canvas.ActualWidth, 0, 1), y2 = Math.Clamp(end.Y / canvas.ActualHeight, 0, 1);
        if (Math.Abs(x2 - x1) < .01 || Math.Abs(y2 - y1) < .01)
            selected = AreaLayouts.SelectAt(draft, x2, y2, selected);
        else
        {
            var area = DragArea(origin, end);
            if (area is not null) { draft.Add(area); selected = draft.Count - 1; }
        }
        Draw();
    }
    private void SaveDraft()
    {
        var layout = new AreaLayout { Name = name.Text.Trim(), Areas = draft.Select(a => new RelativeRegion { X = a.X, Y = a.Y, Width = a.Width, Height = a.Height }).ToList() };
        if (!layout.IsValid()) { message.Text = "Gi oppsettet et navn og tegn minst ett område."; return; }
        var existing = library.Layouts.FirstOrDefault(x => string.Equals(x.Name, layout.Name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null && !ReferenceEquals(existing, layouts.SelectedItem)) { message.Text = "Et oppsett med dette navnet finnes allerede."; return; }
        var previousName = (layouts.SelectedItem as AreaLayout)?.Name;
        var updated = new AreaLayoutLibrary { Layouts = library.Layouts.ToList(), SelectedName = library.SelectedName };
        if (layouts.SelectedItem is AreaLayout previous)
        {
            int index = updated.Layouts.IndexOf(previous);
            updated.Layouts[index] = layout;
        }
        else updated.Layouts.Add(layout);
        if (string.Equals(updated.SelectedName, previousName, StringComparison.OrdinalIgnoreCase) && previousName is not null) updated.SelectedName = layout.Name;
        try { Commit(updated); RefreshList(layout.Name); if (library.SelectedName == layout.Name) apply(layout); message.Text = "Oppsettet er lagret."; }
        catch (Exception ex) { message.Text = "Kunne ikke lagre: " + ex.Message; }
    }
    private void DeleteLayout()
    {
        if (layouts.SelectedItem is not AreaLayout layout) return;
        var updated = new AreaLayoutLibrary { Layouts = library.Layouts.ToList(), SelectedName = library.SelectedName };
        updated.Layouts.Remove(layout);
        bool active = string.Equals(library.SelectedName, layout.Name, StringComparison.OrdinalIgnoreCase);
        if (active) updated.SelectedName = null;
        try { Commit(updated); if (active) apply(null); RefreshList(null); NewDraft(); message.Text = "Oppsettet er slettet."; }
        catch (Exception ex) { message.Text = "Kunne ikke slette: " + ex.Message; }
    }
    private void UseLayout()
    {
        if (layouts.SelectedItem is not AreaLayout layout) { message.Text = "Lagre og velg et oppsett først."; return; }
        if (!DraftMatches(layout)) { message.Text = "Lagre endringene før du tar oppsettet i bruk."; return; }
        var updated = new AreaLayoutLibrary { Layouts = library.Layouts.ToList(), SelectedName = layout.Name };
        try { Commit(updated); apply(layout); message.Text = "Oppsettet er aktivt."; }
        catch (Exception ex) { message.Text = "Kunne ikke aktivere: " + ex.Message; }
    }
    private bool DraftMatches(AreaLayout layout) => name.Text.Trim() == layout.Name
        && draft.Count == layout.Areas.Count
        && draft.Zip(layout.Areas).All(pair => pair.First.X == pair.Second.X && pair.First.Y == pair.Second.Y
            && pair.First.Width == pair.Second.Width && pair.First.Height == pair.Second.Height);
    private bool CanDiscard()
    {
        bool dirty = editing is null ? !string.IsNullOrWhiteSpace(name.Text) || draft.Count != 0 : !DraftMatches(editing);
        return !dirty || System.Windows.MessageBox.Show(this, "Du har ulagrede endringer. Vil du forkaste dem?", "Ulagret oppsett", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }
    private void Commit(AreaLayoutLibrary updated)
    {
        updated.Save(path);
        library.Layouts = updated.Layouts;
        library.SelectedName = updated.SelectedName;
        UpdateActiveLabel();
    }
    private void UpdateActiveLabel() => activeLabel.Text = library.SelectedName is null
        ? "Aktivt: layouts.json" : $"Aktivt: {library.SelectedName}";
}
