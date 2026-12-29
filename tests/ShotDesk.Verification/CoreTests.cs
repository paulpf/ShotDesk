using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>Plattformunabhängige Tests für Geometrie, Farben und Undo/Redo.</summary>
internal static class CoreTests
{
    public static void RectD_NormalizesClipsAndCombines()
    {
        RectD rect = RectD.FromPoints(new PointD(120, 80), new PointD(20, 30));
        Check.Equal(new RectD(20, 30, 100, 50), rect, "RectD.FromPoints muss Koordinaten normalisieren.");
        Check.True(rect.Contains(new PointD(20, 30)), "Linke obere Ecke muss enthalten sein.");
        Check.True(rect.Contains(new PointD(120, 80)), "Rechte untere Ecke muss enthalten sein.");
        Check.False(rect.Contains(new PointD(20.1, 29.9)), "Punkt außerhalb darf nicht enthalten sein.");
        Check.Equal(new RectD(15, 25, 110, 60), rect.Inflate(5), "Inflate muss alle Seiten erweitern.");
        Check.Equal(new RectD(20, 30, 0, 0), new RectD(20, 30, -10, -5), "Negative Größen müssen auf 0 begrenzt werden.");

        RectD union = rect.Union(new RectD(110, 70, 50, 50));
        Check.Equal(new RectD(20, 30, 140, 90), union, "Union muss beide Rechtecke umfassen.");
        Check.Equal(new RectD(110, 70, 10, 10), rect.Intersect(new RectD(110, 70, 50, 50)), "Intersect muss die Überlappung liefern.");
        Check.True(rect.Intersect(new RectD(500, 500, 10, 10)).IsEmpty, "Nicht überlappende Rechtecke müssen ein leeres Ergebnis liefern.");
    }

    public static void ArgbColor_ParsesAllHexFormats()
    {
        Check.True(ArgbColor.TryParseHex("#E53935", out ArgbColor red), "#RRGGBB muss akzeptiert werden.");
        Check.Equal(new ArgbColor(255, 0xE5, 0x39, 0x35), red, "RRGGBB muss korrekt geparst werden.");
        Check.Equal("#FFE53935", red.ToHex(), "ToHex muss #AARRGGBB liefern.");
        Check.Equal("#E53935", red.ToRgbHex(), "ToRgbHex muss #RRGGBB liefern.");

        Check.True(ArgbColor.TryParseHex("F0A", out ArgbColor shortRgb), "#RGB muss akzeptiert werden.");
        Check.Equal(new ArgbColor(255, 255, 0, 170), shortRgb, "#RGB muss Ziffern verdoppeln.");

        Check.True(ArgbColor.TryParseHex("#80E53935", out ArgbColor translucent), "#AARRGGBB muss akzeptiert werden.");
        Check.Equal(new ArgbColor(0x80, 0xE5, 0x39, 0x35), translucent, "Alpha-Anteil muss übernommen werden.");

        Check.True(ArgbColor.TryParseHex("#8E39", out ArgbColor shortArgb), "#ARGB muss akzeptiert werden.");
        Check.Equal(new ArgbColor(0x88, 0xEE, 0x33, 0x99), shortArgb, "#ARGB muss korrekt expandiert werden.");

        foreach (string? invalid in new[] { null, "", "   ", "#12", "#12345", "#GGGGGG", "#E5393", "#-12345" })
        {
            Check.False(ArgbColor.TryParseHex(invalid, out _), $"Ungültiger Farbwert „{invalid}“ darf nicht akzeptiert werden.");
        }
    }

