namespace ShotDesk.Core;

/// <summary>Greifpunkt einer ausgewählten Annotation, um ihre Größe zu ändern.</summary>
public enum ResizeHandle
{
    /// <summary>Anfangspunkt einer gerichteten Strecke (Pfeil, Linie).</summary>
    Start,

    /// <summary>Endpunkt einer gerichteten Strecke (Pfeil, Linie).</summary>
    End,

    TopLeft,
    TopRight,
    BottomRight,
    BottomLeft,
}

/// <summary>
/// Plattformunabhängige Berechnungen für Größengriffe: welche Griffe eine Annotation
/// besitzt, wo sie in Bildpixeln liegen und wie sich die Annotation beim Ziehen eines
/// Griffs ändert. Die Begrenzung auf das Bild und die Umschalt-Rastung sind hier
/// gebündelt, damit Vorschau und finale Übernahme identisch rechnen.
/// </summary>
public static class AnnotationResize
{
    private static readonly IReadOnlyList<ResizeHandle> LinearHandles =
        Array.AsReadOnly([ResizeHandle.Start, ResizeHandle.End]);

    private static readonly IReadOnlyList<ResizeHandle> CornerHandles =
        Array.AsReadOnly([ResizeHandle.TopLeft, ResizeHandle.TopRight, ResizeHandle.BottomRight, ResizeHandle.BottomLeft]);

    /// <summary>Liefert die Griffe, die die Annotation zum Ändern der Größe anbietet.</summary>
    public static IReadOnlyList<ResizeHandle> GetHandles(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return annotation switch
        {
            ArrowAnnotation or LineAnnotation => LinearHandles,
            RectangleAnnotation or EllipseAnnotation => CornerHandles,
            _ => Array.Empty<ResizeHandle>(),
        };
    }

