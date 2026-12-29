using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ShotDesk.App;
using ShotDesk.App.Capture;
using ShotDesk.App.Editor;
using ShotDesk.App.Rendering;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>
/// Oberflächennaher Integrationstest: Er instanziiert das echte Hauptfenster mit den
/// Ressourcen aus App.xaml, lädt einen synthetischen Screenshot und bedient die
/// Schaltflächen und Werkzeugoptionen über die tatsächlich verdrahteten Ereignisse.
/// Nicht simulierbar sind in einer getrennten RDP-Sitzung echte Mausgesten auf dem
/// Desktop, der native Dateiauswahldialog und der Bildschirmaufnahme-Desktop.
/// </summary>
internal static class UiTests
{
    private const int ImageWidth = 1600;
    private const int ImageHeight = 900;

    public static void MainWindow_FullEditorWorkflow(string outputDirectory)
    {
        EnsureApplication();

        MainWindow? window = null;
        try
        {
            window = new MainWindow();
            window.Show();
            PumpDispatcher();

            AnnotationDocument document = GetField<AnnotationDocument>(window, "_document");
            EditorView editor = GetField<EditorView>(window, "_editor");

            Button captureButton = Find<Button>(window, "CaptureButton");
            Button saveButton = Find<Button>(window, "SaveButton");
            Button copyButton = Find<Button>(window, "CopyButton");
            Button undoButton = Find<Button>(window, "UndoButton");
            Button redoButton = Find<Button>(window, "RedoButton");
            Button zoomOutButton = Find<Button>(window, "ZoomOutButton");
            Button zoomInButton = Find<Button>(window, "ZoomInButton");
            Button fitButton = Find<Button>(window, "FitButton");
            Button deleteButton = Find<Button>(window, "DeleteButton");
            TextBlock dirtyIndicator = Find<TextBlock>(window, "DirtyIndicator");
            TextBlock zoomLabel = Find<TextBlock>(window, "ZoomLabel");
            TextBlock imageInfoText = Find<TextBlock>(window, "ImageInfoText");
            TextBlock statusZoomText = Find<TextBlock>(window, "StatusZoomText");
            TextBlock statusText = Find<TextBlock>(window, "StatusText");
            Grid emptyState = Find<Grid>(window, "EmptyState");
            Border editorHost = Find<Border>(window, "EditorHost");
            StackPanel toolPanel = Find<StackPanel>(window, "ToolPanel");
            RadioButton selectToolButton = Find<RadioButton>(window, "SelectToolButton");
            RadioButton arrowToolButton = Find<RadioButton>(window, "ArrowToolButton");
            RadioButton textToolButton = Find<RadioButton>(window, "TextToolButton");

            // --- Leerzustand ---------------------------------------------------------
            Check.Equal("ShotDesk – Screenshot-Editor", window.Title, "Leerer Fenstertitel muss den Produktnamen zeigen.");
            Check.Equal(Visibility.Visible, emptyState.Visibility, "Leerzustand muss sichtbar sein.");
            Check.Equal(Visibility.Collapsed, editorHost.Visibility, "Editor muss anfangs ausgeblendet sein.");
            Check.False(toolPanel.IsEnabled, "Werkzeugleiste muss ohne Bild deaktiviert sein.");
            Check.False(saveButton.IsEnabled, "Speichern muss ohne Bild deaktiviert sein.");
            Check.False(copyButton.IsEnabled, "Kopieren muss ohne Bild deaktiviert sein.");
            Check.False(undoButton.IsEnabled || redoButton.IsEnabled, "Undo/Redo müssen ohne Bild deaktiviert sein.");
            Check.False(zoomInButton.IsEnabled || zoomOutButton.IsEnabled || fitButton.IsEnabled,
                "Zoom-Schaltflächen müssen ohne Bild deaktiviert sein.");
            Check.False(deleteButton.IsEnabled, "Löschen muss ohne Auswahl deaktiviert sein.");
            Check.True(captureButton.IsEnabled, "Aufnehmen muss im Leerzustand verfügbar sein.");
            Check.Equal("Kein Screenshot", imageInfoText.Text, "Bildinfo muss den Leerzustand anzeigen.");
            Check.Equal("Bereit.", statusText.Text, "Startstatus muss „Bereit.“ sein.");
            Check.Equal(Visibility.Collapsed, dirtyIndicator.Visibility, "Leeres Dokument darf nicht als ungespeichert gelten.");

            // --- Screenshot laden ----------------------------------------------------
            BitmapSource screenshot = IntegrationTests.CreateBackdrop(ImageWidth, ImageHeight);
            window.LoadScreenshot(screenshot);
            PumpDispatcher();

            Check.Equal(Visibility.Collapsed, emptyState.Visibility, "Nach dem Laden muss der Leerzustand verschwinden.");
            Check.Equal(Visibility.Visible, editorHost.Visibility, "Nach dem Laden muss der Editor sichtbar sein.");
            Check.True(ReferenceEquals(screenshot, editor.Screenshot), "Editor muss den geladenen Screenshot anzeigen.");
            Check.True(window.Title.StartsWith("ShotDesk – ", StringComparison.Ordinal) && window.Title.EndsWith("Unbenannt", StringComparison.Ordinal),
                $"Fenstertitel muss auf den unbenannten Screenshot zeigen, war aber „{window.Title}“.");
            Check.True(saveButton.IsEnabled && copyButton.IsEnabled && fitButton.IsEnabled,
                "Speichern, Kopieren und Einpassen müssen mit Bild aktiv sein.");
            Check.False(undoButton.IsEnabled || redoButton.IsEnabled, "Frisch geladener Screenshot darf keine Historie haben.");
            Check.True(toolPanel.IsEnabled, "Werkzeugleiste muss mit Bild aktiv sein.");
            Check.False(deleteButton.IsEnabled, "Löschen muss ohne Auswahl deaktiviert bleiben.");
            Check.Equal("1600 × 900 px", imageInfoText.Text, "Bildinfo muss die Pixelmaße zeigen.");
            Check.Equal(Visibility.Collapsed, dirtyIndicator.Visibility, "Frisch geladener Screenshot darf nicht als geändert gelten.");

            double fitZoom = editor.Zoom;
            Check.True(fitZoom > EditorView.MinZoom && fitZoom <= 1.0,
                $"Einpassen muss den großen Screenshot verkleinern, Zoom war {fitZoom}.");
            Check.Equal($"{Math.Round(fitZoom * 100):0} %", zoomLabel.Text, "Zoom-Anzeige muss den Einpasswert zeigen.");
            Check.Equal($"Zoom {Math.Round(fitZoom * 100):0} %", statusZoomText.Text, "Statusleiste muss den Zoom zeigen.");
            Check.True(zoomInButton.IsEnabled, "Vergrößern muss unterhalb des Maximalzooms verfügbar sein.");

            // --- Zoom über Schaltflächen --------------------------------------------
            editor.SetZoom(0.5);
            Check.Equal("50 %", zoomLabel.Text, "Zoom-Anzeige muss nach SetZoom aktualisiert sein.");
            RaiseClick(zoomInButton);
            Check.Near(0.67, editor.Zoom, 1e-9, "Vergrößern muss zur nächsten Zoomstufe (67 %) führen.");
            Check.Equal("67 %", zoomLabel.Text, "Zoom-Anzeige muss 67 % zeigen.");
            RaiseClick(zoomOutButton);
            Check.Near(0.5, editor.Zoom, 1e-9, "Verkleinern muss zur vorherigen Zoomstufe (50 %) zurückführen.");
            Check.Equal("50 %", zoomLabel.Text, "Zoom-Anzeige muss 50 % zeigen.");
            RaiseClick(fitButton);
            Check.Near(fitZoom, editor.Zoom, 1e-6, "Einpassen muss den ursprünglichen Einpass-Zoom wiederherstellen.");
            editor.SetZoom(EditorView.MaxZoom);
            Check.False(zoomInButton.IsEnabled, "Vergrößern muss beim Maximalzoom deaktiviert sein.");
            Check.True(zoomOutButton.IsEnabled, "Verkleinern muss beim Maximalzoom aktiv sein.");
            editor.SetZoom(EditorView.MinZoom);
            Check.False(zoomOutButton.IsEnabled, "Verkleinern muss beim Minimalzoom deaktiviert sein.");
            RaiseClick(fitButton);
            Check.Near(fitZoom, editor.Zoom, 1e-6, "Einpassen muss aus dem Minimalzoom heraus funktionieren.");

            // --- Werkzeug und Stil ---------------------------------------------------
            Check.Equal(EditorTool.Select, editor.ActiveTool, "Auswahlwerkzeug muss der Startmodus sein.");
            arrowToolButton.IsChecked = true;
            Check.Equal(EditorTool.Arrow, editor.ActiveTool, "Pfeil-Schaltfläche muss das aktive Werkzeug umschalten.");

            RadioButton blueSwatch = FindRadioByTag(toolPanel, "Colors", "#FF1E88E5");
            RadioButton thickness6 = FindRadioByTag(toolPanel, "Thickness", "6");
            RadioButton fontSize32 = FindRadioByTag(toolPanel, "FontSize", "32");
            blueSwatch.IsChecked = true;
            thickness6.IsChecked = true;
            fontSize32.IsChecked = true;
            Check.Equal(new ArgbColor(255, 0x1E, 0x88, 0xE5), editor.CurrentColor, "Gewählte Farbe muss im Editor ankommen.");
            Check.Near(6, editor.CurrentStrokeThickness, 1e-9, "Gewählte Linienstärke muss im Editor ankommen.");
            Check.Near(32, editor.CurrentFontSize, 1e-9, "Gewählte Schriftgröße muss im Editor ankommen.");

            // --- Annotationen, Dirty-Tracking, Undo/Redo ----------------------------
            var arrow = new ArrowAnnotation(
                new PointD(100, 100),
                new PointD(900, 400),
                editor.CurrentColor,
                editor.CurrentStrokeThickness);
            document.Add(arrow);
            PumpDispatcher();

            Check.Equal(1, document.Annotations.Count, "Pfeil muss im Dokument liegen.");
            Check.Equal(Visibility.Visible, dirtyIndicator.Visibility, "Änderung muss den Ungespeichert-Hinweis zeigen.");
            Check.True(window.Title.EndsWith(" *", StringComparison.Ordinal), "Fenstertitel muss ungespeicherte Änderungen markieren.");
            Check.True(undoButton.IsEnabled, "Nach einer Änderung muss Rückgängig verfügbar sein.");
            Check.False(redoButton.IsEnabled, "Ohne rückgängig gemachte Änderung darf Wiederholen nicht verfügbar sein.");

            RaiseClick(undoButton);
            Check.Equal(0, document.Annotations.Count, "Rückgängig muss den Pfeil entfernen.");
            Check.False(undoButton.IsEnabled, "Ohne Historie muss Rückgängig deaktiviert sein.");
            Check.True(redoButton.IsEnabled, "Nach Rückgängig muss Wiederholen verfügbar sein.");

            RaiseClick(redoButton);
            Check.Equal(1, document.Annotations.Count, "Wiederholen muss den Pfeil wiederherstellen.");
            Check.True(undoButton.IsEnabled, "Nach Wiederholen muss Rückgängig wieder verfügbar sein.");
            Check.False(redoButton.IsEnabled, "Nach Wiederholen darf Wiederholen nicht mehr verfügbar sein.");

            // --- Textwerkzeug über den echten Editor-Ablauf ---------------------------
            textToolButton.IsChecked = true;
            Check.Equal(EditorTool.Text, editor.ActiveTool, "Text-Schaltfläche muss das Textwerkzeug aktivieren.");

            InvokeBeginTextEditing(editor, new PointD(120, 620));
            PumpDispatcher();
            Check.True(editor.IsEditingText, "Textwerkzeug muss die Inline-Texteingabe starten.");

            TextBox textBox = GetField<TextBox>(editor, "_textEditor");
            Border textEditorHost = GetField<Border>(editor, "_textEditorHost");
            Check.Equal(Visibility.Visible, textEditorHost.Visibility, "Texteingabefeld muss sichtbar sein.");

            textBox.Text = "ShotDesk Test";
            Check.True(editor.CommitPendingText(), "Übernehmen muss eine Textannotation anlegen.");
            Check.False(editor.IsEditingText, "Nach dem Übernehmen muss die Texteingabe geschlossen sein.");
            Check.Equal(Visibility.Collapsed, textEditorHost.Visibility, "Texteingabefeld muss nach dem Übernehmen verschwinden.");
            Check.Equal(2, document.Annotations.Count, "Pfeil und Text müssen im Dokument liegen.");

            TextAnnotation text = document.Annotations.OfType<TextAnnotation>().Single();
            Check.Equal("ShotDesk Test", text.Text, "Textinhalt muss exakt übernommen werden.");
            Check.Equal(new PointD(120, 620), text.Position, "Text muss an der Klickposition verankert sein.");
            Check.Equal(new ArgbColor(255, 0x1E, 0x88, 0xE5), text.Color, "Text muss die gewählte Farbe übernehmen.");
            Check.Near(32, text.FontSize, 1e-9, "Text muss die gewählte Schriftgröße übernehmen.");
            Check.Equal(text.Id, editor.SelectedAnnotationId, "Neuer Text muss automatisch ausgewählt sein.");
            Check.True(deleteButton.IsEnabled, "Löschen muss mit Auswahl aktiv sein.");

            // --- Escape verwirft eine laufende Texteingabe ---------------------------
            InvokeBeginTextEditing(editor, new PointD(240, 700));
            PumpDispatcher();
            Check.True(editor.IsEditingText, "Zweite Texteingabe muss starten.");
            textBox.Text = "wird verworfen";
            Check.True(editor.HandleEscape(), "Escape muss die Texteingabe behandeln.");
            Check.False(editor.IsEditingText, "Escape muss die Texteingabe schließen.");
            Check.Equal(2, document.Annotations.Count, "Verworfener Text darf nicht im Dokument landen.");

            // --- Auswahl, Löschen und Rückgängig -------------------------------------
            selectToolButton.IsChecked = true;
            Check.Equal(EditorTool.Select, editor.ActiveTool, "Auswahl-Schaltfläche muss das Auswahlwerkzeug aktivieren.");

            Annotation? hit = InvokePrivateResult<Annotation>(editor, "HitTest", new PointD(150, 640));
            Check.True(hit is TextAnnotation && hit.Id == text.Id,
                "Trefferprüfung muss auf den Text an der Klickposition zeigen.");
            Check.True(InvokePrivateResult<Annotation>(editor, "HitTest", new PointD(1450, 850)) is null,
                "Trefferprüfung darf außerhalb aller Annotationen nichts liefern.");

            // Entspricht der Auswahl per Mausklick: Der Editor setzt die Id, das Hauptfenster reagiert auf SelectionChanged.
            SetSelectedAnnotationId(editor, text.Id);
            Check.True(deleteButton.IsEnabled, "Nach dem Auswählen des Textes muss Löschen aktiv sein.");

            RaiseClick(deleteButton);
            Check.Equal(1, document.Annotations.Count, "Löschen muss die ausgewählte Annotation entfernen.");
            Check.False(deleteButton.IsEnabled, "Nach dem Löschen ist keine Annotation mehr ausgewählt.");
            RaiseClick(undoButton);
            Check.Equal(2, document.Annotations.Count, "Rückgängig muss die gelöschte Annotation wiederherstellen.");

            // --- In die Zwischenablage kopieren --------------------------------------
            RaiseClick(copyButton);
            Check.Equal("Screenshot in die Zwischenablage kopiert.", statusText.Text,
                "Kopieren muss den Erfolg in der Statusleiste melden.");
            Check.True(Clipboard.ContainsImage(), "Nach dem Kopieren muss die Zwischenablage ein Bild enthalten.");
            BitmapSource? pasted = Clipboard.GetImage();
            Check.True(pasted is not null, "Das kopierte Bild muss lesbar sein.");
            Check.Equal(ImageWidth, pasted!.PixelWidth, "Kopiertes Bild muss die Originalbreite haben.");
            Check.Equal(ImageHeight, pasted.PixelHeight, "Kopiertes Bild muss die Originalhöhe haben.");

            IntegrationTests.Rgba arrowPixel = IntegrationTests.GetPixel(pasted, 500, 250);
            Check.True(arrowPixel.B > 170 && arrowPixel.R < 110,
                $"Pfeilschaft in der Zwischenablage muss blau sein, war aber {arrowPixel}.");

            // --- Speichern als PNG ---------------------------------------------------
            BitmapSource composed = AnnotationRenderer.Compose(screenshot, document.Annotations);
            string savePath = Path.Combine(outputDirectory, "ui-gespeichert.png");
            Check.True(window.SaveComposedImage(composed, savePath), "Speichern muss true liefern.");
            Check.True(File.Exists(savePath), "Speichern muss die PNG-Datei anlegen.");
            Check.Equal("ShotDesk – ui-gespeichert.png", window.Title, "Titel muss nach dem Speichern den Dateinamen zeigen.");
            Check.Equal(Visibility.Collapsed, dirtyIndicator.Visibility, "Nach dem Speichern darf kein Ungespeichert-Hinweis bleiben.");
            Check.Equal($"Als PNG gespeichert: {savePath}", statusText.Text, "Status muss den Speicherpfad melden.");

            BitmapSource saved = IntegrationTests.LoadBitmap(savePath);
            Check.Equal(ImageWidth, saved.PixelWidth, "Gespeichertes PNG muss die Breite erhalten.");
            Check.Equal(ImageHeight, saved.PixelHeight, "Gespeichertes PNG muss die Höhe erhalten.");
            Check.True(
                IntegrationTests.ReadPbgra32Pixels(composed).AsSpan().SequenceEqual(IntegrationTests.ReadPbgra32Pixels(saved)),
                "Gespeichertes PNG muss der Komposition pixelgenau entsprechen.");

            // Text muss auch im gespeicherten Bild sichtbar sein (Bereich um die Textposition).
            byte[] backdropPixels = IntegrationTests.ReadPbgra32Pixels(screenshot);
            byte[] savedPixels = IntegrationTests.ReadPbgra32Pixels(saved);
            int changedTextPixels = CountDifferentPixels(backdropPixels, savedPixels, ImageWidth, 110, 610, 400, 90);
            Check.True(changedTextPixels > 150, $"Text im gespeicherten Bild muss sichtbar sein (geänderte Pixel: {changedTextPixels}).");

            // --- Erneutes Laden setzt Dokument und Historie zurück --------------------
            RaiseClick(undoButton); // macht das Dokument wieder ungespeichert
            Check.True(window.Title.EndsWith(" *", StringComparison.Ordinal), "Undo nach dem Speichern muss wieder als ungespeichert gelten.");
            Check.Equal(Visibility.Visible, dirtyIndicator.Visibility, "Ungespeichert-Hinweis muss nach Undo wieder erscheinen.");

            arrowToolButton.IsChecked = true;
            Check.Equal(EditorTool.Arrow, editor.ActiveTool, "Pfeilwerkzeug muss vor dem Ladetest aktiv sein.");

            BitmapSource second = IntegrationTests.CreateBackdrop(640, 400);
            window.LoadScreenshot(second);
            PumpDispatcher();
            Check.Equal(0, document.Annotations.Count, "Neuer Screenshot muss das Dokument leeren.");
            Check.False(undoButton.IsEnabled || redoButton.IsEnabled, "Neuer Screenshot muss die Historie leeren.");
            Check.Equal(Visibility.Collapsed, dirtyIndicator.Visibility, "Neuer Screenshot darf nicht als ungespeichert gelten.");
            Check.Equal("640 × 400 px", imageInfoText.Text, "Bildinfo muss die Maße des neuen Screenshots zeigen.");
            Check.True(window.Title.EndsWith("Unbenannt", StringComparison.Ordinal), "Neuer Screenshot muss wieder als unbenannt gelten.");
            Check.Equal(EditorTool.Arrow, editor.ActiveTool, "Werkzeugwahl muss beim Laden eines Screenshots erhalten bleiben.");

            // Aufräumen ohne Rückfrage: Das Fenster ist nicht schmutzig, daher schließt es direkt.
            window.Close();
            window = null;
        }
        finally
        {
            if (window is not null)
            {
                try
                {
                    // Ein fehlgeschlagener Test darf nicht an einem modalen „Ungespeicherte Änderungen“-Dialog hängen bleiben.
                    InvokePrivate(window, "SetDirty", false);
                    window.Close();
                }
                catch
                {
                    // Bereinigungsfehler dürfen das ursprüngliche Testergebnis nicht verdecken.
                }
            }
        }
    }