    public static void ArrowGeometry_ComputesHeadBoundsAndDistance()
    {
        ArrowHead head = ArrowGeometry.ComputeHead(new PointD(0, 0), new PointD(100, 0), 4);
        Check.Near(100, head.Tip.X, 1e-9, "Pfeilspitze muss am Endpunkt liegen.");
        Check.Near(0, head.Tip.Y, 1e-9, "Pfeilspitze muss auf der Horizontalen liegen.");
        Check.Near(70, head.BaseCenter.X, 1e-9, "Spitzenlänge für 100 px / 4 px Stärke muss 30 px betragen.");
        Check.Near(70, head.Left.X, 1e-9, "Linke Spitzenecke muss auf der Basis liegen.");
        Check.Near(-14.4, head.Left.Y, 1e-9, "Halbe Spitzenbreite muss 14,4 px betragen.");
        Check.Near(14.4, head.Right.Y, 1e-9, "Rechte Spitzenecke muss gespiegelt sein.");

        // Sehr kurzer Pfeil: Spitze darf nicht über den Startpunkt hinausragen.
        ArrowHead shortHead = ArrowGeometry.ComputeHead(new PointD(0, 0), new PointD(10, 0), 4);
        Check.Near(1, shortHead.BaseCenter.X, 1e-9, "Spitzenlänge kurzer Pfeile muss auf 90 % der Länge begrenzt sein.");
        Check.Near(-4.32, shortHead.Left.Y, 1e-9, "Halbe Spitzenbreite kurzer Pfeile muss proportional sein.");

        ArrowHead zero = ArrowGeometry.ComputeHead(new PointD(5, 5), new PointD(5, 5), 4);
        Check.Equal(zero.Tip, zero.Left, "Pfeil der Länge 0 darf keine Ausdehnung haben.");
        Check.Equal(zero.Tip, zero.Right, "Pfeil der Länge 0 darf keine Ausdehnung haben.");

        RectD bounds = ArrowGeometry.GetBounds(new PointD(0, 0), new PointD(100, 0), 4);
        Check.True(bounds.Contains(new PointD(0, -2)), "Begrenzung muss die halbe Schaftstärke einschließen.");
        Check.True(bounds.Contains(head.Left) && bounds.Contains(head.Right), "Begrenzung muss beide Spitzenecken einschließen.");
        Check.True(bounds.Right >= 102 - 1e-9, "Begrenzung muss die Schaftstärke an der Spitze einschließen.");

        Check.Near(10, ArrowGeometry.DistanceToSegment(new PointD(50, 10), new PointD(0, 0), new PointD(100, 0)), 1e-9, "Abstand zur Strecke muss senkrecht gemessen werden.");
        Check.Near(10, ArrowGeometry.DistanceToSegment(new PointD(110, 0), new PointD(0, 0), new PointD(100, 0)), 1e-9, "Abstand hinter dem Endpunkt muss zum Endpunkt gemessen werden.");
        Check.Near(5, ArrowGeometry.DistanceToSegment(new PointD(-3, 4), new PointD(0, 0), new PointD(100, 0)), 1e-9, "Abstand vor dem Startpunkt muss zum Startpunkt gemessen werden.");
        Check.Near(5, ArrowGeometry.DistanceToSegment(new PointD(3, 4), new PointD(0, 0), new PointD(0, 0)), 1e-9, "Entartete Strecke muss wie ein Punkt behandelt werden.");
    }

    public static void GeometryUtil_ConstrainsAnglesAndSquares()
    {
        PointD horizontal = GeometryUtil.ConstrainAngle(new PointD(0, 0), new PointD(100, 8));
        Check.Near(100, horizontal.X, 1e-9, "Kleiner Winkel muss auf 0° gerastet werden.");
        Check.Near(0, horizontal.Y, 1e-9, "Kleiner Winkel muss auf 0° gerastet werden.");

        PointD diagonal = GeometryUtil.ConstrainAngle(new PointD(0, 0), new PointD(100, 95));
        Check.Near(97.5, diagonal.X, 1e-9, "45°-Rastung muss x projizieren.");
        Check.Near(97.5, diagonal.Y, 1e-9, "45°-Rastung muss y projizieren.");

        PointD vertical = GeometryUtil.ConstrainAngle(new PointD(0, 0), new PointD(10, 100));
        Check.Near(0, vertical.X, 1e-9, "90°-Rastung muss x auf 0 setzen.");
        Check.Near(100, vertical.Y, 1e-9, "90°-Rastung muss y beibehalten.");

        PointD square = GeometryUtil.ConstrainSquare(new PointD(100, 100), new PointD(60, 130));
        Check.Equal(new PointD(60, 140), square, "Quadrat muss die größere Ausdehnung in beide Richtungen übernehmen.");
        Check.Equal(new PointD(100, 100), GeometryUtil.ConstrainSquare(new PointD(100, 100), new PointD(100, 100)), "Nullgröße muss unverändert bleiben.");
    }