    /// <summary>Position eines Griffs in Bildpixeln; <c>false</c>, wenn die Annotation den Griff nicht besitzt.</summary>
    public static bool TryGetHandlePosition(Annotation annotation, ResizeHandle handle, out PointD position)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        switch (annotation)
        {
            case ArrowAnnotation arrow when handle == ResizeHandle.Start:
                position = arrow.Start;
                return true;
            case ArrowAnnotation arrow when handle == ResizeHandle.End:
                position = arrow.End;
                return true;
            case LineAnnotation line when handle == ResizeHandle.Start:
                position = line.Start;
                return true;
            case LineAnnotation line when handle == ResizeHandle.End:
                position = line.End;
                return true;
            case RectangleAnnotation rectangle when IsCornerHandle(handle):
                position = GetCorner(rectangle.Rect, handle);
                return true;
            case EllipseAnnotation ellipse when IsCornerHandle(handle):
                position = GetCorner(ellipse.Rect, handle);
                return true;
            default:
                position = default;
                return false;
        }
    }

    /// <summary>
    /// Verschiebt den angegebenen Griff auf <paramref name="pointer"/> und liefert die
    /// geänderte Annotation mit gleicher <see cref="Annotation.Id"/>. Der Zeiger wird auf
    /// <paramref name="bounds"/> begrenzt; mit <paramref name="constrain"/> rasten Pfeile
    /// und Linien auf 45°-Schritte und Rechtecke sowie Ellipsen auf Quadrate (wie beim
    /// Zeichnen mit Umschalt).
    /// Gibt <c>null</c> zurück, wenn die Annotation oder der Griff nicht unterstützt wird.
    /// </summary>
    public static Annotation? Resize(
        Annotation annotation,
        ResizeHandle handle,
        PointD pointer,
        RectD bounds,
        bool constrain)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        if (bounds.IsEmpty || !double.IsFinite(pointer.X) || !double.IsFinite(pointer.Y))
        {
            return null;
        }

        PointD clamped = ClampToBounds(pointer, bounds);
        switch (annotation)
        {
            case ArrowAnnotation arrow:
                if (handle == ResizeHandle.Start)
                {
                    PointD start = constrain ? GeometryUtil.ConstrainAngle(arrow.End, clamped) : clamped;
                    return arrow with { Start = ClampToBounds(start, bounds) };
                }

                if (handle == ResizeHandle.End)
                {
                    PointD end = constrain ? GeometryUtil.ConstrainAngle(arrow.Start, clamped) : clamped;
                    return arrow with { End = ClampToBounds(end, bounds) };
                }

                return null;

            case LineAnnotation line:
                if (handle == ResizeHandle.Start)
                {
                    PointD start = constrain ? GeometryUtil.ConstrainAngle(line.End, clamped) : clamped;
                    return line with { Start = ClampToBounds(start, bounds) };
                }

                if (handle == ResizeHandle.End)
                {
                    PointD end = constrain ? GeometryUtil.ConstrainAngle(line.Start, clamped) : clamped;
                    return line with { End = ClampToBounds(end, bounds) };
                }

                return null;

            case RectangleAnnotation rectangle when IsCornerHandle(handle):
                return rectangle with { Rect = ResizeRect(rectangle.Rect, handle, clamped, bounds, constrain) };

            case EllipseAnnotation ellipse when IsCornerHandle(handle):
                return ellipse with { Rect = ResizeRect(ellipse.Rect, handle, clamped, bounds, constrain) };

            default:
                return null;
        }
    }

    private static RectD ResizeRect(RectD rect, ResizeHandle handle, PointD pointer, RectD bounds, bool constrain)
    {
        // Der gegenüberliegende Eckpunkt bleibt beim Ziehen fixiert.
        PointD fixedCorner = handle switch
        {
            ResizeHandle.TopLeft => new PointD(rect.Right, rect.Bottom),
            ResizeHandle.TopRight => new PointD(rect.Left, rect.Bottom),
            ResizeHandle.BottomRight => new PointD(rect.Left, rect.Top),
            ResizeHandle.BottomLeft => new PointD(rect.Right, rect.Top),
            _ => throw new ArgumentOutOfRangeException(nameof(handle)),
        };

        if (!constrain)
        {
            return RectD.FromPoints(fixedCorner, pointer);
        }

        // Quadrat erzwingen: Seitenlänge ist die größere Ausdehnung, begrenzt durch
        // den verfügbaren Platz bis zum Bildrand in Ziehrichtung.
        double dx = pointer.X - fixedCorner.X;
        double dy = pointer.Y - fixedCorner.Y;
        double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
        double maxSideX = dx < 0 ? fixedCorner.X - bounds.Left : bounds.Right - fixedCorner.X;
        double maxSideY = dy < 0 ? fixedCorner.Y - bounds.Top : bounds.Bottom - fixedCorner.Y;
        side = Math.Min(side, Math.Max(0, Math.Min(maxSideX, maxSideY)));

        var oppositeCorner = new PointD(
            fixedCorner.X + ((dx < 0 ? -1 : 1) * side),
            fixedCorner.Y + ((dy < 0 ? -1 : 1) * side));
        return RectD.FromPoints(fixedCorner, oppositeCorner);
    }

    private static bool IsCornerHandle(ResizeHandle handle)
    {
        return handle is ResizeHandle.TopLeft or ResizeHandle.TopRight or ResizeHandle.BottomRight or ResizeHandle.BottomLeft;
    }

    private static PointD GetCorner(RectD rect, ResizeHandle handle)
    {
        return handle switch
        {
            ResizeHandle.TopLeft => new PointD(rect.Left, rect.Top),
            ResizeHandle.TopRight => new PointD(rect.Right, rect.Top),
            ResizeHandle.BottomRight => new PointD(rect.Right, rect.Bottom),
            ResizeHandle.BottomLeft => new PointD(rect.Left, rect.Bottom),
            _ => throw new ArgumentOutOfRangeException(nameof(handle)),
        };
    }

    private static PointD ClampToBounds(PointD point, RectD bounds)
    {
        return new PointD(
            Math.Clamp(point.X, bounds.Left, bounds.Right),
            Math.Clamp(point.Y, bounds.Top, bounds.Bottom));
    }
}
