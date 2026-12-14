using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RegionManager.Core;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;
using UserControl = System.Windows.Controls.UserControl;

namespace RegionManager.App;

/// <summary>Edits one resolution's split tree; changes remain a draft until applied.</summary>
internal sealed partial class ResolutionEditor : UserControl
{
    private readonly List<(SplitNode Node, Rect Parent, double Position)> handles = [];
    private ResolutionLayout? draft;
    private Guid? selectedRegion;
    private Guid? selectedSplit;
    private (SplitNode Node, Rect Parent, double Position)? dragging;
    private Rect screenPreview = Rect.Empty;
    private bool isNew;
    public event Action? DiscardRequested;
    public bool IsDirty { get; private set; }
    public event Action<ResolutionLayout>? ApplyRequested;

    public void MarkDirty()
    {
        if (draft is null) return;
        IsDirty = true;
        status.Text = "Ulagrede endringer.";
        UpdateSummary();
    }

    public ResolutionEditor()
    {
        InitializeComponent();
        canvas.SizeChanged += (_, _) => Draw();
        canvas.MouseLeftButtonDown += OnDown; canvas.MouseMove += OnMove; canvas.MouseLeftButtonUp += OnUp;
        canvas.LostMouseCapture += (_, _) => dragging = null;
        LoadResolution(0, 0, null);
    }

    public void LoadResolution(int width, int height, ResolutionLayout? existing, bool showAsDraft = false)
    {
        dragging = null;
        isNew = showAsDraft || existing is null;
        selectedRegion = selectedSplit = null;
        IsDirty = false;
        if (width <= 0 || height <= 0) { draft = null; title.Text = "Velg en skjerm"; status.Text = ""; Draw(); return; }
        draft = existing is null ? new ResolutionLayout { Width = width, Height = height }
            : existing.Copy();
        draft.Validate();
        selectedRegion = draft.Root.Regions()[0].Id;
        title.Text = $"{width} × {height}";
        status.Text = "Velg en region for å dele den. Dra en skillelinje for å endre størrelsen.";
        Draw();
    }

    private void DiscardClicked(object sender, RoutedEventArgs e) => DiscardRequested?.Invoke();
    private void VerticalClicked(object sender, RoutedEventArgs e) => Split(SplitAxis.Vertical);
    private void HorizontalClicked(object sender, RoutedEventArgs e) => Split(SplitAxis.Horizontal);
    private void RemoveClicked(object sender, RoutedEventArgs e) => RemoveSplit();
    private void SaveClicked(object sender, RoutedEventArgs e) => Apply();