    public static void SettingsWindow_ValidatesHotkeyInput()
    {
        EnsureApplication();

        SettingsWindow? dialog = null;
        try
        {
            var initial = new HotkeyGesture(
                HotkeyModifiers.Control | HotkeyModifiers.Shift,
                HotkeyKey.F12);
            dialog = new SettingsWindow(initial);
            dialog.Show();
            PumpDispatcher();

            CheckBox control = Find<CheckBox>(dialog, "ControlCheckBox");
            CheckBox alt = Find<CheckBox>(dialog, "AltCheckBox");
            CheckBox shift = Find<CheckBox>(dialog, "ShiftCheckBox");
            ComboBox keyBox = Find<ComboBox>(dialog, "KeyComboBox");
            TextBlock preview = Find<TextBlock>(dialog, "PreviewText");
            TextBlock validation = Find<TextBlock>(dialog, "ValidationText");
            Button apply = Find<Button>(dialog, "ApplyButton");
            Button reset = Find<Button>(dialog, "ResetButton");

            Check.True(control.IsChecked == true && alt.IsChecked == false && shift.IsChecked == true,
                "Dialog muss die übergebenen Modifikatoren vorbelegen.");
            Check.Equal(HotkeyKey.F12, keyBox.SelectedValue, "Dialog muss die übergebene Taste vorbelegen.");
            Check.Equal("Strg+Umschalt+F12", preview.Text, "Vorschau muss die übergebene Kombination anzeigen.");
            Check.Equal(Visibility.Collapsed, validation.Visibility, "Bei gültiger Kombination darf keine Warnung erscheinen.");
            Check.True(apply.IsEnabled, "Übernehmen muss bei gültiger Kombination aktiv sein.");
            Check.True(dialog.SelectedHotkey is null, "Vor dem Übernehmen darf keine Auswahl gemeldet sein.");

            // Ohne Modifikator ist die Kombination ungültig.
            control.IsChecked = false;
            shift.IsChecked = false;
            PumpDispatcher();
            Check.Equal("unvollständig", preview.Text, "Ohne Modifikator muss die Vorschau unvollständig sein.");
            Check.Equal(Visibility.Visible, validation.Visibility, "Ohne Modifikator muss eine Warnung erscheinen.");
            Check.False(apply.IsEnabled, "Übernehmen muss ohne Modifikator deaktiviert sein.");

            // Standard-Schaltfläche setzt Strg+Alt+S.
            RaiseClick(reset);
            PumpDispatcher();
            Check.True(control.IsChecked == true && alt.IsChecked == true && shift.IsChecked == false,
                "Standard muss Strg+Alt und nicht Umschalt setzen.");
            Check.Equal("Strg+Alt+S", preview.Text, "Standard muss die Vorschau Strg+Alt+S zeigen.");
            Check.True(apply.IsEnabled, "Nach dem Zurücksetzen muss Übernehmen aktiv sein.");
            Check.Equal(Visibility.Collapsed, validation.Visibility, "Nach dem Zurücksetzen darf keine Warnung bleiben.");

            // Andere Kombination: nur Strg + F9.
            alt.IsChecked = false;
            control.IsChecked = true;
            keyBox.SelectedValue = HotkeyKey.F9;
            PumpDispatcher();
            Check.Equal("Strg+F9", preview.Text, "Vorschau muss der manuellen Auswahl folgen.");
            Check.True(apply.IsEnabled, "Gültige manuelle Auswahl muss Übernehmen erlauben.");

            dialog.Close();
            dialog = null;
        }
        finally
        {
            dialog?.Close();
        }
    }

