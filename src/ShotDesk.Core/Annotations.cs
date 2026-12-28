namespace ShotDesk.Core;

/// <summary>
/// Basisklasse aller Zeichenobjekte. Annotationen sind unveränderlich: Änderungen
/// erzeugen über <c>with</c> oder <see cref="Translate"/> neue Instanzen. Dadurch
/// können Undo/Redo-Snapshots lediglich Referenzen aufbewahren.
/// </summary>
public abstract record Annotation
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>
    /// Konservative Begrenzung in Bildpixeln. Für Text ist dies eine Näherung;
    /// die Anwendung verwendet für Treffer und Auswahl die exakte Schriftmessung.
    /// </summary>
    public abstract RectD VisualBounds { get; }

    /// <summary>Verschiebt die Annotation, ohne ihre Identität zu ändern.</summary>
    public abstract Annotation Translate(double dx, double dy);
}

/// <summary>Gerichteter Pfeil von <see cref="Start"/> zur Spitze <see cref="End"/>.</summary>
public sealed record ArrowAnnotation : Annotation
{
    public ArrowAnnotation(PointD start, PointD end, ArgbColor color, double strokeThickness)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(strokeThickness);
        Start = start;
        End = end;
        Color = color;
        StrokeThickness = strokeThickness;
    }

    public PointD Start { get; init; }

    public PointD End { get; init; }

    public ArgbColor Color { get; init; }

    public double StrokeThickness { get; init; }

    public override RectD VisualBounds => ArrowGeometry.GetBounds(Start, End, StrokeThickness);

    public override Annotation Translate(double dx, double dy)
    {
        return this with
        {
            Start = new PointD(Start.X + dx, Start.Y + dy),
            End = new PointD(End.X + dx, End.Y + dy),
        };
    }
}

/// <summary>Rechteckrahmen. <see cref="Rect"/> beschreibt die äußere Kante.</summary>
public sealed record RectangleAnnotation : Annotation
{
    public RectangleAnnotation(RectD rect, ArgbColor color, double strokeThickness)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(strokeThickness);
        Rect = rect;
        Color = color;
        StrokeThickness = strokeThickness;
    }

    public RectD Rect { get; init; }

    public ArgbColor Color { get; init; }

    public double StrokeThickness { get; init; }

    public override RectD VisualBounds => Rect;

    public override Annotation Translate(double dx, double dy)
    {
        return this with { Rect = new RectD(Rect.X + dx, Rect.Y + dy, Rect.Width, Rect.Height) };
    }
}

/// <summary>Mehrzeiliger Text; <see cref="Position"/> ist die linke obere Ecke.</summary>
public sealed record TextAnnotation : Annotation
{
    public TextAnnotation(PointD position, string text, ArgbColor color, double fontSize)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fontSize);
        Position = position;
        Text = text;
        Color = color;
        FontSize = fontSize;
    }

    public PointD Position { get; init; }

    public string Text { get; init; }

    public ArgbColor Color { get; init; }

    public double FontSize { get; init; }

    public override RectD VisualBounds
    {
        get
        {
            // Grobe Näherung als plattformunabhängiger Fallback. Die tatsächliche
            // Breite hängt von Schriftart und Zeichenbreiten ab und wird in der
            // App über AnnotationRenderer.GetExactBounds bestimmt.
            string normalized = Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            int longestLine = lines.Length == 0 ? 0 : lines.Max(line => line.Length);
            double width = Math.Max(1, longestLine * FontSize * 0.58);
            double height = Math.Max(1, lines.Length * FontSize * 1.32);
            return new RectD(Position.X, Position.Y, width, height);
        }
    }

    public override Annotation Translate(double dx, double dy)
    {
        return this with { Position = new PointD(Position.X + dx, Position.Y + dy) };
    }
}
