using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace ShotDesk.Verification;

/// <summary>
/// Abhängigkeitsfreier Testläufer. Exitcode 0 bedeutet: alle Tests wurden tatsächlich
/// ausgeführt und bestanden. Jeder Test wird einzeln protokolliert.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        // RenderTargetBitmap soll auch in Remotedesktop-/VM-Sitzungen ohne leistungsfähige
        // GPU zuverlässig und reproduzierbar rendern.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        string outputDirectory = ParseOutputDirectory(args);
        Directory.CreateDirectory(outputDirectory);

        Console.WriteLine("ShotDesk – Verifikation v0.3.0");
        Console.WriteLine($"Betriebssystem : {Environment.OSVersion.VersionString}");
        Console.WriteLine($"Runtime        : {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"Architektur    : {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        Console.WriteLine($"Interaktiv     : {Environment.UserInteractive}");
        bool sessionDisconnected = DesktopSession.IsCurrentSessionDisconnected(out string sessionState);
        Console.WriteLine($"Sitzung        : {sessionState}{(sessionDisconnected ? " (kein aktiver Eingabe-Desktop)" : string.Empty)}");
        Console.WriteLine($"Ausgabeordner  : {outputDirectory}");
        Console.WriteLine();

        var tests = new (string Name, Action<string> Run)[]
        {
            ("RectD: Normalisierung, Union und Schnitt", _ => CoreTests.RectD_NormalizesClipsAndCombines()),
            ("ArgbColor: Hex-Formate und Ungültiges", _ => CoreTests.ArgbColor_ParsesAllHexFormats()),
            ("ArrowGeometry: Spitze, Grenzen, Abstand", _ => CoreTests.ArrowGeometry_ComputesHeadBoundsAndDistance()),
            ("GeometryUtil: Winkel- und Quadratrastung", _ => CoreTests.GeometryUtil_ConstrainsAnglesAndSquares()),
            ("PixelRect: Auswahlrundung und Clipping", _ => CoreTests.PixelRect_RoundsAndClipsSelection()),
            ("AnnotationDocument: Add/Undo/Redo/Replace/Remove/Limit", _ => CoreTests.AnnotationDocument_SupportsUndoRedoAndHistoryLimit()),
            ("AnnotationResize: Größengriffe, Rastung und Bildbegrenzung", _ => CoreTests.AnnotationResize_ResizesHandlesWithinBounds()),
            ("Linie, Ellipse, Nummer: Grenzen, Verschieben und Kontrastfarbe", _ => CoreTests.LineEllipseAndNumber_ComputeBoundsAndTranslate()),
            ("SoftwareVersion: Parsen, Suffixe und Vergleich", _ => UpdateTests.SoftwareVersion_ParsesAndCompares()),
            ("Hotkey: Modifikatoren, Tasten und Anzeige", _ => SettingsTests.HotkeyGesture_ValidatesAndFormats()),
            ("AppSettings: Normalisierung ungültiger Werte", _ => SettingsTests.AppSettings_NormalizesInvalidValues()),
            ("SettingsStore: JSON-Roundtrip und beschädigte Dateien", SettingsTests.SettingsStore_RoundTripsAndHandlesBrokenFiles),
            ("Update: Prüfsummen aus Digest und Release-Notizen", _ => UpdateTests.UpdateChecksum_ExtractsDigestAndReleaseNotes()),
            ("Update: Aktuelle Version aus der Assembly", _ => UpdateTests.UpdateService_ReportsCurrentAssemblyVersion()),
            ("Update: Release-Abruf, Versionsvergleich und Asset-Wahl", _ => UpdateTests.UpdateService_ChecksReleaseAndSelectsAsset()),
            ("Update: Fehler und Abbruch bei der Prüfung", _ => UpdateTests.UpdateService_ReportsCheckErrorsAndCancellation()),
            ("Update: Download mit Prüfsumme, Fortschritt und Überschreiben", UpdateTests.UpdateService_DownloadsAndVerifiesWithProgress),
            ("Update: Unsichere Downloads werden abgelehnt und aufgeräumt", UpdateTests.UpdateService_RejectsUnsafeAndInvalidDownloads),
            ("Update: Installationsart wird anhand unins000.exe erkannt", UpdateTests.UpdateInstallation_DetectsInstallationKind),
            ("Update: Helfer-Argumente werden gebaut und geparst", _ => UpdateTests.UpdateHelperCommand_BuildsAndParsesArguments()),
            ("Update: Helfer führt portable und installierte Abläufe aus", UpdateTests.UpdateHelper_AppliesPortableAndInstalledUpdates),
            ("Update: Helfer wartet auf Prozesse und begrenzt Laufzeiten", _ => UpdateTests.UpdateHelper_WaitsAndRunsProcessesWithLimits()),
            ("Update: Portabler EXE-Ersatz mit Wiederholungen", UpdateTests.UpdateHelper_ReplacesExecutableWithRetries),
            ("Update: Helfer-Launcher legt ab, räumt auf und startet", UpdateTests.UpdateHelperLauncher_PreparesCleansAndStarts),
            ("Rendering: Komposition aller Annotationen", IntegrationTests.Renderer_ComposesAllAnnotationsPixelAccurately),
            ("BitmapOperations: Zuschneiden und atomares PNG", IntegrationTests.BitmapOperations_CropsAndSavesAtomicPng),
            ("BitmapOperations: PNG und JPEG laden", IntegrationTests.BitmapOperations_LoadsCommonImageFormats),
            ("ScreenCapturer: echte Desktopaufnahme", IntegrationTests.ScreenCapturer_CapturesRealDesktop),
            ("ScreenCapturer: leere Region wird abgelehnt", _ => IntegrationTests.ScreenCapturer_RejectsEmptyRegion()),
            ("ScreenCapturer: GDI-Aufnahme wird deckend normalisiert", _ => IntegrationTests.ScreenCapturer_NormalizesGdiCaptureToOpaquePbgra32()),
            ("ScreenCapturer: Mauszeiger wird ins Bild gezeichnet", _ => IntegrationTests.ScreenCapturer_DrawsCursorIconIntoBitmap()),
            ("ClipboardService: Bild in Zwischenablage", IntegrationTests.ClipboardService_CopiesComposedImage),
            // Die Hauptfenster-Tests laufen bewusst vor dem Einstellungsdialog: Der erste
            // Hauptfenster-Start registriert den globalen Hotkey, bevor der Dispatcher
            // der Testanwendung erstmals leerlaufen kann. Der Dialogtest benötigt keine
            // Hotkey-Registrierung.
            ("Oberfläche: Hauptfenster-Workflow (Laden, Stil, Text, Undo, Kopieren, Speichern)", UiTests.MainWindow_FullEditorWorkflow),
            ("Oberfläche: Bild öffnen und direkt in bekannte PNG speichern", UiTests.MainWindow_OpensAndSavesPngInPlace),
            ("Oberfläche: Kopfzeile passt bei Mindestfenstergröße", _ => UiTests.MainWindow_HeaderFitsAtMinimumWidth()),
            ("Oberfläche: Editor erkennt Größengriffe der Auswahl", _ => UiTests.EditorView_DetectsResizeHandlesForSelection()),
            ("Oberfläche: Neue Werkzeuge entwerfen und Nummern setzen", _ => UiTests.EditorView_NewToolsDraftAndPlaceNumbers()),
            ("Oberfläche: Stiländerungen wirken auf Linie, Ellipse und Nummer", _ => UiTests.MainWindow_AppliesStyleToNewAnnotationTypes()),
            ("Oberfläche: Einstellungen anwenden, Hotkey wechseln und speichern", UiTests.MainWindow_AppliesAndPersistsSettings),
            ("Oberfläche: Countdown zählt herunter, bricht ab und schließt sich", _ => UiTests.CountdownWindow_CountsDownAndCancels()),
            ("Fensteraufnahme: Trefferprüfung, Zuschneiden und Shell-Filter", _ => WindowCaptureTests.WindowCaptureService_HitTestsClipsAndFiltersShellClasses()),
            ("Fensteraufnahme: Enumeration liefert nur fremde, zugeschnittene Fenster", _ => WindowCaptureTests.WindowCaptureService_EnumeratesOnlyForeignClippedWindows()),
            ("Fensteraufnahme: Hover-Rahmen, Klickauswahl und Skalierung", _ => WindowCaptureTests.WindowCaptureOverlayView_HighlightsAndSelectsWindowUnderCursor()),
            ("Oberfläche: Überlagerung wählt Ansicht passend zum Aufnahmemodus", _ => UiTests.CaptureOverlayWindow_CreatesViewForCaptureTarget()),
            ("Oberfläche: Einstellungsdialog validiert Hotkey-Eingaben", _ => UiTests.SettingsWindow_ValidatesHotkeyInput()),
            ("Update-Oberfläche: Automatische Prüfung zeigt verfügbares Update", _ => UpdateUiTests.MainWindow_AutomaticUpdateCheckShowsAvailableUpdate()),
            ("Update-Oberfläche: Automatische Prüfung bleibt bei Fehler und Deaktivierung still", _ => UpdateUiTests.MainWindow_AutomaticUpdateCheckStaysSilentOnErrorAndWhenDisabled()),
            ("Update-Oberfläche: Manuelle Prüfung öffnet Dialog und nutzt Ergebnis erneut", _ => UpdateUiTests.MainWindow_ManualUpdateCheckOpensDialogAndReusesResult()),
            ("Update-Oberfläche: Standardkonstruktoren erzeugen keinen Update-Dienst", _ => UpdateUiTests.MainWindow_StandardConstructorsDoNotCreateUpdateService()),
            ("Update-Oberfläche: Update-Einstellung wird aus dem Dialog gespeichert", UpdateUiTests.MainWindow_SettingsDialogPersistsAutomaticUpdateCheck),
            ("Update-Oberfläche: Dialog zeigt Prüfung, Update und aktuellen Stand", _ => UpdateUiTests.UpdateWindow_ChecksAndShowsReleaseDetails()),
            ("Update-Oberfläche: Dialog meldet Prüffehler und erlaubt neuen Versuch", _ => UpdateUiTests.UpdateWindow_ShowsCheckErrorAndRetries()),
            ("Update-Oberfläche: Dialog lädt herunter und startet den Helfer", UpdateUiTests.UpdateWindow_DownloadsAndLaunchesHelper),
            ("Update-Oberfläche: Abgelehnte Bestätigung verhindert Download", _ => UpdateUiTests.UpdateWindow_ConfirmDeclineDoesNotDownload()),
        };

        int passed = 0;
        int failed = 0;
        int skipped = 0;

        foreach ((string name, Action<string> run) in tests)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                run(outputDirectory);
                stopwatch.Stop();
                passed++;
                Console.WriteLine($"[BESTANDEN]    {name} ({stopwatch.ElapsedMilliseconds} ms)");
            }
            catch (SkipException ex)
            {
                stopwatch.Stop();
                skipped++;
                Console.WriteLine($"[ÜBERSPRUNGEN] {name}");
                Console.WriteLine($"               {ex.Message}");
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                failed++;
                Console.WriteLine($"[FEHLER]       {name} ({stopwatch.ElapsedMilliseconds} ms)");
                Console.WriteLine($"               {ex.GetType().Name}: {ex.Message}");
                if (ex is not VerificationException)
                {
                    Console.WriteLine(ex.StackTrace);
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Ergebnis: {passed} bestanden, {failed} fehlgeschlagen, {skipped} übersprungen, {tests.Length} insgesamt.");
        return failed == 0 ? 0 : 1;
    }

    private static string ParseOutputDirectory(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--output", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "-o", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(args[i + 1]);
            }
        }

        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        return Path.Combine(Path.GetTempPath(), "ShotDesk.Verification", stamp);
    }
}
