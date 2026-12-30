using System.Threading;
using System.Windows;
using System.Windows.Threading;
using ShotDesk.App.Services;

namespace ShotDesk.App;

/// <summary>
/// Anwendungseinstieg. Verhindert Mehrfachinstanzen (wegen des globalen Hotkeys)
/// und fängt unerwartete Ausnahmen der Oberfläche ab, damit die App nicht stumm
/// beendet wird.
/// </summary>
public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\ShotDesk.SingleInstance";
    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Software-Rendering ist für ein Screenshot-Werkzeug völlig ausreichend und
        // vermeidet leere RenderTargetBitmaps auf RDP-/VM-Systemen ohne stabile GPU.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        base.OnStartup(e);

        // Der Update-Helfer läuft als Kopie der EXE im Temp-Ordner und muss deshalb
        // vor der Einzelinstanz-Prüfung und ohne Hauptfenster abgearbeitet werden.
        if (UpdateHelperCommand.IsApplyUpdateSwitch(e.Args))
        {
            Shutdown(RunUpdateHelper(e.Args));
            return;
        }

        UpdateHelperLauncher.CleanupOldWorkDirectories();

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show(
                "ShotDesk läuft bereits. Wechsle zum vorhandenen Fenster oder verwende dort „Aufnehmen“.",
                "ShotDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        SettingsStore settingsStore = SettingsStore.CreateDefault();
        SettingsLoadResult loadResult = settingsStore.Load();
        var window = new MainWindow(
            loadResult.Settings,
            settingsStore,
            loadResult.Warning,
            UpdateService.CreateDefault());
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_singleInstanceMutex is not null)
        {
            try
            {
                _singleInstanceMutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Die Mutex gehörte nicht dieser Instanz; das ist beim Beenden unkritisch.
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }

        base.OnExit(e);
    }

    /// <summary>
    /// Führt den Update-Auftrag des Helfermodus aus. Ungültige Argumente werden
    /// gemeldet, statt still zu enden; der Rückgabewert wird zum Exitcode.
    /// </summary>
    private static int RunUpdateHelper(IReadOnlyList<string> arguments)
    {
        if (!UpdateHelperCommand.TryParse(arguments, out UpdateHelperCommand? command) || command is null)
        {
            MessageBox.Show(
                "Die Update-Argumente sind ungültig. Das Update wurde nicht ausgeführt.\n\n" +
                $"Bitte lade die neue Version bei Bedarf manuell von der Release-Seite herunter:\n{UpdateHelper.ReleasePageUrl}",
                "ShotDesk – Update fehlgeschlagen",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return 1;
        }

        return UpdateHelper.Run(command);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Ein unerwarteter Fehler ist aufgetreten:\n\n{e.Exception.Message}\n\n" +
            "Die Anwendung bleibt geöffnet. Bitte wiederhole die letzte Aktion.",
            "ShotDesk – Fehler",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