    public static void CountdownWindow_CountsDownAndCancels()
    {
        EnsureApplication();

        Check.Throws<ArgumentOutOfRangeException>(
            () => new CountdownWindow(0),
            "Ein Countdown mit 0 Sekunden muss abgelehnt werden.");

        CountdownWindow? countdown = null;
        try
        {
            countdown = new CountdownWindow(3);
            int completed = 0;
            int cancelled = 0;
            countdown.Completed += (_, _) => completed++;
            countdown.Cancelled += (_, _) => cancelled++;
            countdown.Show();
            PumpDispatcher();

            TextBlock seconds = Find<TextBlock>(countdown, "SecondsText");
            TextBlock message = Find<TextBlock>(countdown, "MessageText");
            Check.Equal("3", seconds.Text, "Countdown muss mit der übergebenen Sekundenzahl beginnen.");
            Check.Equal(3, countdown.RemainingSeconds, "Verbleibende Sekunden müssen 3 betragen.");
            Check.False(countdown.IsFinished, "Frisch geöffneter Countdown darf nicht beendet sein.");

            countdown.AdvanceOneSecond();
            Check.Equal("2", seconds.Text, "Nach einer Sekunde muss die Anzeige auf 2 stehen.");
            Check.True(message.Text.Contains("2 Sekunden", StringComparison.Ordinal), "Hinweis muss die verbleibenden Sekunden nennen.");

            countdown.AdvanceOneSecond();
            Check.Equal("1", seconds.Text, "Nach zwei Sekunden muss die Anzeige auf 1 stehen.");
            Check.True(message.Text.Contains("1 Sekunde ", StringComparison.Ordinal) || message.Text.EndsWith("1 Sekunde aufgenommen.", StringComparison.Ordinal),
                "Bei einer verbleibenden Sekunde muss der Hinweis Singular verwenden.");
            Check.Equal(0, completed, "Vor Ablauf darf kein Abschluss gemeldet werden.");

            countdown.AdvanceOneSecond();
            Check.True(countdown.IsFinished, "Nach Ablauf muss der Countdown beendet sein.");
            Check.Equal(1, completed, "Ablauf muss genau einmal Completed auslösen.");
            Check.Equal(0, cancelled, "Ablauf darf nicht als Abbruch gelten.");
            PumpDispatcher();
            Check.False(countdown.IsVisible, "Countdown-Fenster muss sich nach Ablauf selbst schließen.");
            countdown.AdvanceOneSecond();
            Check.Equal(1, completed, "Weitere Ticks nach Ablauf dürfen nichts mehr auslösen.");
            countdown.Close();
            countdown = null;

            countdown = new CountdownWindow(5);
            completed = 0;
            cancelled = 0;
            countdown.Completed += (_, _) => completed++;
            countdown.Cancelled += (_, _) => cancelled++;
            countdown.Show();
            PumpDispatcher();
            countdown.AdvanceOneSecond();
            Button cancel = Find<Button>(countdown, "CancelButton");
            RaiseClick(cancel);
            PumpDispatcher();
            Check.True(countdown.IsFinished, "Abbrechen muss den Countdown beenden.");
            Check.Equal(0, completed, "Abbruch darf nicht Completed auslösen.");
            Check.Equal(1, cancelled, "Abbruch muss genau einmal Cancelled auslösen.");
            Check.False(countdown.IsVisible, "Abgebrochener Countdown muss geschlossen sein.");
            countdown.Close();
            countdown = null;

            // Schließen ohne Abbrechen-Schaltfläche (z. B. Alt+F4) gilt ebenfalls als Abbruch.
            countdown = new CountdownWindow(2);
            cancelled = 0;
            countdown.Cancelled += (_, _) => cancelled++;
            countdown.Show();
            PumpDispatcher();
            countdown.Close();
            Check.Equal(1, cancelled, "Schließen des Countdown-Fensters muss als Abbruch gemeldet werden.");
            countdown = null;
        }
        finally
        {
            countdown?.Close();
        }
    }

