namespace RegionManager.Core;

/// <summary>A rectangle in physical screen pixels.</summary>
public readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    public long IntersectionArea(ScreenRect other)
    {
        long width = Math.Max(0L, Math.Min((long)X + Width, (long)other.X + other.Width) - Math.Max(X, other.X));
        long height = Math.Max(0L, Math.Min((long)Y + Height, (long)other.Y + other.Height) - Math.Max(Y, other.Y));
        return width * height;
    }
}