    public static void PixelRect_RoundsAndClipsSelection()
    {
        PixelRect rect = PixelRect.FromSelection(new PointD(10.2, 20.8), new PointD(100.1, 80.2), 200, 100);
        Check.Equal(new PixelRect(10, 20, 91, 61), rect, "Auswahl muss links/oben abrunden und rechts/unten aufrunden.");

        PixelRect clipped = PixelRect.FromSelection(new PointD(-50, -20), new PointD(300, 500), 200, 100);
        Check.Equal(new PixelRect(0, 0, 200, 100), clipped, "Auswahl muss auf Bildgrenzen zugeschnitten werden.");

        PixelRect empty = PixelRect.FromSelection(new PointD(10, 10), new PointD(10.5, 10.5), 200, 100, minimumSize: 2);
        Check.True(empty.IsEmpty, "Zu kleine Auswahl muss leer sein.");

        Check.Throws<ArgumentOutOfRangeException>(
            () => PixelRect.FromSelection(new PointD(0, 0), new PointD(1, 1), 0, 100),
            "Bildbreite 0 muss abgelehnt werden.");
    }

    public static void AnnotationDocument_SupportsUndoRedoAndHistoryLimit()
    {
        var document = new AnnotationDocument();
        int changeEvents = 0;
        document.Changed += (_, _) => changeEvents++;

        var arrow = new ArrowAnnotation(new PointD(10, 10), new PointD(80, 40), ArgbColor.FromRgb(229, 57, 53), 4);
        var rectangle = new RectangleAnnotation(new RectD(20, 20, 50, 30), ArgbColor.FromRgb(67, 160, 71), 4);
        var text = new TextAnnotation(new PointD(5, 70), "Hallo", ArgbColor.White, 24);

        Check.False(document.CanUndo || document.CanRedo, "Ein neues Dokument darf keine Historie haben.");
        document.Add(arrow);
        document.Add(rectangle);
        Check.Equal(2, document.Annotations.Count, "Beide Annotationen müssen vorhanden sein.");
        Check.Equal(2, changeEvents, "Jedes Add muss Changed auslösen.");

        // Doppelte Ids würden Auswahl und Bearbeitung mehrdeutig machen.
        var duplicate = new RectangleAnnotation(new RectD(0, 0, 10, 10), ArgbColor.Black, 2) { Id = rectangle.Id };
        Check.Throws<ArgumentException>(() => document.Add(duplicate), "Doppelte Annotation-Ids müssen abgelehnt werden.");

        Check.True(document.Undo(), "Erstes Undo muss möglich sein.");
        Check.Equal(1, document.Annotations.Count, "Nach Undo muss nur der Pfeil übrig sein.");
        Check.Equal(arrow, document.Annotations[0], "Undo muss den vorherigen Zustand exakt wiederherstellen.");
        Check.True(document.Undo(), "Zweites Undo muss möglich sein.");
        Check.Equal(0, document.Annotations.Count, "Nach zwei Undos muss das Dokument leer sein.");
        Check.False(document.Undo(), "Leere Historie darf kein weiteres Undo liefern.");
        Check.True(document.CanRedo, "Nach Undo muss Redo verfügbar sein.");

        Check.True(document.Redo(), "Erstes Redo muss den Pfeil wiederherstellen.");
        Check.True(document.Redo(), "Zweites Redo muss das Rechteck wiederherstellen.");
        Check.Equal(rectangle, document.Annotations[1], "Redo muss die Reihenfolge erhalten.");
        Check.False(document.Redo(), "Leere Redo-Historie darf kein weiteres Redo liefern.");

        Check.True(document.Undo(), "Undo vor neuer Aktion muss möglich sein.");
        document.Add(text);
        Check.False(document.CanRedo, "Eine neue Aktion muss die Redo-Historie leeren.");
        Check.Equal(2, document.Annotations.Count, "Nach neuem Add müssen zwei Annotationen vorhanden sein.");

        ArrowAnnotation moved = (ArrowAnnotation)arrow.Translate(15, -5);
        Check.Equal(arrow.Id, moved.Id, "Verschieben darf die Id nicht ändern.");
        Check.Equal(new PointD(25, 5), moved.Start, "Startpunkt muss verschoben sein.");
        Check.True(document.Replace(moved), "Replace muss eine vorhandene Annotation ersetzen.");
        Check.Equal(moved, document.Annotations[0], "Ersetzte Annotation muss an gleicher Position stehen.");
        Check.False(document.Replace(moved), "Erneutes Replace mit gleichem Wert darf nichts ändern.");

        Check.False(document.Remove(Guid.NewGuid()), "Entfernen einer unbekannten Id muss false liefern.");
        int beforeRemove = changeEvents;
        Check.True(document.Remove(moved.Id), "Entfernen einer vorhandenen Annotation muss true liefern.");
        Check.Equal(beforeRemove + 1, changeEvents, "Remove muss Changed genau einmal auslösen.");
        Check.True(document.Undo(), "Entfernen muss rückgängig machbar sein.");
        Check.Equal(moved, document.Annotations[0], "Undo nach Remove muss die Annotation wiederherstellen.");

        document.Reset();
        Check.Equal(0, document.Annotations.Count, "Reset muss alle Annotationen entfernen.");
        Check.False(document.CanUndo || document.CanRedo, "Reset muss die Historie leeren.");

        // Historie ist auf 100 Schritte begrenzt.
        var limited = new AnnotationDocument();
        for (int i = 0; i < AnnotationDocument.HistoryLimit + 20; i++)
        {
            limited.Add(new RectangleAnnotation(new RectD(i, i, 5, 5), ArgbColor.White, 2));
        }

        int undoSteps = 0;
        while (limited.Undo())
        {
            undoSteps++;
        }

        Check.Equal(AnnotationDocument.HistoryLimit, undoSteps, "Die Historie darf höchstens 100 Schritte speichern.");
        Check.Equal(20, limited.Annotations.Count, "Nach 100 Undos müssen die ersten 20 Annotationen verbleiben.");
    }

