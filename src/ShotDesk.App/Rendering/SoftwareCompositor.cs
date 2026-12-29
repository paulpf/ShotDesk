using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotDesk.Core;

namespace ShotDesk.App.Rendering;

/// <summary>
/// Software-Rasterizer für die finale Bildkomposition (Speichern und Zwischenablage).
/// Er benötigt – anders als <see cref="RenderTargetBitmap"/> – keinen aktiven Desktop,
/// keine GPU und keine laufende WPF-Rendering-Pipeline. Dadurch funktioniert das
/// Exportieren auch in getrennten RDP-Sitzungen, VMs und Testumgebungen zuverlässig.
/// </summary>
/// <remarks>
/// Gearbeitet wird direkt auf einem Pbgra32-Pixelpuffer (B, G, R, A; vormultipliziert).
/// Vektorgrafik wird per Scanline-Verfahren mit analytischer horizontaler Abdeckung und
/// mehreren vertikalen Stichproben geglättet. Text wird über die Schriftumrisse von
/// <see cref="FormattedText.BuildGeometry"/> gerastert, sodass die Metriken exakt den
/// in der Vorschau verwendeten entsprechen.
/// </remarks>
internal static class SoftwareCompositor
{
    private const int ShapeVerticalSamples = 8;
    private const int TextVerticalSamples = 16;
    private const double TextFlatteningTolerance = 0.08;
    private const int ArrowCapSegments = 16;

    public static BitmapSource Compose(BitmapSource screenshot, IEnumerable<Annotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        ArgumentNullException.ThrowIfNull(annotations);

        int width = screenshot.PixelWidth;
        int height = screenshot.PixelHeight;
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentException("Der Screenshot hat keine gültigen Abmessungen.", nameof(screenshot));
        }

        int stride = checked(width * 4);
        byte[] pixels = CopyToPbgra32(screenshot, stride);

        foreach (Annotation annotation in annotations)
        {
            RasterizeAnnotation(pixels, width, height, annotation);
        }

