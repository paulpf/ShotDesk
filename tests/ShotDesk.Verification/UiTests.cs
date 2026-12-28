using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ShotDesk.App;
using ShotDesk.App.Editor;
using ShotDesk.App.Rendering;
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
        // Die Anwendung einmalig initialisieren, damit Application.Current und alle
        // in App.xaml definierten Styles/Brushes für das Fenster verfügbar sind.
        var app = new ShotDesk.App.App();
        app.InitializeComponent();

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

    private static void SetSelectedAnnotationId(EditorView editor, Guid id)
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
