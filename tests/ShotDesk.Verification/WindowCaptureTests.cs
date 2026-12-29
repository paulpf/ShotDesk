using System.Windows;
using System.Windows.Media.Imaging;
using ShotDesk.App.Capture;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>
/// Tests für die Fensteraufnahme: Auswahl-Logik der Fensterliste, Zuschneiden der
/// Grenzen und die Hover-/Klickauswahl der Überlagerungsansicht. Die Tests sind
/// unabhängig von einem aktiven Desktop, da die Ansicht mit einem synthetischen
/// Standbild und einer festen Fensterliste arbeitet.
/// </summary>
internal static class WindowCaptureTests
{
    public static void WindowCaptureService_HitTestsClipsAndFiltersShellClasses()
    {
        var top = new CapturableWindow(new IntPtr(2), new PixelRect(200, 100, 300, 200), "Oben", "TestFenster");
        var below = new CapturableWindow(new IntPtr(1), new PixelRect(0, 250, 600, 250), "Unten", "TestFenster");
        CapturableWindow[] windows = [top, below];

        // Z-Reihenfolge: Das zuerst gelistete Fenster liegt oben und gewinnt bei Überlappung.
        Check.True(ReferenceEquals(top, WindowCaptureService.HitTest(windows, 200, 100)),
            "Linke obere Kante muss zum Fenster gehören.");
        Check.True(ReferenceEquals(top, WindowCaptureService.HitTest(windows, 499, 299)),
            "Die letzte Pixelspalte und -zeile vor der rechten unteren Kante muss noch zum Fenster gehören.");
        Check.True(ReferenceEquals(top, WindowCaptureService.HitTest(windows, 450, 280)),
            "Überlappender Punkt muss das oberste Fenster treffen.");
        Check.True(ReferenceEquals(below, WindowCaptureService.HitTest(windows, 500, 280)),
            "Außerhalb des oberen Fensters muss das darunterliegende Fenster treffen.");
        Check.True(ReferenceEquals(below, WindowCaptureService.HitTest(windows, 599, 499)),
            "Letzter Pixel des unteren Fensters muss noch treffen.");
        Check.True(WindowCaptureService.HitTest(windows, 600, 280) is null,
            "Rechte Kante (X + Breite) darf nicht mehr zum Fenster gehören.");
        Check.True(WindowCaptureService.HitTest(windows, 100, 500) is null,
            "Untere Kante (Y + Höhe) darf nicht mehr zum Fenster gehören.");
        Check.True(WindowCaptureService.HitTest(windows, 1000, 1000) is null,
            "Punkt außerhalb aller Fenster darf kein Fenster liefern.");
        Check.True(WindowCaptureService.HitTest(Array.Empty<CapturableWindow>(), 10, 10) is null,
            "Leere Fensterliste darf kein Fenster liefern.");
        Check.True(WindowCaptureService.HitTest(
                [new CapturableWindow(new IntPtr(3), PixelRect.Empty, "Leer", "Test")], 0, 0) is null,
            "Leere Fenstergrenzen dürfen nie treffen.");

        // Zuschneiden auf den virtuellen Desktop, auch mit negativen Koordinaten.
        PixelRect virtualBounds = new(0, 0, 1280, 720);
        Check.Equal(new PixelRect(0, 0, 380, 290),
            WindowCaptureService.ClipToBounds(new PixelRect(-20, -10, 400, 300), virtualBounds),
            "Über den linken oberen Rand ragende Grenzen müssen zugeschnitten werden.");
        Check.Equal(new PixelRect(1200, 680, 80, 40),
            WindowCaptureService.ClipToBounds(new PixelRect(1200, 680, 300, 300), virtualBounds),
            "Über den rechten unteren Rand ragende Grenzen müssen zugeschnitten werden.");
        Check.Equal(PixelRect.Empty,
            WindowCaptureService.ClipToBounds(new PixelRect(1300, 700, 100, 100), virtualBounds),
            "Vollständig außerhalb liegende Grenzen müssen leer werden.");
        Check.Equal(new PixelRect(-100, -50, 150, 50),
            WindowCaptureService.ClipToBounds(
                new PixelRect(-150, -100, 200, 100),
                new PixelRect(-100, -50, 1000, 800)),
            "Zuschneiden muss auch bei negativem Ursprung (Monitor links/oberhalb) funktionieren.");
        Check.Equal(PixelRect.Empty,
            WindowCaptureService.ClipToBounds(PixelRect.Empty, virtualBounds),
            "Leere Grenzen müssen leer bleiben.");
        Check.Equal(PixelRect.Empty,
            WindowCaptureService.ClipToBounds(new PixelRect(0, 0, 100, 100), PixelRect.Empty),
            "Leerer Clipbereich muss leer liefern.");
        Check.Equal(new PixelRect(10, 20, 30, 40),
            WindowCaptureService.ClipToBounds(new PixelRect(10, 20, 30, 40), new PixelRect(0, 0, 100, 100)),
            "Vollständig enthaltene Grenzen müssen unverändert bleiben.");

        // Shell-Klassen werden unabhängig von der Groß-/Kleinschreibung erkannt.
        Check.True(WindowCaptureService.IsShellWindowClass("Progman"), "Progman (Desktop) muss als Shell-Fenster gelten.");
        Check.True(WindowCaptureService.IsShellWindowClass("WorkerW"), "WorkerW (Desktop) muss als Shell-Fenster gelten.");
        Check.True(WindowCaptureService.IsShellWindowClass("Shell_TrayWnd"), "Taskleiste muss als Shell-Fenster gelten.");
        Check.True(WindowCaptureService.IsShellWindowClass("shell_traywnd"), "Klassenvergleich muss Groß-/Kleinschreibung ignorieren.");
        Check.True(WindowCaptureService.IsShellWindowClass("Shell_SecondaryTrayWnd"), "Taskleiste auf Nebenmonitoren muss als Shell-Fenster gelten.");
        Check.False(WindowCaptureService.IsShellWindowClass("Notepad"), "Normale Anwendungsfenster dürfen nicht als Shell gelten.");
        Check.False(WindowCaptureService.IsShellWindowClass(string.Empty), "Leerer Klassenname darf nicht als Shell gelten.");
    }

