namespace RegionManager.Core;

/// <summary>A saved window position relative to a monitor's work area.</summary>
public sealed class RememberedWindow
{
    public string Application { get; set; } = "";
    public string WindowClass { get; set; } = "";
    public string Monitor { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    public bool IsValid() => !string.IsNullOrWhiteSpace(Application) && !string.IsNullOrWhiteSpace(WindowClass)
        && !string.IsNullOrWhiteSpace(Monitor) && double.IsFinite(X) && double.IsFinite(Y)
        && double.IsFinite(Width) && double.IsFinite(Height) && X >= -1 && Y >= -1 && X < 1 && Y < 1
        && Width > 0 && Width <= 2 && Height > 0 && Height <= 2 && X + Width > 0 && Y + Height > 0
        && X + Width <= 2 && Y + Height <= 2;

    public static RememberedWindow? Capture(string application, string windowClass, string monitor, ScreenRect bounds, ScreenRect work)
    {
        if (work.Width <= 0 || work.Height <= 0) return null;
        var result = new RememberedWindow { Application = application, WindowClass = windowClass, Monitor = monitor,
            X = (bounds.X - (double)work.X) / work.Width, Y = (bounds.Y - (double)work.Y) / work.Height,
            Width = (double)bounds.Width / work.Width, Height = (double)bounds.Height / work.Height };
        return result.IsValid() ? result : null;
    }

    public ScreenRect? ToScreenRect(ScreenRect work)
    {
        if (!IsValid() || work.Width <= 0 || work.Height <= 0) return null;
        var result = new RelativeRegion { X = X, Y = Y, Width = Width, Height = Height }.ToPixels(work);
        return result.Width > 0 && result.Height > 0 ? result : null;
    }
}