    public static void CaptureOverlayWindow_CreatesViewForCaptureTarget()
    {
        EnsureApplication();

        BitmapSource snapshot = IntegrationTests.CreateBackdrop(320, 200);
        var bounds = new PixelRect(0, 0, 320, 200);
        CaptureOverlayWindow? regionOverlay = null;
        CaptureOverlayWindow? windowOverlay = null;
        try
        {
            regionOverlay = CaptureOverlayWindow.Create(CaptureTarget.Region, snapshot, bounds);
            Check.Equal("Bereich auswählen", regionOverlay.Title, "Bereichsmodus muss den passenden Fenstertitel setzen.");
            Check.True(regionOverlay.ActiveView is CaptureOverlayView, "Bereichsmodus muss die Bereichsauswahl anzeigen.");
            Check.True(ReferenceEquals(regionOverlay.Content, regionOverlay.ActiveView), "Aktive Ansicht muss der Fensterinhalt sein.");

            windowOverlay = CaptureOverlayWindow.Create(CaptureTarget.Window, snapshot, bounds);
            Check.Equal("Fenster auswählen", windowOverlay.Title, "Fenstermodus muss den passenden Fenstertitel setzen.");
            Check.True(windowOverlay.ActiveView is WindowCaptureOverlayView, "Fenstermodus muss die Fensterauswahl anzeigen.");
            Check.True(ReferenceEquals(windowOverlay.Content, windowOverlay.ActiveView), "Aktive Ansicht muss der Fensterinhalt sein.");
        }
        finally
        {
            regionOverlay?.Close();
            windowOverlay?.Close();
        }
    }