    public static void WindowCaptureService_EnumeratesOnlyForeignClippedWindows()
    {
        PixelRect virtualBounds = ScreenCapturer.GetVirtualScreenBounds();
        IReadOnlyList<CapturableWindow> windows = WindowCaptureService.GetCapturableWindows();

        uint ownProcessId = (uint)Environment.ProcessId;
        foreach (CapturableWindow window in windows)
        {
            Check.True(window.Handle != IntPtr.Zero, "Jedes gelieferte Fenster muss ein gültiges Handle besitzen.");
            Check.False(window.Bounds.IsEmpty, "Jedes gelieferte Fenster muss sichtbare Grenzen besitzen.");
            Check.Equal(window.Bounds, WindowCaptureService.ClipToBounds(window.Bounds, virtualBounds),
                "Gelieferte Fenstergrenzen müssen vollständig innerhalb des virtuellen Desktops liegen.");
            Check.True(window.Bounds.X >= virtualBounds.X && window.Bounds.Y >= virtualBounds.Y &&
                       (long)window.Bounds.X + window.Bounds.Width <= (long)virtualBounds.X + virtualBounds.Width &&
                       (long)window.Bounds.Y + window.Bounds.Height <= (long)virtualBounds.Y + virtualBounds.Height,
                "Fenstergrenzen müssen innerhalb des virtuellen Desktops liegen.");

            _ = NativeMethods.GetWindowThreadProcessId(window.Handle, out uint processId);
            Check.True(processId != ownProcessId,
                "Fenster des eigenen Prozesses dürfen nicht in der Aufnahmeliste erscheinen.");
            Check.False(WindowCaptureService.IsShellWindowClass(window.ClassName),
                $"Shell-Fenster der Klasse „{window.ClassName}“ dürfen nicht in der Aufnahmeliste erscheinen.");
            Check.True(NativeMethods.IsWindowVisible(window.Handle),
                "Unsichtbare Fenster dürfen nicht in der Aufnahmeliste erscheinen.");
            Check.False(NativeMethods.IsIconic(window.Handle),
                "Minimierte Fenster dürfen nicht in der Aufnahmeliste erscheinen.");
        }
    }

