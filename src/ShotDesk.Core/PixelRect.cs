namespace ShotDesk.Core;

/// <summary>
/// Ganzzahliges Pixelrechteck. Die Umwandlung aus einer Mausauswahl rundet
/// links/oben ab und rechts/unten auf, damit kein sichtbarer Pixel verloren geht.
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public static PixelRect Empty => new(0, 0, 0, 0);

    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>
    /// Wandelt eine Auswahl in Bildpixel um und beschneidet sie an den Bildrändern.
    /// </summary>
    public static PixelRect FromSelection(
        PointD a,
        PointD b,
        int imageWidth,
        int imageHeight,
        int minimumSize = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageHeight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumSize);

        double left = Math.Clamp(Math.Min(a.X, b.X), 0, imageWidth);
        double top = Math.Clamp(Math.Min(a.Y, b.Y), 0, imageHeight);
        double right = Math.Clamp(Math.Max(a.X, b.X), 0, imageWidth);
        double bottom = Math.Clamp(Math.Max(a.Y, b.Y), 0, imageHeight);

        int x = (int)Math.Floor(left);
        int y = (int)Math.Floor(top);
        int x2 = (int)Math.Ceiling(right);
        int y2 = (int)Math.Ceiling(bottom);

        int width = Math.Max(0, Math.Min(imageWidth, x2) - x);
        int height = Math.Max(0, Math.Min(imageHeight, y2) - y);
        if (width < minimumSize || height < minimumSize)
        {
            return Empty;
        }

        return new PixelRect(x, y, width, height);
    }
}