    public static void AnnotationResize_ResizesHandlesWithinBounds()
    {
        var bounds = new RectD(0, 0, 200, 150);
        var color = ArgbColor.FromRgb(0x1E, 0x88, 0xE5);
        var arrow = new ArrowAnnotation(new PointD(30, 40), new PointD(120, 100), color, 6);
        var rectangle = new RectangleAnnotation(new RectD(20, 30, 60, 40), color, 4);
        var text = new TextAnnotation(new PointD(10, 10), "Text", color, 24);

        // Griffe und Positionen
        Check.Equal(2, AnnotationResize.GetHandles(arrow).Count, "Ein Pfeil muss zwei Endpunkt-Griffe besitzen.");
        Check.Equal(4, AnnotationResize.GetHandles(rectangle).Count, "Ein Rechteck muss vier Eck-Griffe besitzen.");
        Check.Equal(0, AnnotationResize.GetHandles(text).Count, "Text darf keine Größengriffe besitzen.");
        Check.True(AnnotationResize.TryGetHandlePosition(arrow, ResizeHandle.Start, out PointD startPosition) && startPosition == arrow.Start,
            "Start-Griff des Pfeils muss am Startpunkt liegen.");
        Check.True(AnnotationResize.TryGetHandlePosition(arrow, ResizeHandle.End, out PointD endPosition) && endPosition == arrow.End,
            "End-Griff des Pfeils muss am Endpunkt liegen.");
        Check.False(AnnotationResize.TryGetHandlePosition(arrow, ResizeHandle.TopLeft, out _),
            "Ein Pfeil besitzt keine Eck-Griffe.");
        Check.True(AnnotationResize.TryGetHandlePosition(rectangle, ResizeHandle.TopLeft, out PointD topLeft) && topLeft == new PointD(20, 30),
            "TopLeft muss an der linken oberen Ecke liegen.");
        Check.True(AnnotationResize.TryGetHandlePosition(rectangle, ResizeHandle.TopRight, out PointD topRight) && topRight == new PointD(80, 30),
            "TopRight muss an der rechten oberen Ecke liegen.");
        Check.True(AnnotationResize.TryGetHandlePosition(rectangle, ResizeHandle.BottomRight, out PointD bottomRight) && bottomRight == new PointD(80, 70),
            "BottomRight muss an der rechten unteren Ecke liegen.");
        Check.True(AnnotationResize.TryGetHandlePosition(rectangle, ResizeHandle.BottomLeft, out PointD bottomLeft) && bottomLeft == new PointD(20, 70),
            "BottomLeft muss an der linken unteren Ecke liegen.");
        Check.False(AnnotationResize.TryGetHandlePosition(rectangle, ResizeHandle.Start, out _),
            "Ein Rechteck besitzt keine Strecken-Griffe.");

        // Pfeil: Endpunkt ziehen, Startpunkt bleibt, Identität und Stil bleiben erhalten.
        Annotation? resizedArrow = AnnotationResize.Resize(arrow, ResizeHandle.End, new PointD(180, 130), bounds, constrain: false);
        Check.True(resizedArrow is ArrowAnnotation, "Das Ziehen des End-Griffs muss einen Pfeil liefern.");
        var newArrow = (ArrowAnnotation)resizedArrow!;
        Check.Equal(arrow.Id, newArrow.Id, "Größenänderung muss die Identität erhalten.");
        Check.Equal(arrow.Start, newArrow.Start, "Der Startpunkt muss beim Ziehen des End-Griffs fixiert bleiben.");
        Check.Equal(new PointD(180, 130), newArrow.End, "Der Endpunkt muss dem Zeiger folgen.");
        Check.Equal(arrow.Color, newArrow.Color, "Die Farbe muss erhalten bleiben.");
        Check.Equal(arrow.StrokeThickness, newArrow.StrokeThickness, "Die Linienstärke muss erhalten bleiben.");

        var movedStart = (ArrowAnnotation)AnnotationResize.Resize(arrow, ResizeHandle.Start, new PointD(5, 5), bounds, constrain: false)!;
        Check.Equal(new PointD(5, 5), movedStart.Start, "Der Startpunkt muss dem Zeiger folgen.");
        Check.Equal(arrow.End, movedStart.End, "Der Endpunkt muss beim Ziehen des Start-Griffs fixiert bleiben.");

        // Pfeil mit Umschalt-Rastung: 45°-Schritte vom fixierten Punkt aus.
        var horizontal = (ArrowAnnotation)AnnotationResize.Resize(arrow, ResizeHandle.End, new PointD(180, 45), bounds, constrain: true)!;
        Check.Equal(new PointD(180, 40), horizontal.End, "Umschalt muss den Pfeil auf die Waagerechte rasten.");

        // Begrenzung auf das Bild.
        var clampedArrow = (ArrowAnnotation)AnnotationResize.Resize(arrow, ResizeHandle.End, new PointD(500, -80), bounds, constrain: false)!;
        Check.Equal(new PointD(200, 0), clampedArrow.End, "Der Endpunkt muss auf die Bildgrenzen begrenzt werden.");

        // Rechteck: Ecke ziehen, gegenüberliegende Ecke bleibt fixiert.
        var larger = (RectangleAnnotation)AnnotationResize.Resize(
            rectangle, ResizeHandle.BottomRight, new PointD(150, 90), bounds, constrain: false)!;
        Check.Equal(rectangle.Id, larger.Id, "Größenänderung muss die Identität des Rechtecks erhalten.");
        Check.Equal(new RectD(20, 30, 130, 60), larger.Rect, "BottomRight muss die Größe von links oben aus ändern.");

        var shifted = (RectangleAnnotation)AnnotationResize.Resize(
            rectangle, ResizeHandle.TopLeft, new PointD(5, 10), bounds, constrain: false)!;
        Check.Equal(new RectD(5, 10, 75, 60), shifted.Rect, "TopLeft muss die Größe von rechts unten aus ändern.");

        var flipped = (RectangleAnnotation)AnnotationResize.Resize(
            rectangle, ResizeHandle.BottomRight, new PointD(0, 0), bounds, constrain: false)!;
        Check.Equal(new RectD(0, 0, 20, 30), flipped.Rect, "Über die feste Ecke hinaus muss das Rechteck normalisiert werden.");

        var clampedRect = (RectangleAnnotation)AnnotationResize.Resize(
            rectangle, ResizeHandle.TopRight, new PointD(400, -50), bounds, constrain: false)!;
        Check.Equal(new RectD(20, 0, 180, 70), clampedRect.Rect, "Der Zeiger muss für das Rechteck auf das Bild begrenzt werden.");

        // Quadrat mit Umschalt, inklusive Begrenzung durch den Bildrand.
        var square = (RectangleAnnotation)AnnotationResize.Resize(
            rectangle, ResizeHandle.BottomRight, new PointD(150, 60), new RectD(0, 0, 300, 300), constrain: true)!;
        Check.Equal(new RectD(20, 30, 130, 130), square.Rect, "Umschalt muss ein Quadrat mit der größeren Ausdehnung erzeugen.");

        var limitedSquare = (RectangleAnnotation)AnnotationResize.Resize(
            rectangle, ResizeHandle.BottomRight, new PointD(150, 60), new RectD(0, 0, 300, 120), constrain: true)!;
        Check.Equal(new RectD(20, 30, 90, 90), limitedSquare.Rect, "Das Quadrat muss vor dem Bildrand haltmachen.");

        var flippedSquare = (RectangleAnnotation)AnnotationResize.Resize(
            rectangle, ResizeHandle.BottomRight, new PointD(0, 0), bounds, constrain: true)!;
        Check.Equal(new RectD(0, 10, 20, 20), flippedSquare.Rect, "Quadrat-Rastung muss auch beim Überqueren der festen Ecke gelten.");

        // Linie: Griffe an Start und Ende, Umschalt-Rastung und Begrenzung.
        var line = new LineAnnotation(new PointD(30, 40), new PointD(120, 100), color, 5);
        Check.Equal(2, AnnotationResize.GetHandles(line).Count, "Eine Linie muss zwei Endpunkt-Griffe besitzen.");
        Check.True(AnnotationResize.TryGetHandlePosition(line, ResizeHandle.Start, out PointD lineStart) && lineStart == line.Start,
            "Start-Griff der Linie muss am Startpunkt liegen.");
        Check.True(AnnotationResize.TryGetHandlePosition(line, ResizeHandle.End, out PointD lineEnd) && lineEnd == line.End,
            "End-Griff der Linie muss am Endpunkt liegen.");
        Check.False(AnnotationResize.TryGetHandlePosition(line, ResizeHandle.TopLeft, out _),
            "Eine Linie besitzt keine Eck-Griffe.");

        var resizedLine = (LineAnnotation)AnnotationResize.Resize(line, ResizeHandle.End, new PointD(180, 130), bounds, constrain: false)!;
        Check.Equal(line.Id, resizedLine.Id, "Größenänderung muss die Identität der Linie erhalten.");
        Check.Equal(line.Start, resizedLine.Start, "Der Startpunkt der Linie muss fixiert bleiben.");
        Check.Equal(new PointD(180, 130), resizedLine.End, "Der Endpunkt der Linie muss dem Zeiger folgen.");
        Check.Equal(line.Color, resizedLine.Color, "Die Farbe der Linie muss erhalten bleiben.");
        Check.Equal(line.StrokeThickness, resizedLine.StrokeThickness, "Die Linienstärke muss erhalten bleiben.");

        var movedLineStart = (LineAnnotation)AnnotationResize.Resize(line, ResizeHandle.Start, new PointD(5, 5), bounds, constrain: false)!;
        Check.Equal(new PointD(5, 5), movedLineStart.Start, "Der Startpunkt der Linie muss dem Zeiger folgen.");
        Check.Equal(line.End, movedLineStart.End, "Der Endpunkt der Linie muss fixiert bleiben.");

        var horizontalLine = (LineAnnotation)AnnotationResize.Resize(line, ResizeHandle.End, new PointD(180, 45), bounds, constrain: true)!;
        Check.Equal(new PointD(180, 40), horizontalLine.End, "Umschalt muss die Linie auf die Waagerechte rasten.");

        var clampedLine = (LineAnnotation)AnnotationResize.Resize(line, ResizeHandle.End, new PointD(500, -80), bounds, constrain: false)!;
        Check.Equal(new PointD(200, 0), clampedLine.End, "Der Endpunkt der Linie muss auf die Bildgrenzen begrenzt werden.");
        Check.True(AnnotationResize.Resize(line, ResizeHandle.TopLeft, new PointD(50, 50), bounds, false) is null,
            "Unpassender Griff muss für Linien null liefern.");

        // Ellipse: vier Eck-Griffe, gegenüberliegende Ecke bleibt fixiert.
        var ellipse = new EllipseAnnotation(new RectD(20, 30, 60, 40), color, 3);
        Check.Equal(4, AnnotationResize.GetHandles(ellipse).Count, "Eine Ellipse muss vier Eck-Griffe besitzen.");
        Check.True(AnnotationResize.TryGetHandlePosition(ellipse, ResizeHandle.TopRight, out PointD ellipseTopRight) && ellipseTopRight == new PointD(80, 30),
            "TopRight der Ellipse muss an der rechten oberen Ecke liegen.");
        Check.False(AnnotationResize.TryGetHandlePosition(ellipse, ResizeHandle.Start, out _),
            "Eine Ellipse besitzt keine Strecken-Griffe.");

        var largerEllipse = (EllipseAnnotation)AnnotationResize.Resize(
            ellipse, ResizeHandle.BottomRight, new PointD(150, 90), bounds, constrain: false)!;
        Check.Equal(ellipse.Id, largerEllipse.Id, "Größenänderung muss die Identität der Ellipse erhalten.");
        Check.Equal(new RectD(20, 30, 130, 60), largerEllipse.Rect, "BottomRight muss die Ellipse von links oben aus ändern.");
        Check.Equal(ellipse.Color, largerEllipse.Color, "Die Farbe der Ellipse muss erhalten bleiben.");
        Check.Equal(ellipse.StrokeThickness, largerEllipse.StrokeThickness, "Die Linienstärke der Ellipse muss erhalten bleiben.");

        var shiftedEllipse = (EllipseAnnotation)AnnotationResize.Resize(
            ellipse, ResizeHandle.TopLeft, new PointD(5, 10), bounds, constrain: false)!;
        Check.Equal(new RectD(5, 10, 75, 60), shiftedEllipse.Rect, "TopLeft muss die Ellipse von rechts unten aus ändern.");

        var circular = (EllipseAnnotation)AnnotationResize.Resize(
            ellipse, ResizeHandle.BottomRight, new PointD(150, 60), new RectD(0, 0, 300, 300), constrain: true)!;
        Check.Equal(new RectD(20, 30, 130, 130), circular.Rect, "Umschalt muss aus der Ellipse einen Kreis erzeugen.");
        Check.True(AnnotationResize.Resize(ellipse, ResizeHandle.End, new PointD(50, 50), bounds, false) is null,
            "Strecken-Griff darf für Ellipsen null liefern.");

        // Nummern-Plaketten und Text skalieren nicht über Griffe.
        var number = new NumberAnnotation(new PointD(50, 50), 1, color, 24);
        Check.Equal(0, AnnotationResize.GetHandles(number).Count, "Nummern-Plaketten dürfen keine Größengriffe besitzen.");
        Check.False(AnnotationResize.TryGetHandlePosition(number, ResizeHandle.TopLeft, out _),
            "Nummern-Plaketten dürfen keine Griffposition liefern.");
        Check.True(AnnotationResize.Resize(number, ResizeHandle.TopLeft, new PointD(50, 50), bounds, false) is null,
            "Nummern-Plaketten dürfen nicht über Griffe skaliert werden.");

        // Nicht unterstützte Fälle.
        Check.True(AnnotationResize.Resize(text, ResizeHandle.TopLeft, new PointD(50, 50), bounds, false) is null,
            "Text darf nicht skaliert werden.");
        Check.True(AnnotationResize.Resize(arrow, ResizeHandle.TopLeft, new PointD(50, 50), bounds, false) is null,
            "Unpassender Griff muss null liefern.");
        Check.True(AnnotationResize.Resize(rectangle, ResizeHandle.End, new PointD(50, 50), bounds, false) is null,
            "Strecken-Griff darf für Rechtecke null liefern.");
        Check.True(AnnotationResize.Resize(arrow, ResizeHandle.End, new PointD(double.NaN, 50), bounds, false) is null,
            "Nicht-finite Zeigerkoordinaten müssen null liefern.");
        Check.True(AnnotationResize.Resize(arrow, ResizeHandle.End, new PointD(50, 50), RectD.Empty, false) is null,
            "Ohne gültige Bildgrenzen muss null geliefert werden.");
        Check.Throws<ArgumentNullException>(() => AnnotationResize.GetHandles(null!), "Null-Annotation muss abgelehnt werden.");
    }

