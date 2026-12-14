using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RegionManager.Core;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;

namespace RegionManager.App;

internal static class RegionPreview
{
    private static readonly SolidColorBrush Accent = new(Color.FromRgb(81, 70, 216));
    private static readonly SolidColorBrush Ink = new(Color.FromRgb(62, 64, 133));
    private static readonly SolidColorBrush Edge = new(Color.FromRgb(174, 181, 227));
    private static readonly SolidColorBrush Tile = new(Color.FromRgb(224, 228, 252));

    public static Canvas Thumbnail(ScreenRect work, IReadOnlyList<ScreenRect> regions)
    {
        var canvas = new Canvas { Width = 50, Height = 30, Background = Edge, ClipToBounds = true };
        if (work.Width <= 0 || work.Height <= 0) return canvas;
        foreach (var r in regions)
        {
            var tile = new Border
            {
                Width = Math.Max(0, r.Width * canvas.Width / work.Width - 2),
                Height = Math.Max(0, r.Height * canvas.Height / work.Height - 2),
                CornerRadius = new CornerRadius(2), Background = Accent
            };
            Canvas.SetLeft(tile, (r.X - work.X) * canvas.Width / work.Width + 1);
            Canvas.SetTop(tile, (r.Y - work.Y) * canvas.Height / work.Height + 1);
            canvas.Children.Add(tile);
        }
        return canvas;
    }

    public static void Draw(Canvas canvas, Rect rect, int number, bool selected, double width, double height)
    {
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (rect.Width >= 32 && rect.Height >= 32)
        {
            var large = rect.Width >= 118 && rect.Height >= 86;
            label.Children.Add(new TextBlock
            {
                Text = number.ToString(), FontSize = large ? 28 : 14, FontWeight = FontWeights.SemiBold,
                Foreground = selected ? Brushes.White : Ink, TextAlignment = TextAlignment.Center
            });
            if (large)
                label.Children.Add(new TextBlock
                {
                    Text = $"{width:P0} × {height:P0}", FontSize = 12, Margin = new Thickness(0, 4, 0, 0),
                    Foreground = selected ? Brushes.White : Ink, TextAlignment = TextAlignment.Center
                });
        }
        var tile = new Border
        {
            Width = Math.Max(0, rect.Width - 6), Height = Math.Max(0, rect.Height - 6),
            CornerRadius = new CornerRadius(9), Background = selected ? Accent : Tile,
            BorderBrush = selected ? Ink : Edge, BorderThickness = new Thickness(1),
            IsHitTestVisible = false, Child = label, ClipToBounds = true
        };
        Canvas.SetLeft(tile, rect.Left + 3);
        Canvas.SetTop(tile, rect.Top + 3);
        canvas.Children.Add(tile);
    }
}
