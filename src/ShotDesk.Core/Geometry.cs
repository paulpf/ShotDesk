namespace ShotDesk.Core;

/// <summary>Die drei Eckpunkte einer gefüllten Pfeilspitze.</summary>
public readonly record struct ArrowHead(PointD Tip, PointD Left, PointD Right)
{
    /// <summary>Mittelpunkt der Spitzenbasis, an dem der Schaft sinnvoll enden kann.</summary>
    public PointD BaseCenter => new((Left.X + Right.X) / 2, (Left.Y + Right.Y) / 2);
}

/// <summary>Berechnungen rund um Pfeile. Plattformunabhängig und damit testbar.</summary>
public static class ArrowGeometry
{
    /// <summary>
    /// Berechnet eine zur Pfeillänge proportionale Spitze. Bei sehr kurzen Pfeilen
    /// wird die Spitze begrenzt, damit sie nicht über den Startpunkt hinausragt.
    /// </summary>
    public static ArrowHead ComputeHead(PointD start, PointD end, double strokeThickness)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!double.IsFinite(length) || length < 1e-6)
        {
            return new ArrowHead(end, end, end);
        }

        double thickness = double.IsFinite(strokeThickness) ? Math.Max(0, strokeThickness) : 0;
        double desiredLength = Math.Clamp(length * 0.30, 12 + (thickness * 2), 24 + (thickness * 3.5));
        double headLength = Math.Min(desiredLength, length * 0.90);
        double halfWidth = headLength * 0.48;

        double ux = dx / length;
        double uy = dy / length;
        double baseX = end.X - (ux * headLength);
        double baseY = end.Y - (uy * headLength);

        // Normale auf die Pfeilrichtung: (uy, -ux). „Left“ liegt bei einem nach rechts
        // zeigenden Pfeil oberhalb des Schafts (negatives y in Bildschirmkoordinaten).
        var left = new PointD(baseX + (uy * halfWidth), baseY - (ux * halfWidth));
        var right = new PointD(baseX - (uy * halfWidth), baseY + (ux * halfWidth));
        return new ArrowHead(end, left, right);
    }

    /// <summary>Begrenzung inklusive Schaftbreite und Spitzenbreite.</summary>
    public static RectD GetBounds(PointD start, PointD end, double strokeThickness)
    {
        ArrowHead head = ComputeHead(start, end, strokeThickness);
        double padding = Math.Max(0, strokeThickness) / 2;

        // Bewusst keine RectD.Union: Ein horizontaler oder vertikaler Pfeil hat eine
        // Schaftbegrenzung mit Höhe bzw. Breite 0, die als Linie erhalten bleiben muss.
        double minX = Math.Min(Math.Min(start.X, end.X), Math.Min(head.Left.X, head.Right.X));
        double minY = Math.Min(Math.Min(start.Y, end.Y), Math.Min(head.Left.Y, head.Right.Y));
        double maxX = Math.Max(Math.Max(start.X, end.X), Math.Max(head.Left.X, head.Right.X));
        double maxY = Math.Max(Math.Max(start.Y, end.Y), Math.Max(head.Left.Y, head.Right.Y));
        return new RectD(minX - padding, minY - padding, (maxX - minX) + (2 * padding), (maxY - minY) + (2 * padding));
    }

    /// <summary>Kürzester Abstand eines Punktes zur Strecke zwischen <paramref name="a"/> und <paramref name="b"/>.</summary>
    public static double DistanceToSegment(PointD point, PointD a, PointD b)
    {
        double abx = b.X - a.X;
        double aby = b.Y - a.Y;
        double lengthSquared = (abx * abx) + (aby * aby);
        if (lengthSquared < 1e-12)
        {
            return point.DistanceTo(a);
        }

        double t = (((point.X - a.X) * abx) + ((point.Y - a.Y) * aby)) / lengthSquared;
        t = Math.Clamp(t, 0, 1);
        var projection = new PointD(a.X + (t * abx), a.Y + (t * aby));
        return point.DistanceTo(projection);
    }
}

/// <summary>Berechnungen rund um gerade Linien ohne Pfeilspitze.</summary>
public static class LineAnnotationGeometry
{
    /// <summary>Begrenzung der Linie inklusive halber Strichstärke (runde Enden).</summary>
    public static RectD GetBounds(PointD start, PointD end, double strokeThickness)
    {
        double padding = double.IsFinite(strokeThickness) ? Math.Max(0, strokeThickness) / 2 : 0;
        double minX = Math.Min(start.X, end.X);
        double minY = Math.Min(start.Y, end.Y);
        double maxX = Math.Max(start.X, end.X);
        double maxY = Math.Max(start.Y, end.Y);
        return new RectD(
            minX - padding,
            minY - padding,
            (maxX - minX) + (2 * padding),
            (maxY - minY) + (2 * padding));
    }
}

/// <summary>Größe und Begrenzung der runden Nummern-Plakette.</summary>
public static class NumberBadgeGeometry
{
    /// <summary>Kleinstdurchmesser, damit auch kleine Schriftgrößen eine lesbare Plakette erhalten.</summary>
    public const double MinimumDiameter = 20;

    /// <summary>
    /// Durchmesser der Plakette in Bildpixeln. Mehrstellige Nummern erhalten etwas mehr
    /// Platz, damit die Ziffern vollständig innerhalb des Kreises bleiben.
    /// </summary>
    public static double GetDiameter(double fontSize, int number)
    {
        double factor = number >= 100 ? 2.2 : number >= 10 ? 1.85 : 1.5;
        return Math.Max(MinimumDiameter, fontSize * factor);
    }

    /// <summary>Quadratische Begrenzung der Plakette um ihren Mittelpunkt in Bildpixeln.</summary>
    public static RectD GetBounds(PointD center, double fontSize, int number)
    {
        double radius = GetDiameter(fontSize, number) / 2;
        return new RectD(center.X - radius, center.Y - radius, radius * 2, radius * 2);
    }
}

/// <summary>Hilfsfunktionen für eingeschränkte Zeichnungen (Shift-Taste).</summary>
public static class GeometryUtil
{
    /// <summary>Rastet den Endpunkt auf ein Vielfaches von 45 Grad ein.</summary>
    public static PointD ConstrainAngle(PointD start, PointD end, double stepDegrees = 45)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepDegrees);
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9)
        {
            return end;
        }

        double step = stepDegrees * Math.PI / 180.0;
        double angle = Math.Atan2(dy, dx);
        double snapped = Math.Round(angle / step) * step;
        double cos = Math.Cos(snapped);
        double sin = Math.Sin(snapped);

        // Projektion statt reiner Länge: Der Endpunkt bleibt möglichst nahe am Cursor.
        double projectedLength = (dx * cos) + (dy * sin);
        if (projectedLength <= 0)
        {
            return start;
        }

        return new PointD(start.X + (cos * projectedLength), start.Y + (sin * projectedLength));
    }

    /// <summary>Erzwingt ein Quadrat, dessen Seitenlänge der größeren Mausausdehnung entspricht.</summary>
    public static PointD ConstrainSquare(PointD start, PointD end)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
        return new PointD(
            start.X + (dx < 0 ? -side : side),
            start.Y + (dy < 0 ? -side : side));
    }
}
