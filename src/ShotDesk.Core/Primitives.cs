using System.Globalization;

namespace ShotDesk.Core;

/// <summary>
/// Zweidimensionaler Punkt in kontinuierlichen Koordinaten. Wird je nach Kontext
/// für Bildpixel oder für WPF-Geräteunabhängige Einheiten verwendet.
/// </summary>
public readonly record struct PointD(double X, double Y)
{
    public double DistanceTo(PointD other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}

/// <summary>
/// Achsenparalleles Rechteck mit nicht-negativer Breite und Höhe.
/// </summary>
public readonly record struct RectD
{
    public RectD(double x, double y, double width, double height)
    {
        X = x;
        Y = y;
        Width = double.IsFinite(width) ? Math.Max(0, width) : 0;
        Height = double.IsFinite(height) ? Math.Max(0, height) : 0;
    }

    public static RectD Empty => new(0, 0, 0, 0);

    public double X { get; }

    public double Y { get; }

    public double Width { get; }

    public double Height { get; }

    public double Left => X;

    public double Top => Y;

    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Erzeugt ein normalisiertes Rechteck aus zwei beliebigen Eckpunkten.</summary>
    public static RectD FromPoints(PointD a, PointD b)
    {
        double x = Math.Min(a.X, b.X);
        double y = Math.Min(a.Y, b.Y);
        return new RectD(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    public RectD Inflate(double amount)
    {
        return new RectD(X - amount, Y - amount, Width + (2 * amount), Height + (2 * amount));
    }

    public bool Contains(PointD point)
    {
        return point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;
    }

    /// <summary>Kleinste Hülle, die beide Rechtecke vollständig enthält.</summary>
    public RectD Union(RectD other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        double left = Math.Min(Left, other.Left);
        double top = Math.Min(Top, other.Top);
        double right = Math.Max(Right, other.Right);
        double bottom = Math.Max(Bottom, other.Bottom);
        return new RectD(left, top, right - left, bottom - top);
    }

    /// <summary>Schneidet das Rechteck mit einem anderen Rechteck.</summary>
    public RectD Intersect(RectD other)
    {
        double left = Math.Max(Left, other.Left);
        double top = Math.Max(Top, other.Top);
        double right = Math.Min(Right, other.Right);
        double bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top
            ? Empty
            : new RectD(left, top, right - left, bottom - top);
    }
}

/// <summary>
/// Plattformunabhängige ARGB-Farbe. Die Anwendung konvertiert sie an der
/// WPF-Grenze in <c>System.Windows.Media.Color</c>.
/// </summary>
public readonly record struct ArgbColor(byte A, byte R, byte G, byte B)
{
    public static readonly ArgbColor Black = new(255, 17, 24, 39);
    public static readonly ArgbColor White = new(255, 255, 255, 255);

    public static ArgbColor FromRgb(byte r, byte g, byte b) => new(255, r, g, b);

    /// <summary>
    /// Wählt eine gut lesbare Textfarbe (Weiß oder dunkles Schwarz) für die angegebene
    /// Hintergrundfarbe. Die Entscheidung basiert auf der wahrgenommenen Helligkeit.
    /// </summary>
    public static ArgbColor GetContrastTextColor(ArgbColor background)
    {
        double luminance = (0.299 * background.R) + (0.587 * background.G) + (0.114 * background.B);
        return luminance >= 160 ? Black : White;
    }

    /// <summary>Liefert <c>#AARRGGBB</c> in Großbuchstaben.</summary>
    public string ToHex() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";

    /// <summary>Liefert <c>#RRGGBB</c> in Großbuchstaben (ohne Alpha-Anteil).</summary>
    public string ToRgbHex() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>
    /// Akzeptiert <c>#RGB</c>, <c>#ARGB</c>, <c>#RRGGBB</c> und <c>#AARRGGBB</c>;
    /// das führende Rautezeichen ist optional.
    /// </summary>
    public static bool TryParseHex(string? text, out ArgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        ReadOnlySpan<char> hex = text.AsSpan().Trim();
        if (hex.Length > 0 && hex[0] == '#')
        {
            hex = hex[1..];
        }

        bool shortForm = hex.Length is 3 or 4;
        if (hex.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        int alpha = 255;
        int offset = 0;
        if (hex.Length is 4 or 8)
        {
            if (!TryParseChannel(hex[..(shortForm ? 1 : 2)], shortForm, out alpha))
            {
                return false;
            }

            offset = shortForm ? 1 : 2;
        }

        int channelLength = shortForm ? 1 : 2;
        if (!TryParseChannel(hex.Slice(offset, channelLength), shortForm, out int r) ||
            !TryParseChannel(hex.Slice(offset + channelLength, channelLength), shortForm, out int g) ||
            !TryParseChannel(hex.Slice(offset + (2 * channelLength), channelLength), shortForm, out int b))
        {
            return false;
        }

        color = new ArgbColor((byte)alpha, (byte)r, (byte)g, (byte)b);
        return true;
    }

    private static bool TryParseChannel(ReadOnlySpan<char> part, bool shortForm, out int value)
    {
        if (!byte.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte parsed))
        {
            value = 0;
            return false;
        }

        // #RGB entspricht #RRGGBB: jede Hex-Ziffer wird verdoppelt (0xF -> 0xFF).
        value = shortForm ? (parsed << 4) | parsed : parsed;
        return true;
    }
}