    public static void MainWindow_AppliesAndPersistsSettings(string outputDirectory)
    {
        EnsureApplication();

        string root = Path.Combine(outputDirectory, "ui-settings-test");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);
        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        var initial = new AppSettings
        {
            Hotkey = HotkeyGesture.Default,
            CaptureTarget = CaptureTarget.Window,
            CaptureDelaySeconds = 5,
            LastDirectory = root,
            StyleColor = new ArgbColor(255, 0x1E, 0x88, 0xE5),
            StrokeThickness = 6,
            FontSize = 32,
            WindowWidth = 1180,
            WindowHeight = 720,
            WindowMaximized = false,
        };
        Check.True(store.Save(initial).Success, "Ausgangseinstellungen müssen gespeichert werden können.");
        SettingsLoadResult loaded = store.Load();

        MainWindow? window = null;
        try
        {
            window = new MainWindow(loaded.Settings, store, loaded.Warning);
            window.Show();
            PumpDispatcher();

            EditorView editor = GetField<EditorView>(window, "_editor");
            StackPanel toolPanel = Find<StackPanel>(window, "ToolPanel");
            RadioButton regionButton = Find<RadioButton>(window, "CaptureRegionButton");
            RadioButton windowButton = Find<RadioButton>(window, "CaptureWindowButton");
            ComboBox delayBox = Find<ComboBox>(window, "CaptureDelayBox");
            CheckBox includeCursorBox = Find<CheckBox>(window, "IncludeCursorCheckBox");
            Button captureButton = Find<Button>(window, "CaptureButton");
            Button emptyCaptureButton = Find<Button>(window, "EmptyCaptureButton");
            Button settingsButton = Find<Button>(window, "SettingsButton");
            TextBlock hotkeyHint = Find<TextBlock>(window, "HotkeyHintText");
            TextBlock emptyHint = Find<TextBlock>(window, "EmptyCaptureHintText");

            Rect workArea = SystemParameters.WorkArea;
            double expectedWidth = Math.Clamp(1180, window.MinWidth, Math.Max(window.MinWidth, workArea.Width));
            double expectedHeight = Math.Clamp(720, window.MinHeight, Math.Max(window.MinHeight, workArea.Height));
            Check.Near(expectedWidth, window.Width, 1.0, "Gespeicherte Fensterbreite muss übernommen werden.");
            Check.Near(expectedHeight, window.Height, 1.0, "Gespeicherte Fensterhöhe muss übernommen werden.");

            Check.Equal(new ArgbColor(255, 0x1E, 0x88, 0xE5), editor.CurrentColor, "Gespeicherte Farbe muss im Editor ankommen.");
            Check.Near(6, editor.CurrentStrokeThickness, 1e-9, "Gespeicherte Linienstärke muss im Editor ankommen.");
            Check.Near(32, editor.CurrentFontSize, 1e-9, "Gespeicherte Schriftgröße muss im Editor ankommen.");
            Check.True(FindRadioByTag(toolPanel, "Colors", "#FF1E88E5").IsChecked == true, "Gespeicherte Farbe muss in der Werkzeugleiste markiert sein.");
            Check.True(FindRadioByTag(toolPanel, "Thickness", "6").IsChecked == true, "Gespeicherte Linienstärke muss markiert sein.");
            Check.True(FindRadioByTag(toolPanel, "FontSize", "32").IsChecked == true, "Gespeicherte Schriftgröße muss markiert sein.");

            Check.True(windowButton.IsChecked == true && regionButton.IsChecked == false, "Gespeicherter Aufnahmemodus „Fenster“ muss vorausgewählt sein.");
            Check.Equal(2, delayBox.SelectedIndex, "Gespeicherte Verzögerung 5 s muss Index 2 (Sofort, 3 s, 5 s, 10 s) entsprechen.");
            Check.False(includeCursorBox.IsChecked == true, "Mauszeiger-Option muss standardmäßig deaktiviert sein.");
            Check.Equal("Hotkey: Strg+Alt+S", hotkeyHint.Text, "Hotkey-Hinweis muss den Standard anzeigen.");
            Check.Equal("Globaler Hotkey: Strg+Alt+S · 5 s Verzögerung", emptyHint.Text, "Leerzustand muss Hotkey und Verzögerung zeigen.");
            Check.Equal("Fenster aufnehmen nach 5 s (Strg+Alt+S)", captureButton.ToolTip as string, "Aufnehmen-Tooltip muss Modus, Verzögerung und Hotkey nennen.");
            Check.Equal("Fenster aufnehmen", emptyCaptureButton.Content, "Leerzustand-Schaltfläche muss den aktiven Modus nennen.");
            Check.True(settingsButton.IsEnabled, "Einstellungen müssen im Leerzustand verfügbar sein.");
            Check.True(editor.Screenshot is null, "Einstellungstest darf keinen Screenshot laden.");

            // Wechsel auf Bereich, Verzögerung 10 s und neue Stilwerte.
            regionButton.IsChecked = true;
            delayBox.SelectedIndex = 3;
            includeCursorBox.IsChecked = true;
            FindRadioByTag(toolPanel, "Colors", "#FF43A047").IsChecked = true;
            FindRadioByTag(toolPanel, "Thickness", "8").IsChecked = true;
            FindRadioByTag(toolPanel, "FontSize", "48").IsChecked = true;
            window.Width = 1120;
            window.Height = 700;
            PumpDispatcher();

            Check.Equal("Hotkey: Strg+Alt+S", hotkeyHint.Text, "Hotkey-Hinweis darf sich beim Moduswechsel nicht ändern.");
            Check.Equal("Globaler Hotkey: Strg+Alt+S · 10 s Verzögerung", emptyHint.Text, "Leerzustand muss die neue Verzögerung zeigen.");
            Check.Equal("Bereich aufnehmen nach 10 s (Strg+Alt+S)", captureButton.ToolTip as string, "Tooltip muss nach Wechsel Modus und Verzögerung nennen.");
            Check.Equal("Bereich aufnehmen", emptyCaptureButton.Content, "Leerzustand-Schaltfläche muss auf Bereich wechseln.");

            SettingsLoadResult afterOptionChange = store.Load();
            Check.Equal(CaptureTarget.Region, afterOptionChange.Settings.CaptureTarget, "Moduswechsel muss sofort gespeichert werden.");
            Check.Equal(10, afterOptionChange.Settings.CaptureDelaySeconds, "Verzögerung muss sofort gespeichert werden.");
            Check.True(afterOptionChange.Settings.IncludeCursor, "Mauszeiger-Option muss sofort gespeichert werden.");
            Check.True(GetField<bool>(window, "_includeCursor"), "Mauszeiger-Option muss im Hauptfenster ankommen.");
            Check.Equal(initial.Hotkey, afterOptionChange.Settings.Hotkey, "Hotkey darf sich beim Moduswechsel nicht ändern.");

            // Hotkey wechseln: muss global registriert werden und die Oberfläche aktualisieren.
            var newHotkey = new HotkeyGesture(
                HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift,
                HotkeyKey.F11);
            bool hotkeyChanged = window.TryChangeHotkey(newHotkey, out string? hotkeyError);
            Check.True(hotkeyChanged, $"Hotkey-Wechsel auf {newHotkey.DisplayName} muss gelingen ({hotkeyError}).");
            Check.Equal(newHotkey, GetField<HotkeyGesture>(window, "_hotkey"), "Neuer Hotkey muss intern gespeichert sein.");
            Check.True(GetField<bool>(window, "_hotkeyRegistered"), "Neuer Hotkey muss global registriert sein.");
            Check.Equal("Hotkey: Strg+Alt+Umschalt+F11", hotkeyHint.Text, "Hotkey-Hinweis muss den neuen Hotkey zeigen.");
            Check.Equal("Bereich aufnehmen nach 10 s (Strg+Alt+Umschalt+F11)", captureButton.ToolTip as string, "Tooltip muss den neuen Hotkey zeigen.");

            bool invalidChanged = window.TryChangeHotkey(new HotkeyGesture(HotkeyModifiers.None, HotkeyKey.F11), out string? invalidError);
            Check.False(invalidChanged, "Ungültiger Hotkey ohne Modifikator muss abgelehnt werden.");
            Check.True(invalidError is not null, "Abgelehnter Hotkey muss eine Fehlermeldung liefern.");
            Check.Equal(newHotkey, GetField<HotkeyGesture>(window, "_hotkey"), "Abgelehnter Hotkey darf den aktiven Hotkey nicht ändern.");
            Check.True(GetField<bool>(window, "_hotkeyRegistered"), "Abgelehnter Hotkey darf die bestehende Registrierung nicht verlieren.");

            // Schließen speichert Hotkey, Stil, letzten Ordner und Fenstergröße.
            window.Close();
            window = null;

            SettingsLoadResult final = store.Load();
            Check.Equal<string?>(null, final.Warning, "Beim Speichern dürfen keine ungültigen Werte entstehen.");
            Check.Equal(newHotkey, final.Settings.Hotkey, "Geänderter Hotkey muss gespeichert sein.");
            Check.Equal(CaptureTarget.Region, final.Settings.CaptureTarget, "Aufnahmemodus muss gespeichert sein.");
            Check.Equal(10, final.Settings.CaptureDelaySeconds, "Verzögerung muss gespeichert sein.");
            Check.True(final.Settings.IncludeCursor, "Mauszeiger-Option muss gespeichert sein.");
            Check.Equal(new ArgbColor(255, 0x43, 0xA0, 0x47), final.Settings.StyleColor, "Gewählte Farbe muss gespeichert sein.");
            Check.Equal(8.0, final.Settings.StrokeThickness, "Gewählte Linienstärke muss gespeichert sein.");
            Check.Equal(48.0, final.Settings.FontSize, "Gewählte Schriftgröße muss gespeichert sein.");
            Check.Equal(root, final.Settings.LastDirectory, "Zuletzt verwendeter Ordner muss gespeichert sein.");
            Check.Near(1120, final.Settings.WindowWidth, 1.0, "Fensterbreite muss gespeichert sein.");
            Check.Near(700, final.Settings.WindowHeight, 1.0, "Fensterhöhe muss gespeichert sein.");
            Check.False(final.Settings.WindowMaximized, "Nicht maximiertes Fenster muss ohne Maximiert-Flag gespeichert werden.");
        }
        finally
        {
            if (window is not null)
            {
                try
                {
                    InvokePrivate(window, "SetDirty", false);
                    window.Close();
                }
                catch
                {
                }
            }
        }
    }

    public static void MainWindow_OpensAndSavesPngInPlace(string outputDirectory)
    {
        EnsureApplication();

        string root = Path.Combine(outputDirectory, "ui-file-test");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);

        string pngPath = Path.Combine(root, "offen.png");
        string jpegPath = Path.Combine(root, "foto.jpg");
        BitmapSource source = IntegrationTests.CreateBackdrop(240, 160);
        BitmapOperations.SavePng(source, pngPath);

        var jpegEncoder = new JpegBitmapEncoder { QualityLevel = 95 };
        jpegEncoder.Frames.Add(BitmapFrame.Create(source));
        using (FileStream stream = File.Create(jpegPath))
        {
            jpegEncoder.Save(stream);
        }

        byte[] jpegBytesBefore = File.ReadAllBytes(jpegPath);
        string fullPngPath = Path.GetFullPath(pngPath);

        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        MainWindow? window = null;
        try
        {
            window = new MainWindow(AppSettings.Default, store);
            window.Show();
            PumpDispatcher();

            AnnotationDocument document = GetField<AnnotationDocument>(window, "_document");
            EditorView editor = GetField<EditorView>(window, "_editor");
            Button openButton = Find<Button>(window, "OpenButton");
            Button saveAsButton = Find<Button>(window, "SaveAsButton");
            Button saveButton = Find<Button>(window, "SaveButton");
            TextBlock statusText = Find<TextBlock>(window, "StatusText");
            TextBlock dirtyIndicator = Find<TextBlock>(window, "DirtyIndicator");
            Grid emptyState = Find<Grid>(window, "EmptyState");

            Check.True(openButton.IsEnabled, "Öffnen muss bereits im Leerzustand verfügbar sein.");
            Check.False(saveButton.IsEnabled || saveAsButton.IsEnabled,
                "Speichern und Speichern unter müssen ohne Bild deaktiviert sein.");

            // --- PNG öffnen ----------------------------------------------------------
            Check.True(window.OpenImageFromFile(pngPath), "Öffnen einer PNG-Datei muss gelingen.");
            PumpDispatcher();

            Check.Equal(Visibility.Collapsed, emptyState.Visibility, "Nach dem Öffnen muss der Leerzustand verschwinden.");
            Check.Equal(240, editor.Screenshot!.PixelWidth, "Geöffnetes Bild muss die Breite haben.");
            Check.Equal(160, editor.Screenshot.PixelHeight, "Geöffnetes Bild muss die Höhe haben.");
            Check.Equal(0, document.Annotations.Count, "Geöffnetes Bild muss ohne Annotationen starten.");
            Check.Equal("ShotDesk – offen.png", window.Title, "Titel muss den geöffneten Dateinamen zeigen.");
            Check.Equal(Visibility.Collapsed, dirtyIndicator.Visibility, "Frisch geöffnetes Bild darf nicht als geändert gelten.");
            Check.Equal("Bild geöffnet: offen.png (240 × 160 px).", statusText.Text, "Status muss die geöffnete Datei melden.");
            Check.True(saveButton.IsEnabled && saveAsButton.IsEnabled,
                "Speichern und Speichern unter müssen mit Bild aktiv sein.");
            Check.Equal("offen.png", window.BuildDefaultSaveName(), "Standardname für Speichern unter muss der PNG-Dateiname sein.");
            Check.True(((string)saveButton.ToolTip).Contains("offen.png", StringComparison.Ordinal),
                "Tooltip von Speichern muss die bekannte Zieldatei nennen.");
            Check.Equal(root, store.Load().Settings.LastDirectory,
                "Ordner der geöffneten Datei muss als letzter Ordner gespeichert werden.");

            // --- Änderung + direktes Speichern ohne Dateidialog ----------------------
            var rectangle = new RectangleAnnotation(
                new RectD(20, 20, 100, 60),
                ArgbColor.FromRgb(0x43, 0xA0, 0x47),
                4);
            document.Add(rectangle);
            PumpDispatcher();
            Check.Equal(Visibility.Visible, dirtyIndicator.Visibility, "Annotation muss Ungespeichert zeigen.");
            Check.True(window.Title.EndsWith(" *", StringComparison.Ordinal), "Titel muss die Änderung markieren.");

            Check.True(window.TrySaveInPlace(), "Bei bekannter PNG-Datei muss direkt gespeichert werden können.");
            PumpDispatcher();
            Check.Equal(Visibility.Collapsed, dirtyIndicator.Visibility,
                "Nach dem direkten Speichern darf kein Ungespeichert-Hinweis bleiben.");
            Check.Equal("ShotDesk – offen.png", window.Title, "Titel muss nach dem Speichern den Dateinamen ohne Stern zeigen.");
            Check.Equal($"Als PNG gespeichert: {fullPngPath}", statusText.Text, "Status muss den Speicherpfad melden.");
            BitmapSource savedOnce = BitmapOperations.LoadImage(fullPngPath);
            IntegrationTests.Rgba greenPixel = IntegrationTests.GetPixel(savedOnce, 25, 22);
            Check.True(greenPixel.G > 120 && greenPixel.G > greenPixel.R && greenPixel.G > greenPixel.B,
                $"Gespeichertes Bild muss das grüne Rechteck enthalten, Pixel war {greenPixel}.");

            // Erneute Änderung + Klick auf „Speichern“ schreibt ohne Dialog in dieselbe Datei.
            var arrow = new ArrowAnnotation(
                new PointD(130, 100),
                new PointD(220, 100),
                ArgbColor.FromRgb(0x1E, 0x88, 0xE5),
                6);
            document.Add(arrow);
            PumpDispatcher();
            RaiseClick(saveButton);
            PumpDispatcher();
            Check.Equal(Visibility.Collapsed, dirtyIndicator.Visibility,
                "Klick auf Speichern muss die Änderung direkt sichern.");
            BitmapSource savedTwice = BitmapOperations.LoadImage(fullPngPath);
            IntegrationTests.Rgba bluePixel = IntegrationTests.GetPixel(savedTwice, 170, 100);
            Check.True(bluePixel.B > 170 && bluePixel.R < 110,
                $"Gespeichertes Bild muss den blauen Pfeil enthalten, Pixel war {bluePixel}.");

            // --- JPEG öffnen: Anzeige ja, direktes Hineinspeichern nein --------------
            Check.True(window.OpenImageFromFile(jpegPath), "Öffnen einer JPEG-Datei muss gelingen.");
            PumpDispatcher();
            Check.Equal("ShotDesk – foto.jpg", window.Title, "Titel muss den geöffneten JPEG-Namen zeigen.");
            Check.True(statusText.Text.Contains("Gespeichert wird als PNG", StringComparison.Ordinal),
                "Bei Nicht-PNG-Dateien muss der Status auf das PNG-Speichern hinweisen.");
            Check.Equal("foto.png", window.BuildDefaultSaveName(), "Standardname muss die Endung auf .png umstellen.");
            Check.False(window.TrySaveInPlace(), "Bei einer JPEG-Ausgangsdatei darf nicht direkt hineingespeichert werden.");
            Check.True(File.ReadAllBytes(jpegPath).AsSpan().SequenceEqual(jpegBytesBefore),
                "Die JPEG-Datei darf durch „Speichern“ nicht verändert werden.");
            Check.True(((string)saveButton.ToolTip).StartsWith("Als PNG speichern", StringComparison.Ordinal),
                "Tooltip von Speichern muss ohne PNG-Ziel auf das PNG-Speichern hinweisen.");

            window.Close();
            window = null;
        }
        finally
        {
            if (window is not null)
            {
                try
                {
                    InvokePrivate(window, "SetDirty", false);
                    window.Close();
                }
                catch
                {
                    // Bereinigungsfehler dürfen das ursprüngliche Testergebnis nicht verdecken.
                }
            }
        }
    }

    public static void MainWindow_HeaderFitsAtMinimumWidth()
    {
        EnsureApplication();

        MainWindow? window = null;
        try
        {
            window = new MainWindow();
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.Show();
            PumpDispatcher();
            window.UpdateLayout();
            PumpDispatcher();

            FrameworkElement root = (FrameworkElement)window.Content;
            string[] names =
            [
                "CaptureButton", "SaveButton", "CopyButton", "OpenButton", "SaveAsButton", "SettingsButton",
                "CaptureDelayBox", "IncludeCursorCheckBox", "CaptureRegionButton", "CaptureWindowButton", "HotkeyHintText",
                "EmptyCaptureButton", "EmptyOpenButton",
            ];

            foreach (string name in names)
            {
                FrameworkElement? element = window.FindName(name) as FrameworkElement;
                Check.True(element is not null, $"Bedienelement „{name}“ muss existieren.");
                Check.True(element!.ActualWidth > 0 && element.ActualHeight > 0,
                    $"Bedienelement „{name}“ muss bei Mindestfenstergröße sichtbar sein.");
                Rect bounds = element.TransformToAncestor(root).TransformBounds(
                    new Rect(0, 0, element.ActualWidth, element.ActualHeight));
                Check.True(bounds.Left >= -0.5 && bounds.Right <= root.ActualWidth + 0.5,
                    $"Bedienelement „{name}“ muss bei Mindestbreite vollständig im Fenster liegen " +
                    $"(links {bounds.Left:F1}, rechts {bounds.Right:F1}, verfügbar {root.ActualWidth:F1}).");
            }

            window.Close();
            window = null;
        }
        finally
        {
            if (window is not null)
            {
                try
                {
                    InvokePrivate(window, "SetDirty", false);
                    window.Close();
                }
                catch
                {
                }
            }
        }
    }

    public static void EditorView_DetectsResizeHandlesForSelection()
    {
        EnsureApplication();

        var document = new AnnotationDocument();
        var editor = new EditorView(document);
        BitmapSource screenshot = IntegrationTests.CreateBackdrop(320, 200);
        editor.LoadScreenshot(screenshot, zoom: 1.0);

        // Rechteck: vier Eck-Griffe, keine Griffe in der Mitte oder außerhalb.
        var rectangle = new RectangleAnnotation(new RectD(40, 50, 120, 80), ArgbColor.FromRgb(0xE5, 0x39, 0x35), 4);
        document.Add(rectangle);
        SetSelectedAnnotationId(editor, rectangle.Id);

        Check.True(editor.TryHitSelectionHandle(new PointD(40, 50), out ResizeHandle handle) && handle == ResizeHandle.TopLeft,
            "Linke obere Ecke muss den TopLeft-Griff treffen.");
        Check.True(editor.TryHitSelectionHandle(new PointD(160, 50), out handle) && handle == ResizeHandle.TopRight,
            "Rechte obere Ecke muss den TopRight-Griff treffen.");
        Check.True(editor.TryHitSelectionHandle(new PointD(160, 130), out handle) && handle == ResizeHandle.BottomRight,
            "Rechte untere Ecke muss den BottomRight-Griff treffen.");
        Check.True(editor.TryHitSelectionHandle(new PointD(40, 130), out handle) && handle == ResizeHandle.BottomLeft,
            "Linke untere Ecke muss den BottomLeft-Griff treffen.");
        Check.True(editor.TryHitSelectionHandle(new PointD(45, 53), out handle) && handle == ResizeHandle.TopLeft,
            "Ein Griff muss innerhalb seines Toleranzradius getroffen werden.");
        Check.False(editor.TryHitSelectionHandle(new PointD(100, 90), out _),
            "Die Mitte des Rechtecks darf nicht als Griff gelten.");
        Check.False(editor.TryHitSelectionHandle(new PointD(60, 50), out _),
            "Weit entfernt vom Eckpunkt darf kein Griff getroffen werden.");

        // Pfeil: Griffe an Start und Ende, nicht in der Mitte.
        var arrow = new ArrowAnnotation(new PointD(200, 40), new PointD(280, 150), ArgbColor.White, 4);
        document.Add(arrow);
        SetSelectedAnnotationId(editor, arrow.Id);
        Check.True(editor.TryHitSelectionHandle(new PointD(200, 40), out handle) && handle == ResizeHandle.Start,
            "Pfeilstart muss den Start-Griff treffen.");
        Check.True(editor.TryHitSelectionHandle(new PointD(280, 150), out handle) && handle == ResizeHandle.End,
            "Pfeilende muss den End-Griff treffen.");
        Check.False(editor.TryHitSelectionHandle(new PointD(240, 95), out _),
            "Die Pfeilmitte darf nicht als Griff gelten.");

        // Text besitzt keine Größengriffe.
        var text = new TextAnnotation(new PointD(20, 150), "Hinweis", ArgbColor.White, 24);
        document.Add(text);
        SetSelectedAnnotationId(editor, text.Id);
        Check.False(editor.TryHitSelectionHandle(new PointD(20, 150), out _),
            "Text darf keine Größengriffe besitzen.");

        // Ohne Auswahl gibt es keine Griffe.
        SetSelectedAnnotationId(editor, null);
        Check.False(editor.TryHitSelectionHandle(new PointD(40, 50), out _),
            "Ohne Auswahl darf kein Griff getroffen werden.");
    }

    private static void EnsureApplication()
    {
        // WPF erlaubt pro Prozess nur eine Application-Instanz; alle UI-Tests teilen sie sich.
        if (Application.Current is null)
        {
            var app = new ShotDesk.App.App();
            app.InitializeComponent();

            // Im Test schließen die Fenster nacheinander; ein automatisches Beenden der
            // Application beim Schließen des ersten Fensters würde spätere Tests stören.
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }
    }

    private static void PumpDispatcher()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static T Find<T>(FrameworkElement root, string name)
        where T : class
    {
        return root.FindName(name) as T
            ?? throw new VerificationException($"Das Element „{name}“ wurde nicht gefunden oder hat nicht den Typ {typeof(T).Name}.");
    }

    private static RadioButton FindRadioByTag(DependencyObject parent, string groupName, string tag)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(parent))
        {
            if (child is RadioButton radio &&
                string.Equals(radio.GroupName, groupName, StringComparison.Ordinal) &&
                string.Equals(radio.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                return radio;
            }

            if (child is DependencyObject dependencyObject)
            {
                try
                {
                    return FindRadioByTag(dependencyObject, groupName, tag);
                }
                catch (VerificationException)
                {
                    // Weiter im nächsten Teilbaum suchen.
                }
            }
        }

        throw new VerificationException($"Optionsfeld mit Gruppe „{groupName}“ und Tag „{tag}“ wurde nicht gefunden.");
    }

    private static void RaiseClick(Button button)
    {
        if (!button.IsEnabled)
        {
            throw new VerificationException($"Die Schaltfläche „{button.Name}“ ist deaktiviert und kann nicht geklickt werden.");
        }

        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
    }

    private static void InvokeBeginTextEditing(EditorView editor, PointD position)
    {
        InvokePrivate(editor, "BeginTextEditing", position);
    }

    private static void InvokePrivate(object target, string methodName, params object[] arguments)
    {
        _ = InvokePrivateResult<object?>(target, methodName, arguments);
    }

    private static T InvokePrivateResult<T>(object target, string methodName, params object[] arguments)
    {
        // Nach Parametertypen suchen, da Namen wie „HitTest“ in der WPF-Vererbungskette mehrfach vorkommen.
        MethodInfo? method = target.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .FirstOrDefault(candidate =>
            {
                if (candidate.Name != methodName)
                {
                    return false;
                }

                ParameterInfo[] parameters = candidate.GetParameters();
                if (parameters.Length != arguments.Length)
                {
                    return false;
                }

                for (int i = 0; i < parameters.Length; i++)
                {
                    if (arguments[i] is { } argument && !parameters[i].ParameterType.IsInstanceOfType(argument))
                    {
                        return false;
                    }
                }

                return true;
            })
            ?? throw new VerificationException($"Die Methode „{methodName}“ wurde auf {target.GetType().Name} nicht gefunden.");
        try
        {
            return (T)method.Invoke(target, arguments)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new VerificationException($"Aufruf von „{methodName}“ schlug fehl: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
        }
    }

    private static void SetSelectedAnnotationId(EditorView editor, Guid? id)
    {
        PropertyInfo property = typeof(EditorView).GetProperty(nameof(EditorView.SelectedAnnotationId))
            ?? throw new VerificationException("Eigenschaft SelectedAnnotationId wurde nicht gefunden.");
        MethodInfo setter = property.GetSetMethod(nonPublic: true)
            ?? throw new VerificationException("Der Setter von SelectedAnnotationId wurde nicht gefunden.");
        setter.Invoke(editor, [id]);
    }

    private static T GetField<T>(object target, string fieldName)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new VerificationException($"Das Feld „{fieldName}“ wurde auf {target.GetType().Name} nicht gefunden.");
        return (T)(field.GetValue(target)
            ?? throw new VerificationException($"Das Feld „{fieldName}“ ist null."));
    }

    private static int CountDifferentPixels(byte[] first, byte[] second, int width, int x0, int y0, int regionWidth, int regionHeight)
    {
        int changed = 0;
        for (int y = y0; y < y0 + regionHeight; y++)
        {
            for (int x = x0; x < x0 + regionWidth; x++)
            {
                int index = ((y * width) + x) * 4;
                if (first[index] != second[index] ||
                    first[index + 1] != second[index + 1] ||
                    first[index + 2] != second[index + 2])
                {
                    changed++;
                }
            }
        }

        return changed;
    }
}