    public static void WindowCaptureOverlayView_HighlightsAndSelectsWindowUnderCursor()
    {
        // Synthetisches Standbild im Format 800 × 600; der virtuelle Desktop beginnt
        // absichtlich bei negativen Koordinaten, um die Umrechnung zu prüfen.
        BitmapSource snapshot = IntegrationTests.CreateBackdrop(800, 600);
        var virtualBounds = new PixelRect(-100, 50, 800, 600);
        var top = new CapturableWindow(new IntPtr(2), new PixelRect(200, 100, 300, 200), "Top-Fenster", "TestFenster");
        var below = new CapturableWindow(new IntPtr(1), new PixelRect(0, 250, 600, 250), "Unteres Fenster", "TestFenster");
        var partiallyVisible = new CapturableWindow(new IntPtr(3), new PixelRect(-150, 50, 200, 100), "Teilweise sichtbar", "TestFenster");
        CapturableWindow[] windows = [top, below, partiallyVisible];

        var view = new WindowCaptureOverlayView(snapshot, virtualBounds, windows);
        view.Measure(new Size(800, 600));
        view.Arrange(new Rect(0, 0, 800, 600));
        Check.Near(800, view.ActualWidth, 1e-9, "Ansicht muss die arrangierte Breite annehmen.");
        Check.Near(600, view.ActualHeight, 1e-9, "Ansicht muss die arrangierte Höhe annehmen.");

        // Physische Fenstergrenzen relativ zum Standbild:
        // top:    (200,100)-(500,300) -> relativ (300, 50, 300, 200)
        // below:  (0,250)-(600,500)   -> relativ (100, 200, 600, 250)
        // partial:(-150,50)-(50,150)  -> sichtbar relativ (0, 0, 150, 100)
        Check.Equal(new Rect(300, 50, 300, 200), view.GetHighlightRect(top),
            "Hervorhebung des oberen Fensters muss um den Ursprung des virtuellen Desktops verschoben sein.");
        Check.Equal(new Rect(100, 200, 600, 250), view.GetHighlightRect(below),
            "Hervorhebung des unteren Fensters muss korrekt umgerechnet werden.");
        Check.Equal(new Rect(0, 0, 150, 100), view.GetHighlightRect(partiallyVisible),
            "Über den Bildschirmrand ragende Fenster müssen für die Hervorhebung zugeschnitten werden.");

        // Hover-Ermittlung: Ansichtspunkt -> Standbildpixel -> physischer Bildschirmpunkt.
        Check.True(ReferenceEquals(top, view.HitTestViewPoint(new Point(450, 150))),
            "Punkt in der Mitte des oberen Fensters muss dieses treffen.");
        Check.True(ReferenceEquals(top, view.HitTestViewPoint(new Point(400, 230))),
            "Bei Überlappung muss das oberste Fenster gewinnen.");
        Check.True(ReferenceEquals(below, view.HitTestViewPoint(new Point(150, 250))),
            "Punkt im unteren Fenster muss dieses treffen.");
        Check.True(ReferenceEquals(partiallyVisible, view.HitTestViewPoint(new Point(50, 80))),
            "Punkt im sichtbaren Teil eines angeschnittenen Fensters muss es treffen.");
        Check.True(view.HitTestViewPoint(new Point(750, 450)) is null,
            "Punkt auf dem Desktop ohne Fenster darf kein Fenster treffen.");
        Check.True(view.HitTestViewPoint(new Point(599, 150)) is not null &&
                   ReferenceEquals(top, view.HitTestViewPoint(new Point(599, 150))),
            "Letzter Pixel links der rechten Fensterkante muss das obere Fenster treffen.");
        Check.True(view.HitTestViewPoint(new Point(600, 150)) is null,
            "Direkt rechts neben dem oberen Fenster darf kein Fenster getroffen werden.");
        Check.True(view.HitTestViewPoint(new Point(-1, 10)) is null,
            "Punkte außerhalb der Ansicht dürfen kein Fenster treffen.");

        // Hover-Zustand und Cursor.
        view.UpdateHover(new Point(450, 150));
        Check.True(ReferenceEquals(top, view.HoveredWindow), "Hover muss das obere Fenster hervorheben.");
        view.UpdateHover(new Point(150, 250));
        Check.True(ReferenceEquals(below, view.HoveredWindow), "Hover muss beim Wechsel das untere Fenster hervorheben.");
        view.UpdateHover(new Point(750, 450));
        Check.True(view.HoveredWindow is null, "Hover über einer Lücke muss die Hervorhebung entfernen.");
        view.UpdateHover(new Point(450, 150));
        view.UpdateHover(null);
        Check.True(view.HoveredWindow is null, "Verlassen der Ansicht muss die Hervorhebung entfernen.");

        // Klickauswahl: relativ zum Standbild, nicht relativ zum Bildschirm.
        var selections = new List<Int32Rect>();
        view.SelectionCompleted += (_, rect) => selections.Add(rect);
        Check.True(view.SelectAtViewPoint(new Point(450, 150)), "Klick auf ein Fenster muss eine Auswahl liefern.");
        Check.Equal(1, selections.Count, "Klick auf ein Fenster muss genau ein Auswahlereignis auslösen.");
        Check.Equal(new Int32Rect(300, 50, 300, 200), selections[0],
            "Auswahl des oberen Fensters muss dessen sichtbare Grenzen relativ zum Standbild liefern.");

        Check.True(view.SelectAtViewPoint(new Point(400, 230)), "Klick auf eine Überlappung muss das obere Fenster wählen.");
        Check.Equal(new Int32Rect(300, 50, 300, 200), selections[1],
            "Überlappung muss relativ zum obersten Fenster ausgewählt werden.");

        Check.True(view.SelectAtViewPoint(new Point(50, 80)), "Klick auf ein angeschnittenes Fenster muss gelingen.");
        Check.Equal(new Int32Rect(0, 0, 150, 100), selections[2],
            "Angeschnittenes Fenster muss auf den sichtbaren Bildbereich zugeschnitten werden.");

        Check.False(view.SelectAtViewPoint(new Point(750, 450)), "Klick auf den Desktop darf keine Auswahl auslösen.");
        Check.Equal(3, selections.Count, "Klicks ohne Fenster dürfen kein Auswahlereignis auslösen.");

        // Rechtsklick / Abbruch.
        int cancelRequests = 0;
        view.CancelRequested += (_, _) => cancelRequests++;
        view.RequestCancel();
        Check.Equal(1, cancelRequests, "Abbruch muss genau ein CancelRequested-Ereignis auslösen.");

        // Skalierte Darstellung: 800 × 600 Pixel auf 400 × 300 DIPs (Faktor 0,5).
        var scaledView = new WindowCaptureOverlayView(snapshot, virtualBounds, windows);
        scaledView.Measure(new Size(400, 300));
        scaledView.Arrange(new Rect(0, 0, 400, 300));
        Check.Equal(new Rect(150, 25, 150, 100), scaledView.GetHighlightRect(top),
            "Hervorhebung muss bei halbierter Darstellung mitskaliert werden.");
        Check.True(ReferenceEquals(top, scaledView.HitTestViewPoint(new Point(225, 75))),
            "Trefferprüfung muss DIP-Koordinaten in Standbildpixel umrechnen.");
        Check.True(scaledView.HitTestViewPoint(new Point(300, 75)) is null,
            "Rechte Kante des oberen Fensters darf in der skalierten Ansicht nicht mehr treffen.");

        var scaledSelections = new List<Int32Rect>();
        scaledView.SelectionCompleted += (_, rect) => scaledSelections.Add(rect);
        Check.True(scaledView.SelectAtViewPoint(new Point(225, 75)), "Klick in skaliertem Fenster muss gelingen.");
        Check.Equal(new Int32Rect(300, 50, 300, 200), scaledSelections[0],
            "Auswahl muss unabhängig von der Darstellungsskalierung in Standbildpixeln gemeldet werden.");

        // Konstruktorvalidierung.
        Check.Throws<ArgumentNullException>(
            () => _ = new WindowCaptureOverlayView(null!, virtualBounds, windows),
            "Null als Standbild muss abgelehnt werden.");
        Check.Throws<ArgumentOutOfRangeException>(
            () => _ = new WindowCaptureOverlayView(snapshot, PixelRect.Empty, windows),
            "Leere Bildschirmgrenzen müssen abgelehnt werden.");
        Check.Throws<ArgumentNullException>(
            () => _ = new WindowCaptureOverlayView(snapshot, virtualBounds, null!),
            "Null als Fensterliste muss abgelehnt werden.");
    }
}