        BitmapSource result = BitmapSource.Create(
            width,
            height,
            96,
            96,
            PixelFormats.Pbgra32,
            palette: null,
            pixels,
            stride);
        result.Freeze();
        return result;
    }

    private static byte[] CopyToPbgra32(BitmapSource screenshot, int stride)
    {
        int byteCount = checked(stride * screenshot.PixelHeight);
        var pixels = new byte[byteCount];

        BitmapSource source = screenshot;
        if (screenshot.Format != PixelFormats.Pbgra32)
        {
            var converted = new FormatConvertedBitmap(screenshot, PixelFormats.Pbgra32, destinationPalette: null, alphaThreshold: 0);
            source = converted;
        }

        source.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    private static void RasterizeAnnotation(byte[] pixels, int width, int height, Annotation annotation)
    {
        switch (annotation)
        {
            case ArrowAnnotation arrow:
                RasterizeArrow(pixels, width, height, arrow);
                break;
            case LineAnnotation line:
                RasterizeLine(pixels, width, height, line);
                break;
            case RectangleAnnotation rectangle:
                RasterizeRectangle(pixels, width, height, rectangle);
                break;
            case EllipseAnnotation ellipse:
                RasterizeEllipse(pixels, width, height, ellipse);
                break;
            case NumberAnnotation number:
                RasterizeNumber(pixels, width, height, number);
                break;
            case TextAnnotation text:
                RasterizeText(pixels, width, height, text);
                break;
            default:
                throw new NotSupportedException($"Der Annotationstyp „{annotation.GetType().Name}“ wird nicht unterstützt.");
        }
    }

    private static void RasterizeArrow(byte[] pixels, int width, int height, ArrowAnnotation arrow)
    {
        ArrowHead head = ArrowGeometry.ComputeHead(arrow.Start, arrow.End, arrow.StrokeThickness);
        double dx = arrow.End.X - arrow.Start.X;
        double dy = arrow.End.Y - arrow.Start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!double.IsFinite(length) || length < 1e-6)
        {
            return;
        }

        // Schaft mit rundem Start und flachem Ende konstruieren.
        double ux = dx / length;
        double uy = dy / length;
        double radius = arrow.StrokeThickness / 2;
        double startAngle = Math.Atan2(uy, ux) + (Math.PI / 2);

        var shaftPoints = new List<PointD>(ArrowCapSegments + 4);
        for (int i = 0; i <= ArrowCapSegments; i++)
        {
            double angle = startAngle + (Math.PI * i / ArrowCapSegments);
            shaftPoints.Add(new PointD(
                arrow.Start.X + (Math.Cos(angle) * radius),
                arrow.Start.Y + (Math.Sin(angle) * radius)));
        }

        // Rechteckiges Schaftende an der Pfeilspitze (entlang der Normalen).
        shaftPoints.Add(new PointD(arrow.End.X + (uy * radius), arrow.End.Y - (ux * radius)));
        shaftPoints.Add(new PointD(arrow.End.X - (uy * radius), arrow.End.Y + (ux * radius)));

        PointD[] shaft = NormalizeOrientation(shaftPoints.ToArray());
        PointD[] tip = NormalizeOrientation([head.Tip, head.Left, head.Right]);

        // Beide Konturen laufen gleichsinnig; die Nonzero-Regel vereinigt sie ohne Loch.
        var contours = new List<PointD[]> { shaft, tip };
        RasterizeContours(pixels, width, height, contours, useNonzero: true, ShapeVerticalSamples, arrow.Color);
    }

    private static void RasterizeRectangle(byte[] pixels, int width, int height, RectangleAnnotation rectangle)
    {
        RectD rect = rectangle.Rect;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        double thickness = Math.Min(rectangle.StrokeThickness, Math.Min(rect.Width, rect.Height));
        if (thickness <= 0)
        {
            return;
        }

        PointD[] outer = NormalizeOrientation(
        [
            new PointD(rect.Left, rect.Top),
            new PointD(rect.Right, rect.Top),
            new PointD(rect.Right, rect.Bottom),
            new PointD(rect.Left, rect.Bottom),
        ]);

        var contours = new List<PointD[]> { outer };
        double innerWidth = rect.Width - (2 * thickness);
        double innerHeight = rect.Height - (2 * thickness);
        if (innerWidth > 0 && innerHeight > 0)
        {
            // Innenkontur entgegengesetzt orientieren, damit sie als Loch wirkt.
            PointD[] inner = NormalizeOrientation(
            [
                new PointD(rect.Left + thickness, rect.Top + thickness),
                new PointD(rect.Right - thickness, rect.Top + thickness),
                new PointD(rect.Right - thickness, rect.Bottom - thickness),
                new PointD(rect.Left + thickness, rect.Bottom - thickness),
            ]);
            Array.Reverse(inner);
            contours.Add(inner);
        }

        RasterizeContours(pixels, width, height, contours, useNonzero: true, ShapeVerticalSamples, rectangle.Color);
    }

    private static void RasterizeLine(byte[] pixels, int width, int height, LineAnnotation line)
    {
        double dx = line.End.X - line.Start.X;
        double dy = line.End.Y - line.Start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        double radius = line.StrokeThickness / 2;
        if (!double.IsFinite(length) || radius <= 0)
        {
            return;
        }

        // Die Linie ist die Vereinigung zweier runder Endkappen und eines verbindenden
        // Rechtecks; gleichsinnige Konturen werden von der Nonzero-Regel vereinigt.
        var contours = new List<PointD[]>
        {
            NormalizeOrientation(BuildEllipseContour(line.Start, radius, radius)),
        };

        if (length >= 1e-6)
        {
            double nx = -(dy / length) * radius;
            double ny = (dx / length) * radius;
            PointD[] body = NormalizeOrientation(
            [
                new PointD(line.Start.X + nx, line.Start.Y + ny),
                new PointD(line.End.X + nx, line.End.Y + ny),
                new PointD(line.End.X - nx, line.End.Y - ny),
                new PointD(line.Start.X - nx, line.Start.Y - ny),
            ]);
            contours.Add(body);
            contours.Add(NormalizeOrientation(BuildEllipseContour(line.End, radius, radius)));
        }

        RasterizeContours(pixels, width, height, contours, useNonzero: true, ShapeVerticalSamples, line.Color);
    }

    private static void RasterizeEllipse(byte[] pixels, int width, int height, EllipseAnnotation ellipse)
    {
        RectD rect = ellipse.Rect;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        double thickness = Math.Min(ellipse.StrokeThickness, Math.Min(rect.Width, rect.Height));
        if (thickness <= 0)
        {
            return;
        }

        var center = new PointD(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
        PointD[] outer = NormalizeOrientation(BuildEllipseContour(center, rect.Width / 2, rect.Height / 2));
        var contours = new List<PointD[]> { outer };

        double innerRadiusX = (rect.Width / 2) - thickness;
        double innerRadiusY = (rect.Height / 2) - thickness;
        if (innerRadiusX > 0 && innerRadiusY > 0)
        {
            // Innenkontur entgegengesetzt orientieren, damit sie als Loch wirkt.
            PointD[] inner = NormalizeOrientation(BuildEllipseContour(center, innerRadiusX, innerRadiusY));
            Array.Reverse(inner);
            contours.Add(inner);
        }

        RasterizeContours(pixels, width, height, contours, useNonzero: true, ShapeVerticalSamples, ellipse.Color);
    }

    private static void RasterizeNumber(byte[] pixels, int width, int height, NumberAnnotation number)
    {
        double radius = NumberBadgeGeometry.GetDiameter(number.FontSize, number.Number) / 2;
        if (radius <= 0)
        {
            return;
        }

        PointD[] circle = NormalizeOrientation(BuildEllipseContour(number.Center, radius, radius));
        RasterizeContours(pixels, width, height, [circle], useNonzero: true, ShapeVerticalSamples, number.Color);

        FormattedText formatted = AnnotationRenderer.CreateNumberText(number, scale: 1.0, pixelsPerDip: 1.0);
        double textSize = number.FontSize * 0.9;
        double x = number.Center.X - (formatted.Width / 2);
        double y = number.Center.Y - (formatted.Baseline - (textSize * 0.36));
        RasterizeFormattedText(pixels, width, height, formatted, x, y, ArgbColor.GetContrastTextColor(number.Color));
    }

    private static void RasterizeText(byte[] pixels, int width, int height, TextAnnotation text)
    {
        if (string.IsNullOrEmpty(text.Text))
        {
            return;
        }

        FormattedText formatted = AnnotationRenderer.CreateFormattedText(text, scale: 1.0, pixelsPerDip: 1.0);
        RasterizeFormattedText(pixels, width, height, formatted, text.Position.X, text.Position.Y, text.Color);
    }

    /// <summary>
    /// Rastert den Umriss eines <see cref="FormattedText"/>-Objekts an der angegebenen
    /// Position in Bildpixeln. Die Schriftmetriken entsprechen exakt der Vorschau.
    /// </summary>
    private static void RasterizeFormattedText(
        byte[] pixels,
        int width,
        int height,
        FormattedText formatted,
        double originX,
        double originY,
        ArgbColor color)
    {
        Geometry geometry = formatted.BuildGeometry(new Point(originX, originY));
        if (geometry is null || geometry.IsEmpty())
        {
            return;
        }

        PathGeometry path = PathGeometry.CreateFromGeometry(geometry);
        PathGeometry flattened = path.GetFlattenedPathGeometry(TextFlatteningTolerance, ToleranceType.Absolute);

        var contours = new List<PointD[]>();
        foreach (PathFigure figure in flattened.Figures)
        {
            var points = new List<PointD>();
            foreach (PathSegment segment in figure.Segments)
            {
                switch (segment)
                {
                    case PolyLineSegment polyLine:
                        foreach (Point point in polyLine.Points)
                        {
                            points.Add(new PointD(point.X, point.Y));
                        }

                        break;
                    case LineSegment line:
                        points.Add(new PointD(line.Point.X, line.Point.Y));
                        break;
                }
            }

            if (points.Count >= 3)
            {
                contours.Add(points.ToArray());
            }
        }

        if (contours.Count == 0)
        {
            return;
        }

        RasterizeContours(
            pixels,
            width,
            height,
            contours,
            useNonzero: flattened.FillRule == FillRule.Nonzero,
            TextVerticalSamples,
            color);
    }

    /// <summary>Nähert eine Ellipse durch ein gleichmäßig verteiltes Vieleck an.</summary>
    private static PointD[] BuildEllipseContour(PointD center, double radiusX, double radiusY)
    {
        int segments = Math.Clamp((int)Math.Ceiling(Math.Max(radiusX, radiusY) * 0.8), 24, 192);
        var points = new PointD[segments];
        for (int i = 0; i < segments; i++)
        {
            double angle = 2 * Math.PI * i / segments;
            points[i] = new PointD(
                center.X + (Math.Cos(angle) * radiusX),
                center.Y + (Math.Sin(angle) * radiusY));
        }

        return points;
    }

    /// <summary>
    /// Rastert eine Menge geschlossener Konturen mit der angegebenen Füllregel in den
    /// Pixelpuffer. Pro Pixelzeile werden mehrere vertikale Stichproben gezogen; die
    /// horizontale Abdeckung wird innerhalb jeder Stichprobenzeile exakt berechnet.
    /// </summary>
    private static void RasterizeContours(
        byte[] pixels,
        int width,
        int height,
        IReadOnlyList<PointD[]> contours,
        bool useNonzero,
        int verticalSamples,
        ArgbColor color)
    {
        if (contours.Count == 0 || color.A == 0 || verticalSamples <= 0)
        {
            return;
        }

        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;

        foreach (PointD[] contour in contours)
        {
            foreach (PointD point in contour)
            {
                if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
                {
                    return;
                }

                minX = Math.Min(minX, point.X);
                minY = Math.Min(minY, point.Y);
                maxX = Math.Max(maxX, point.X);
                maxY = Math.Max(maxY, point.Y);
            }
        }

        int x0 = Math.Clamp((int)Math.Floor(minX), 0, width);
        int y0 = Math.Clamp((int)Math.Floor(minY), 0, height);
        int x1 = Math.Clamp((int)Math.Ceiling(maxX), 0, width);
        int y1 = Math.Clamp((int)Math.Ceiling(maxY), 0, height);
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        int regionWidth = x1 - x0;
        int regionHeight = y1 - y0;
        var coverage = new float[regionWidth * regionHeight];
        var rowCoverage = new float[regionWidth];
        var crossings = new List<Crossing>(64);
        float rowWeight = 1f / verticalSamples;

        for (int py = y0; py < y1; py++)
        {
            Array.Clear(rowCoverage, 0, regionWidth);

            for (int sample = 0; sample < verticalSamples; sample++)
            {
                double sampleY = py + ((sample + 0.5) / verticalSamples);
                if (sampleY < minY - 1e-9 || sampleY > maxY + 1e-9)
                {
                    continue;
                }

                crossings.Clear();
                foreach (PointD[] contour in contours)
                {
                    int count = contour.Length;
                    for (int i = 0; i < count; i++)
                    {
                        PointD a = contour[i];
                        PointD b = contour[(i + 1) % count];
                        if (a.Y == b.Y)
                        {
                            continue;
                        }

                        int direction;
                        if (a.Y <= sampleY && sampleY < b.Y)
                        {
                            direction = 1;
                        }
                        else if (b.Y <= sampleY && sampleY < a.Y)
                        {
                            direction = -1;
                        }
                        else
                        {
                            continue;
                        }

                        double t = (sampleY - a.Y) / (b.Y - a.Y);
                        double x = a.X + (t * (b.X - a.X));
                        crossings.Add(new Crossing(x, direction));
                    }
                }

                if (crossings.Count < 2)
                {
                    continue;
                }

                crossings.Sort(static (left, right) =>
                {
                    int byX = left.X.CompareTo(right.X);
                    return byX != 0 ? byX : left.Direction.CompareTo(right.Direction);
                });

                double? intervalStart = null;
                int winding = 0;
                int crossingCount = 0;

                foreach (Crossing crossing in crossings)
                {
                    bool wasInside = useNonzero ? winding != 0 : (crossingCount & 1) != 0;
                    winding += crossing.Direction;
                    crossingCount++;
                    bool isInside = useNonzero ? winding != 0 : (crossingCount & 1) != 0;

                    if (!wasInside && isInside)
                    {
                        intervalStart = crossing.X;
                    }
                    else if (wasInside && !isInside && intervalStart is double start)
                    {
                        AddInterval(rowCoverage, x0, x1, start, crossing.X, rowWeight);
                        intervalStart = null;
                    }
                }
            }

            int rowOffset = (py - y0) * regionWidth;
            for (int column = 0; column < regionWidth; column++)
            {
                coverage[rowOffset + column] = Math.Min(1f, rowCoverage[column]);
            }
        }

        BlendCoverage(pixels, width, x0, y0, regionWidth, regionHeight, coverage, color);
    }

    private static void AddInterval(float[] rowCoverage, int regionLeft, int regionRight, double start, double end, float weight)
    {
        double left = Math.Max(regionLeft, Math.Min(start, end));
        double right = Math.Min(regionRight, Math.Max(start, end));
        if (right <= left)
        {
            return;
        }

        int firstPixel = Math.Max(regionLeft, (int)Math.Floor(left));
        int lastPixel = Math.Min(regionRight - 1, (int)Math.Ceiling(right) - 1);
        for (int px = firstPixel; px <= lastPixel; px++)
        {
            double overlap = Math.Min(right, px + 1.0) - Math.Max(left, px);
            if (overlap > 0)
            {
                rowCoverage[px - regionLeft] += (float)(overlap * weight);
            }
        }
    }

    private static void BlendCoverage(
        byte[] pixels,
        int width,
        int regionX,
        int regionY,
        int regionWidth,
        int regionHeight,
        float[] coverage,
        ArgbColor color)
    {
        float colorAlpha = color.A / 255f;

        for (int row = 0; row < regionHeight; row++)
        {
            int py = regionY + row;
            int coverageOffset = row * regionWidth;
            for (int column = 0; column < regionWidth; column++)
            {
                float localCoverage = coverage[coverageOffset + column];
                if (localCoverage <= 0.0005f)
                {
                    continue;
                }

                // Effektive Quellopazität = Deckung × Farbalpha.
                float sourceAlpha = Math.Min(1f, localCoverage * colorAlpha);
                float inverse = 1f - sourceAlpha;
                float sourceBlue = color.B * sourceAlpha;
                float sourceGreen = color.G * sourceAlpha;
                float sourceRed = color.R * sourceAlpha;

                int px = regionX + column;
                int index = ((py * width) + px) * 4;
                pixels[index] = BlendChannel(sourceBlue, pixels[index], inverse);
                pixels[index + 1] = BlendChannel(sourceGreen, pixels[index + 1], inverse);
                pixels[index + 2] = BlendChannel(sourceRed, pixels[index + 2], inverse);
                pixels[index + 3] = BlendChannel(255f * sourceAlpha, pixels[index + 3], inverse);
            }
        }
    }

    private static byte BlendChannel(float sourcePremultiplied, byte destinationPremultiplied, float inverseSourceAlpha)
    {
        float value = sourcePremultiplied + (destinationPremultiplied * inverseSourceAlpha);
        if (value <= 0f)
        {
            return 0;
        }

        if (value >= 255f)
        {
            return 255;
        }

        return (byte)(value + 0.5f);
    }

    /// <summary>Dreht eine Kontur bei negativer Fläche um, sodass alle Konturen gleichsinnig sind.</summary>
    private static PointD[] NormalizeOrientation(PointD[] polygon)
    {
        double twiceArea = 0;
        for (int i = 0; i < polygon.Length; i++)
        {
            PointD current = polygon[i];
            PointD next = polygon[(i + 1) % polygon.Length];
            twiceArea += (current.X * next.Y) - (next.X * current.Y);
        }

        if (twiceArea < 0)
        {
            Array.Reverse(polygon);
        }

        return polygon;
    }

    private readonly record struct Crossing(double X, int Direction);
}
