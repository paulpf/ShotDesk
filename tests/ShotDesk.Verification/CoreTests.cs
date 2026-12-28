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
}