    private void Split(SplitAxis axis)
    {
        if (draft is null || selectedRegion is null || !draft.Root.Split(selectedRegion.Value, axis)) { status.Text = "Velg et felt først."; return; }
        selectedRegion = null; selectedSplit = null; IsDirty = true; status.Text = "Ulagrede endringer. Velg et felt for å dele videre."; Draw();
    }
    private void RemoveSplit()
    {
        if (draft is null || selectedSplit is null) { status.Text = "Velg en skillelinje først."; return; }
        var split = FindNode(draft.Root, selectedSplit.Value);
        if (split is null || split.IsLeaf) { status.Text = "Velg en skillelinje først."; return; }
        if ((!split.First!.IsLeaf || !split.Second!.IsLeaf) && System.Windows.MessageBox.Show(
            "Dette fjerner også alle delinger i denne regionen. Vil du fortsette?", "Fjern deling", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (!draft.Root.RemoveSplit(selectedSplit.Value)) return;
        selectedRegion = split.Id; selectedSplit = null; IsDirty = true; status.Text = "Ulagrede endringer."; Draw();
    }
    private static SplitNode? FindNode(SplitNode node, Guid id) => node.Id == id ? node
        : (node.First is null ? null : FindNode(node.First, id)) ?? (node.Second is null ? null : FindNode(node.Second, id));
    private void Apply()
    {
        if (draft is null) return;
        try
        {
            draft.Validate();
            if (ApplyRequested is null) throw new InvalidOperationException("Ingen lagringstjeneste er tilgjengelig.");
            ApplyRequested(draft);
            draft.IsActive = true;
            isNew = IsDirty = false;
            status.Text = "Oppsettet er lagret og aktivt.";
            UpdateSummary();
        }
        catch (Exception ex) { status.Text = "Kunne ikke lagre: " + ex.Message; }
    }
    private void UpdateSummary()
    {
        discard.Visibility = IsDirty ? Visibility.Visible : Visibility.Collapsed;
        var count = draft is null ? 0 : handles.Count + 1;
        var state = IsDirty ? "Ulagret" : isNew ? "Utkast" : draft?.IsActive == true ? "Aktivt" : "Lagret";
        summary.Text = count == 0 ? "" : $"{state}   ·   " + (count == 1 ? "1 region" : $"{count} regioner");
    }

    private void Draw()
    {
        save.IsEnabled = draft is not null;
        vertical.IsEnabled = horizontal.IsEnabled = selectedRegion is not null;
        remove.IsEnabled = selectedSplit is not null;
        canvas.Children.Clear(); handles.Clear();
        screenPreview = Rect.Empty;
        if (draft is null || canvas.ActualWidth <= 0 || canvas.ActualHeight <= 0) { UpdateSummary(); return; }
        var scale = Math.Min(canvas.ActualWidth / draft.Width, canvas.ActualHeight / draft.Height);
        var width = draft.Width * scale; var height = draft.Height * scale;
        screenPreview = new Rect((canvas.ActualWidth - width) / 2, (canvas.ActualHeight - height) / 2, width, height);
        int regionNumber = 0;
        DrawNode(draft.Root, screenPreview, ref regionNumber);
        UpdateSummary();
    }
    private void DrawNode(SplitNode node, Rect rect, ref int regionNumber)
    {
        if (node.IsLeaf)
        {
            RegionPreview.Draw(canvas, rect, ++regionNumber, node.Id == selectedRegion,
                rect.Width / screenPreview.Width, rect.Height / screenPreview.Height);
            return;
        }
        bool vertical = node.Axis == SplitAxis.Vertical;
        var distance = (vertical ? rect.Width : rect.Height) * node.Ratio;
        handles.Add((node, rect, vertical ? rect.X + distance : rect.Y + distance));
        if (vertical)
        {
            DrawNode(node.First!, new Rect(rect.X, rect.Y, distance, rect.Height), ref regionNumber);
            DrawNode(node.Second!, new Rect(rect.X + distance, rect.Y, rect.Width - distance, rect.Height), ref regionNumber);
        }
        else
        {
            DrawNode(node.First!, new Rect(rect.X, rect.Y, rect.Width, distance), ref regionNumber);
            DrawNode(node.Second!, new Rect(rect.X, rect.Y + distance, rect.Width, rect.Height - distance), ref regionNumber);
        }
        double length = Math.Min(36, vertical ? rect.Height : rect.Width);
        var grip = new Rectangle
        {
            Width = vertical ? 5 : length, Height = vertical ? length : 5, RadiusX = 2, RadiusY = 2,
            Fill = node.Id == selectedSplit ? Brushes.DarkOrange : Brushes.SlateGray, IsHitTestVisible = false
        };
        Canvas.SetLeft(grip, rect.X + (vertical ? distance : rect.Width / 2) - grip.Width / 2);
        Canvas.SetTop(grip, rect.Y + (vertical ? rect.Height / 2 : distance) - grip.Height / 2);
        canvas.Children.Add(grip);
    }
    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (draft is null) return;
        var p = e.GetPosition(canvas);
        var handle = HandleAt(p);
        if (handle.Node is not null) { dragging = handle; selectedSplit = handle.Node.Id; selectedRegion = null; status.Text = "Dra skillelinjen eller velg Fjern deling."; canvas.CaptureMouse(); Draw(); return; }
        if (screenPreview.IsEmpty || !screenPreview.Contains(p)) return;
        var x = (p.X - screenPreview.X) / screenPreview.Width; var y = (p.Y - screenPreview.Y) / screenPreview.Height;
        var regions = draft.Root.Regions();
        var index = regions.ToList().FindIndex(a => x >= a.Bounds.X && x <= a.Bounds.X + a.Bounds.Width && y >= a.Bounds.Y && y <= a.Bounds.Y + a.Bounds.Height);
        selectedRegion = index >= 0 ? regions[index].Id : null;
        if (index >= 0) status.Text = $"Region {index + 1} er valgt." + (IsDirty ? " Ulagrede endringer." : "");
        selectedSplit = null; Draw();
    }
    private (SplitNode Node, Rect Parent, double Position) HandleAt(Point point) =>
        handles.LastOrDefault(h => h.Parent.Contains(point)
            && Math.Abs((h.Node.Axis == SplitAxis.Vertical ? point.X : point.Y) - h.Position) <= 6);

    private void OnMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        canvas.Cursor = (dragging ?? HandleAt(e.GetPosition(canvas))).Node?.Axis switch
        {
            SplitAxis.Vertical => System.Windows.Input.Cursors.SizeWE,
            SplitAxis.Horizontal => System.Windows.Input.Cursors.SizeNS,
            _ => System.Windows.Input.Cursors.Hand
        };
        if (draft is null || dragging is null || e.LeftButton != MouseButtonState.Pressed) return;
        MoveDivider(e.GetPosition(canvas));
    }
    private void MoveDivider(Point p)
    {
        if (draft is null || dragging is null) return;
        var h = dragging.Value;
        var ratio = h.Node.Axis == SplitAxis.Vertical
            ? SplitGeometry.RatioFromPointer(p.X, h.Parent.X, h.Parent.Width)
            : SplitGeometry.RatioFromPointer(p.Y, h.Parent.Y, h.Parent.Height);
        if (ratio is double value && value != h.Node.Ratio && draft.Root.SetRatio(h.Node.Id, value)) { IsDirty = true; status.Text = "Ulagrede endringer."; Draw(); }
    }
    private void OnUp(object sender, MouseButtonEventArgs e) { if (dragging is null) return; dragging = null; canvas.ReleaseMouseCapture(); }
}
