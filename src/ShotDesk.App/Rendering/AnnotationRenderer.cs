using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotDesk.Core;

namespace ShotDesk.App.Rendering;

/// <summary>
/// Zeichnet Annotationen sowohl in die Bildschirmvorschau (mit Zoomfaktor) als auch
/// in das finale, pixelgenaue Kompositionsbild (Zoomfaktor 1). Alle Maße der Modelle
/// sind Bildpixel; der Zoom wird explizit auf Koordinaten, Linien und Schriftgrößen
/// angewendet, damit Text auch bei starker Vergrößerung scharf bleibt.
/// </summary>
public static class AnnotationRenderer
{
    private static readonly Typeface TextTypeface = new(
        new FontFamily("Segoe UI"),
        FontStyles.Normal,
        FontWeights.SemiBold,
        FontStretches.Normal);

    public static Color ToColor(ArgbColor color) => Color.FromArgb(color.A, color.R, color.G, color.B);

    public static SolidColorBrush ToBrush(ArgbColor color)
    {
        var brush = new SolidColorBrush(ToColor(color));
        brush.Freeze();
        return brush;
    }

    /// <summary>Zeichnet eine Annotation mit dem angegebenen Skalierungsfaktor.</summary>
    public static void Draw(DrawingContext dc, Annotation annotation, double scale = 1.0, double pixelsPerDip = 1.0)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(annotation);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerDip);

        switch (annotation)
        {
            case ArrowAnnotation arrow:
                DrawArrow(dc, arrow, scale);
                break;
            case LineAnnotation line:
                DrawLine(dc, line, scale);
                break;
            case RectangleAnnotation rectangle:
                DrawRectangle(dc, rectangle, scale);
                break;
            case EllipseAnnotation ellipse:
                DrawEllipse(dc, ellipse, scale);
                break;
            case NumberAnnotation number:
                DrawNumber(dc, number, scale, pixelsPerDip);
                break;
            case TextAnnotation text:
                DrawText(dc, text, scale, pixelsPerDip);
                break;
            default:
                throw new NotSupportedException($"Der Annotationstyp „{annotation.GetType().Name}“ wird nicht unterstützt.");
        }
    }

    /// <summary>
    /// Genaue Begrenzung in Bildpixeln. Für Text wird die tatsächliche WPF-Schriftmessung
    /// verwendet, sodass Auswahlrahmen und Trefferbereiche zum sichtbaren Text passen.
    /// </summary>
    public static RectD GetExactBounds(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        switch (annotation)
        {
            case ArrowAnnotation arrow:
                return ArrowGeometry.GetBounds(arrow.Start, arrow.End, arrow.StrokeThickness);
            case LineAnnotation line:
                return LineAnnotationGeometry.GetBounds(line.Start, line.End, line.StrokeThickness);
            case RectangleAnnotation rectangle:
                return rectangle.Rect;
            case EllipseAnnotation ellipse:
                return ellipse.Rect;
            case NumberAnnotation number:
                return NumberBadgeGeometry.GetBounds(number.Center, number.FontSize, number.Number);
            case TextAnnotation text:
                FormattedText formatted = CreateFormattedText(text, scale: 1.0, pixelsPerDip: 1.0);
                return new RectD(text.Position.X, text.Position.Y, Math.Max(1, formatted.WidthIncludingTrailingWhitespace), Math.Max(1, formatted.Height));
            default:
                throw new NotSupportedException($"Der Annotationstyp „{annotation.GetType().Name}“ wird nicht unterstützt.");
        }
    }

    /// <summary>Erstellt ein <see cref="FormattedText"/>-Objekt mit dem Stil der Textannotation.</summary>
    public static FormattedText CreateFormattedText(TextAnnotation text, double scale, double pixelsPerDip)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerDip);

        return new FormattedText(
            text.Text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            TextTypeface,
            text.FontSize * scale,
            ToBrush(text.Color),
            pixelsPerDip)
        {
            Trimming = TextTrimming.None,
        };
    }

    /// <summary>
    /// Erstellt den Schriftzug einer Nummern-Plakette. Die Schriftgröße ist gegenüber der
    /// Annotationsgröße leicht verkleinert, damit die Ziffern sicher in den Kreis passen.
    /// </summary>
    public static FormattedText CreateNumberText(NumberAnnotation number, double scale, double pixelsPerDip)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerDip);

        string label = number.Number.ToString(CultureInfo.InvariantCulture);
        return new FormattedText(
            label,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            TextTypeface,
            number.FontSize * 0.9 * scale,
            ToBrush(ArgbColor.GetContrastTextColor(number.Color)),
            pixelsPerDip)
        {
            Trimming = TextTrimming.None,
        };
    }

    /// <summary>
    /// Rendert den Screenshot und alle Annotationen pixelgenau (96 DPI, 1 Pixel = 1 Einheit)
    /// in ein eingefrorenes Pbgra32-Bitmap. Die Komposition läuft über den unabhängigen
    /// <see cref="SoftwareCompositor"/> und ist daher nicht auf eine aktive WPF-GPU-Pipeline
    /// oder einen sichtbaren Desktop angewiesen.
    /// </summary>
    public static BitmapSource Compose(BitmapSource screenshot, IEnumerable<Annotation> annotations)
    {
        return SoftwareCompositor.Compose(screenshot, annotations);
    }

    private static void DrawArrow(DrawingContext dc, ArrowAnnotation arrow, double scale)
    {
        ArrowHead head = ArrowGeometry.ComputeHead(arrow.Start, arrow.End, arrow.StrokeThickness);
        if (head.Tip == head.Left && head.Left == head.Right)
        {
            return;
        }

        SolidColorBrush brush = ToBrush(arrow.Color);
        double thickness = Math.Max(0.6, arrow.StrokeThickness * scale);
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Flat,
            DashCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();

        // Der Schaft reicht bis zur Spitze; die gefüllte Spitze liegt darüber.
        dc.DrawLine(pen, ScalePoint(arrow.Start, scale), ScalePoint(arrow.End, scale));

        var triangle = new StreamGeometry();
        using (StreamGeometryContext context = triangle.Open())
        {
            context.BeginFigure(ScalePoint(head.Tip, scale), isFilled: true, isClosed: true);
            context.LineTo(ScalePoint(head.Left, scale), isStroked: false, isSmoothJoin: false);
            context.LineTo(ScalePoint(head.Right, scale), isStroked: false, isSmoothJoin: false);
        }

        triangle.Freeze();
        dc.DrawGeometry(brush, null, triangle);
    }

    private static void DrawLine(DrawingContext dc, LineAnnotation line, double scale)
    {
        var pen = new Pen(ToBrush(line.Color), Math.Max(0.6, line.StrokeThickness * scale))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            DashCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        dc.DrawLine(pen, ScalePoint(line.Start, scale), ScalePoint(line.End, scale));
    }

    private static void DrawRectangle(DrawingContext dc, RectangleAnnotation rectangle, double scale)
    {
        RectD rect = rectangle.Rect;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        // Die Kontur wird vollständig innerhalb der Modellgrenzen gezeichnet, damit
        // das Rechteck an Bildrändern nicht abgeschnitten wird.
        double thicknessInImage = Math.Min(rectangle.StrokeThickness, Math.Min(rect.Width, rect.Height));
        double inset = thicknessInImage / 2;
        double width = Math.Max(0, rect.Width - thicknessInImage);
        double height = Math.Max(0, rect.Height - thicknessInImage);

        var brush = ToBrush(rectangle.Color);
        var pen = new Pen(brush, Math.Max(0.6, thicknessInImage * scale))
        {
            LineJoin = PenLineJoin.Miter,
            MiterLimit = 4,
        };
        pen.Freeze();

        var drawRect = new Rect(
            (rect.X + inset) * scale,
            (rect.Y + inset) * scale,
            width * scale,
            height * scale);
        dc.DrawRectangle(null, pen, drawRect);
    }

    private static void DrawEllipse(DrawingContext dc, EllipseAnnotation ellipse, double scale)
    {
        RectD rect = ellipse.Rect;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        // Wie beim Rechteck liegt die Kontur vollständig innerhalb der Modellgrenzen.
        double thicknessInImage = Math.Min(ellipse.StrokeThickness, Math.Min(rect.Width, rect.Height));
        var pen = new Pen(ToBrush(ellipse.Color), Math.Max(0.6, thicknessInImage * scale));
        pen.Freeze();

        double radiusX = Math.Max(0, (rect.Width - thicknessInImage) / 2) * scale;
        double radiusY = Math.Max(0, (rect.Height - thicknessInImage) / 2) * scale;
        var center = new Point(
            (rect.X + (rect.Width / 2)) * scale,
            (rect.Y + (rect.Height / 2)) * scale);
        dc.DrawEllipse(null, pen, center, radiusX, radiusY);
    }

    private static void DrawNumber(DrawingContext dc, NumberAnnotation number, double scale, double pixelsPerDip)
    {
        double radius = NumberBadgeGeometry.GetDiameter(number.FontSize, number.Number) / 2 * scale;
        var center = ScalePoint(number.Center, scale);
        dc.DrawEllipse(ToBrush(number.Color), null, center, radius, radius);

        FormattedText formatted = CreateNumberText(number, scale, pixelsPerDip);
        double textSize = number.FontSize * 0.9 * scale;
        // Ziffern werden optisch über ihre Versalhöhe zentriert, nicht über die Zeilenhöhe.
        double x = center.X - (formatted.Width / 2);
        double y = center.Y - (formatted.Baseline - (textSize * 0.36));
        dc.DrawText(formatted, new Point(x, y));
    }

    private static void DrawText(DrawingContext dc, TextAnnotation text, double scale, double pixelsPerDip)
    {
        if (string.IsNullOrEmpty(text.Text))
        {
            return;
        }

        FormattedText formatted = CreateFormattedText(text, scale, pixelsPerDip);
        dc.DrawText(formatted, new Point(text.Position.X * scale, text.Position.Y * scale));
    }

    private static Point ScalePoint(PointD point, double scale) => new(point.X * scale, point.Y * scale);
}