    public static void LineEllipseAndNumber_ComputeBoundsAndTranslate()
    {
        var color = ArgbColor.FromRgb(0xE5, 0x39, 0x35);

        // Linie: Begrenzung inklusive Strichstärke, auch bei achsenparallelen Linien.
        var diagonal = new LineAnnotation(new PointD(10, 20), new PointD(110, 80), color, 4);
        Check.Equal(new RectD(8, 18, 104, 64), diagonal.VisualBounds, "Diagonale Linie muss die halbe Strichstärke einschließen.");
        var horizontal = new LineAnnotation(new PointD(10, 50), new PointD(100, 50), color, 4);
        Check.Equal(new RectD(8, 48, 94, 4), horizontal.VisualBounds, "Waagerechte Linie muss ihre Strichstärke als Höhe behalten.");

        var movedLine = (LineAnnotation)diagonal.Translate(5, -10);
        Check.Equal(diagonal.Id, movedLine.Id, "Verschieben darf die Identität der Linie nicht ändern.");
        Check.Equal(new PointD(15, 10), movedLine.Start, "Linienstart muss verschoben werden.");
        Check.Equal(new PointD(115, 70), movedLine.End, "Linienende muss verschoben werden.");

        // Ellipse: Begrenzung ist das umschließende Rechteck; Verschieben erhält die Größe.
        var ellipse = new EllipseAnnotation(new RectD(20, 30, 100, 60), color, 3);
        Check.Equal(ellipse.Rect, ellipse.VisualBounds, "Ellipsenbegrenzung muss dem Rechteck entsprechen.");
        var movedEllipse = (EllipseAnnotation)ellipse.Translate(-5, 15);
        Check.Equal(ellipse.Id, movedEllipse.Id, "Verschieben darf die Identität der Ellipse nicht ändern.");
        Check.Equal(new RectD(15, 45, 100, 60), movedEllipse.Rect, "Ellipse muss verschoben werden und ihre Größe behalten.");

        // Nummern-Plakette: Durchmesser wächst mit Schriftgröße und Stellenzahl.
        Check.Equal(NumberBadgeGeometry.MinimumDiameter, NumberBadgeGeometry.GetDiameter(8, 1), "Kleine Schriftgrößen müssen den Mindestdurchmesser erhalten.");
        Check.Near(36, NumberBadgeGeometry.GetDiameter(24, 9), 1e-9, "Einstellige Nummern erhalten den Faktor 1,5.");
        Check.Near(44.4, NumberBadgeGeometry.GetDiameter(24, 10), 1e-9, "Zweistellige Nummern erhalten mehr Platz.");
        Check.Near(52.8, NumberBadgeGeometry.GetDiameter(24, 100), 1e-9, "Dreistellige Nummern erhalten noch mehr Platz.");
        Check.Equal(new RectD(76, 76, 48, 48), NumberBadgeGeometry.GetBounds(new PointD(100, 100), 32, 1),
            "Plakettenbegrenzung muss um den Mittelpunkt zentriert sein.");
        Check.Equal(new RectD(76, 76, 48, 48), new NumberAnnotation(new PointD(100, 100), 1, color, 32).VisualBounds,
            "VisualBounds der Nummer muss der Plakettenbegrenzung entsprechen.");

        var number = new NumberAnnotation(new PointD(100, 100), 7, color, 32);
        var movedNumber = (NumberAnnotation)number.Translate(4, -6);
        Check.Equal(number.Id, movedNumber.Id, "Verschieben darf die Identität der Nummer nicht ändern.");
        Check.Equal(new PointD(104, 94), movedNumber.Center, "Mittelpunkt der Nummer muss verschoben werden.");
        Check.Equal(number.Number, movedNumber.Number, "Nummer muss erhalten bleiben.");
        Check.Equal(number.FontSize, movedNumber.FontSize, "Schriftgröße muss erhalten bleiben.");
        Check.Throws<ArgumentOutOfRangeException>(() => new NumberAnnotation(new PointD(0, 0), 0, color, 24),
            "Nummern müssen mindestens 1 sein.");
        Check.Throws<ArgumentOutOfRangeException>(() => new NumberAnnotation(new PointD(0, 0), 1, color, 0),
            "Die Schriftgröße muss positiv sein.");

        // Kontrastfarbe für den Schriftzug im Kreis.
        Check.Equal(ArgbColor.White, ArgbColor.GetContrastTextColor(ArgbColor.FromRgb(0xE5, 0x39, 0x35)), "Auf Rot muss weiße Schrift verwendet werden.");
        Check.Equal(ArgbColor.White, ArgbColor.GetContrastTextColor(ArgbColor.Black), "Auf Schwarz muss weiße Schrift verwendet werden.");
        Check.Equal(ArgbColor.Black, ArgbColor.GetContrastTextColor(ArgbColor.White), "Auf Weiß muss dunkle Schrift verwendet werden.");
        Check.Equal(ArgbColor.Black, ArgbColor.GetContrastTextColor(ArgbColor.FromRgb(0xFD, 0xD8, 0x35)), "Auf Gelb muss dunkle Schrift verwendet werden.");
    }
}
