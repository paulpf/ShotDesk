using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ShotDesk.App;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>
/// Oberflächennahe Tests der Update-Funktion. Alle Prüfungen laufen gegen eine
/// Attrappe von <see cref="IUpdateService"/>; es findet kein echter Netzwerkzugriff statt.
/// </summary>
internal static class UpdateUiTests
{
    public static void MainWindow_AutomaticUpdateCheckShowsAvailableUpdate()
    {
        UiTests.EnsureApplication();

        SoftwareVersion current = UpdateService.GetCurrentVersion();
        UpdateRelease release = CreateRelease(NextMinor(current));
        var checkCompletion = new TaskCompletionSource<UpdateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeUpdateService((_, _) => checkCompletion.Task);

        MainWindow? window = null;
        try
        {
            window = new MainWindow(
                AppSettings.Default with { AutomaticUpdateCheck = true },
                settingsStore: null,
                updateService: fake)
            {
                AutomaticUpdateCheckDelay = TimeSpan.FromMilliseconds(10),
            };
            window.Show();
            Button updateButton = UiTests.Find<Button>(window, "UpdateButton");
            TextBlock statusText = UiTests.Find<TextBlock>(window, "StatusText");

            WaitUntil(() => fake.CheckCalls == 1, "Automatische Update-Prüfung muss nach der Verzögerung starten.");
            UiTests.PumpDispatcher();

            Check.Equal("Suche nach Updates…", updateButton.Content as string,
                "Während der Prüfung muss der Button den laufenden Vorgang anzeigen.");
            Check.False(updateButton.IsEnabled, "Während der Prüfung muss der Update-Button deaktiviert sein.");
            Check.True(UiTests.GetField<bool>(window, "_isCheckingUpdates"),
                "Während der Prüfung muss der Prüfzustand gesetzt sein.");

            checkCompletion.TrySetResult(new UpdateCheckResult(current, release.Version, release));
            WaitUntil(
                () => string.Equals(updateButton.Content as string, $"Update {release.Version} verfügbar", StringComparison.Ordinal),
                "Nach verfügbarem Update muss der Button die neue Version nennen.");

            Check.True(updateButton.IsEnabled, "Nach abgeschlossener Prüfung muss der Update-Button wieder aktiv sein.");
            Check.True(ReferenceEquals(updateButton.Style, window.FindResource("AccentButton")),
                "Bei verfügbarem Update muss der Update-Button hervorgehoben sein.");
            Check.True(updateButton.ToolTip is string tooltip && tooltip.Contains(release.Version.ToString(), StringComparison.Ordinal),
                "Der Tooltip muss die neue Version nennen.");
            Check.Equal($"Update {release.Version} ist verfügbar.", statusText.Text,
                "Die automatische Prüfung muss ein verfügbares Update in der Statusleiste melden.");
            Check.Equal(0, fake.DownloadCalls, "Die automatische Prüfung darf keinen Download starten.");
            Check.True(window.IsVisible, "Die automatische Prüfung darf die Anwendung nicht beenden oder schließen.");
            Check.True(UiTests.GetField<UpdateCheckResult>(window, "_lastCheckResult").IsUpdateAvailable,
                "Das Prüfergebnis muss für den späteren Dialog gemerkt werden.");
        }
        finally
        {
            CloseWindow(window);
        }
    }

    public static void MainWindow_AutomaticUpdateCheckStaysSilentOnErrorAndWhenDisabled()
    {
        UiTests.EnsureApplication();

        var failing = new FakeUpdateService((_, _) =>
            Task.FromException<UpdateCheckResult>(new UpdateException("Keine Verbindung zu GitHub.")));
        MainWindow? window = null;
        try
        {
            window = new MainWindow(
                AppSettings.Default with { AutomaticUpdateCheck = true },
                settingsStore: null,
                updateService: failing)
            {
                AutomaticUpdateCheckDelay = TimeSpan.FromMilliseconds(10),
            };
            window.Show();
            Button updateButton = UiTests.Find<Button>(window, "UpdateButton");
            TextBlock statusText = UiTests.Find<TextBlock>(window, "StatusText");
            string statusBeforeCheck = statusText.Text;

            WaitUntil(() => failing.CheckCalls == 1, "Automatische Update-Prüfung muss den Dienst aufrufen.");
            WaitUntil(() => !UiTests.GetField<bool>(window, "_isCheckingUpdates"),
                "Nach einem Fehler muss der Prüfzustand zurückgesetzt werden.");
            UiTests.PumpDispatcher();

            Check.Equal(statusBeforeCheck, statusText.Text,
                "Ein Fehler der automatischen Prüfung darf nicht in der Statusleiste erscheinen.");
            Check.Equal("Nach Updates suchen", updateButton.Content as string,
                "Nach einem Fehler muss der Button wieder die normale Beschriftung zeigen.");
            Check.True(updateButton.IsEnabled, "Nach einem Fehler muss der Update-Button aktiv bleiben.");
            Check.True(ReferenceEquals(updateButton.Style, window.FindResource("ToolbarButton")),
                "Nach einem Fehler darf der Button nicht hervorgehoben sein.");
            Check.False(Application.Current.Windows.OfType<UpdateWindow>().Any(),
                "Ein Fehler der automatischen Prüfung darf keinen Dialog öffnen.");
        }
        finally
        {
            CloseWindow(window);
        }

        var gate = new TaskCompletionSource<UpdateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disabledFake = new FakeUpdateService((_, _) => gate.Task);
        window = null;
        try
        {
            window = new MainWindow(
                AppSettings.Default with { AutomaticUpdateCheck = false },
                settingsStore: null,
                updateService: disabledFake)
            {
                AutomaticUpdateCheckDelay = TimeSpan.Zero,
            };
            window.Show();
            UiTests.PumpDispatcher();
            PumpFor(TimeSpan.FromMilliseconds(120));

            Check.Equal(0, disabledFake.CheckCalls,
                "Bei deaktivierter automatischer Prüfung darf beim Start kein Abruf erfolgen.");
            Button updateButton = UiTests.Find<Button>(window, "UpdateButton");
            Check.Equal("Nach Updates suchen", updateButton.Content as string,
                "Der manuelle Update-Button muss auch bei deaktivierter Automatik verfügbar sein.");
            Check.True(updateButton.IsEnabled, "Der manuelle Update-Button muss aktiv sein.");
            gate.TrySetResult(new UpdateCheckResult(
                UpdateService.GetCurrentVersion(),
                UpdateService.GetCurrentVersion(),
                null));
        }
        finally
        {
            CloseWindow(window);
        }
    }

    public static void MainWindow_ManualUpdateCheckOpensDialogAndReusesResult()
    {
        UiTests.EnsureApplication();

        SoftwareVersion current = UpdateService.GetCurrentVersion();
        UpdateRelease release = CreateRelease(NextMinor(current), "## Änderungen\n\n- Update über die Statusleiste");
        var fake = new FakeUpdateService((_, _) =>
            Task.FromResult(new UpdateCheckResult(current, release.Version, release)));

        MainWindow? window = null;
        try
        {
            window = new MainWindow(
                AppSettings.Default with { AutomaticUpdateCheck = false },
                settingsStore: null,
                updateService: fake);
            window.Show();
            UiTests.PumpDispatcher();

            Button updateButton = UiTests.Find<Button>(window, "UpdateButton");
            Check.Equal(0, fake.CheckCalls, "Die deaktivierte Automatik darf vor dem Klick nichts abrufen.");

            InvokeWithOpenDialog<UpdateWindow>(
                () => UiTests.RaiseClick(updateButton),
                dialog =>
                {
                    if (dialog.State != UpdateDialogState.UpdateAvailable)
                    {
                        return false;
                    }

                    Check.Equal(1, fake.CheckCalls, "Der manuelle Klick muss genau eine Prüfung auslösen.");
                    Check.False(updateButton.IsEnabled, "Während der Dialog geöffnet ist, muss der Update-Button deaktiviert sein.");
                    Check.Equal($"Update {release.Version} verfügbar",
                        UiTests.Find<TextBlock>(dialog, "StateTitleText").Text,
                        "Der Dialog muss das verfügbare Update im Titel nennen.");
                    Check.Equal($"{current}  →  {release.Version}",
                        UiTests.Find<TextBlock>(dialog, "VersionText").Text,
                        "Der Dialog muss den Versionswechsel anzeigen.");
                    Check.Equal(release.ReleaseNotes.TrimEnd(),
                        UiTests.Find<TextBlock>(dialog, "ReleaseNotesText").Text,
                        "Der Dialog muss die Release-Notizen anzeigen.");

                    UpdateInstallation installation = UpdateInstallation.Detect();
                    UpdateAsset asset = release.GetAsset(installation.Kind)
                        ?? throw new VerificationException("Das passende Release-Asset muss vorhanden sein.");
                    Check.Equal("Größe: " + UpdateWindow.FormatByteSize(asset.SizeBytes),
                        UiTests.Find<TextBlock>(dialog, "SizeText").Text,
                        "Der Dialog muss die Größe des passenden Assets anzeigen.");

                    Button primary = UiTests.Find<Button>(dialog, "PrimaryButton");
                    Check.Equal(Visibility.Visible, primary.Visibility, "Der Download-Button muss sichtbar sein.");
                    Check.Equal("Herunterladen und installieren", primary.Content as string,
                        "Der Download-Button muss die Aktion beschreiben.");
                    Button close = UiTests.Find<Button>(dialog, "CloseButton");
                    Check.Equal("Später", close.Content as string, "Der Dialog muss das Update aufschieben können.");
                    Check.Equal(Visibility.Visible, UiTests.Find<Button>(dialog, "ReleasePageButton").Visibility,
                        "Der Link zur Release-Seite muss sichtbar sein.");
                    UiTests.RaiseClick(close);
                    return true;
                });

            UiTests.PumpDispatcher();
            Check.Equal(1, fake.CheckCalls, "Nach dem Schließen darf keine weitere Prüfung laufen.");
            Check.Equal($"Update {release.Version} verfügbar", updateButton.Content as string,
                "Das Dialogergebnis muss den Statusleisten-Button aktualisieren.");
            Check.True(ReferenceEquals(updateButton.Style, window.FindResource("AccentButton")),
                "Nach bestätigtem Update muss der Button hervorgehoben bleiben.");
            Check.True(updateButton.IsEnabled, "Nach geschlossenem Dialog muss der Button wieder aktiv sein.");
            Check.Equal(0, fake.DownloadCalls, "Ohne Bestätigung im Dialog darf nichts heruntergeladen werden.");

            InvokeWithOpenDialog<UpdateWindow>(
                () => UiTests.RaiseClick(updateButton),
                dialog =>
                {
                    if (dialog.State != UpdateDialogState.UpdateAvailable)
                    {
                        return false;
                    }

                    UiTests.RaiseClick(UiTests.Find<Button>(dialog, "CloseButton"));
                    return true;
                });

            UiTests.PumpDispatcher();
            Check.Equal(1, fake.CheckCalls,
                "Ein bereits bekanntes Update muss ohne erneute Netzwerkprüfung angezeigt werden.");
            Check.True(ReferenceEquals(updateButton.Style, window.FindResource("AccentButton")),
                "Der Button muss auch nach erneutem Öffnen hervorgehoben bleiben.");
        }
        finally
        {
            CloseWindow(window);
        }
    }

    public static void MainWindow_StandardConstructorsDoNotCreateUpdateService()
    {
        UiTests.EnsureApplication();

        MainWindow? window = null;
        try
        {
            window = new MainWindow();
            window.Show();
            UiTests.PumpDispatcher();
            PumpFor(TimeSpan.FromMilliseconds(60));

            Check.True(GetFieldValue(window, "_updateService") is null,
                "Der öffentliche Konstruktor darf ohne ausdrückliche Injektion keinen Update-Dienst anlegen.");
            Check.False(UiTests.GetField<bool>(window, "_isCheckingUpdates"),
                "Ohne Update-Dienst darf keine automatische Prüfung laufen.");
            Check.Equal("Nach Updates suchen", UiTests.Find<Button>(window, "UpdateButton").Content as string,
                "Ohne Update-Dienst muss der Button die normale Beschriftung zeigen.");
            CloseWindow(window);
            window = null;

            window = new MainWindow(AppSettings.Default, settingsStore: null);
            window.Show();
            UiTests.PumpDispatcher();
            PumpFor(TimeSpan.FromMilliseconds(60));

            Check.True(GetFieldValue(window, "_updateService") is null,
                "Auch der Konstruktor mit Einstellungen darf ohne Injektion keinen Update-Dienst anlegen.");
            Check.False(UiTests.GetField<bool>(window, "_isCheckingUpdates"),
                "Auch mit Einstellungen darf ohne Dienst keine automatische Prüfung laufen.");
        }
        finally
        {
            CloseWindow(window);
        }
    }

    public static void MainWindow_SettingsDialogPersistsAutomaticUpdateCheck(string outputDirectory)
    {
        UiTests.EnsureApplication();

        string root = Path.Combine(outputDirectory, "ui-update-settings-test");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);
        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        var initial = new AppSettings
        {
            Hotkey = HotkeyGesture.Default,
            AutomaticUpdateCheck = true,
        };
        Check.True(store.Save(initial).Success, "Ausgangseinstellungen müssen gespeichert werden können.");
        SettingsLoadResult loaded = store.Load();

        MainWindow? window = null;
        try
        {
            window = new MainWindow(loaded.Settings, store, loaded.Warning);
            window.Show();
            UiTests.PumpDispatcher();

            Button settingsButton = UiTests.Find<Button>(window, "SettingsButton");
            TextBlock statusText = UiTests.Find<TextBlock>(window, "StatusText");

            InvokeWithOpenDialog<SettingsWindow>(
                () => UiTests.RaiseClick(settingsButton),
                dialog =>
                {
                    CheckBox checkBox = UiTests.Find<CheckBox>(dialog, "AutomaticUpdateCheckBox");
                    Check.True(checkBox.IsChecked == true, "Aktivierte automatische Prüfung muss vorbelegt sein.");
                    checkBox.IsChecked = false;
                    UiTests.RaiseClick(UiTests.Find<Button>(dialog, "ApplyButton"));
                    return true;
                });

            UiTests.PumpDispatcher();
            SettingsLoadResult afterDisable = store.Load();
            Check.False(afterDisable.Settings.AutomaticUpdateCheck,
                "Unveränderter Hotkey darf das Speichern der Update-Einstellung nicht verhindern.");
            Check.Equal(HotkeyGesture.Default, afterDisable.Settings.Hotkey,
                "Der Hotkey darf sich beim Ändern der Update-Einstellung nicht ändern.");
            Check.False(UiTests.GetField<AppSettings>(window, "_settings").AutomaticUpdateCheck,
                "Die geänderte Update-Einstellung muss im Hauptfenster ankommen.");
            Check.Equal("Automatische Update-Prüfung deaktiviert.", statusText.Text,
                "Die Statusleiste muss die deaktivierte automatische Prüfung melden.");

            InvokeWithOpenDialog<SettingsWindow>(
                () => UiTests.RaiseClick(settingsButton),
                dialog =>
                {
                    CheckBox checkBox = UiTests.Find<CheckBox>(dialog, "AutomaticUpdateCheckBox");
                    Check.False(checkBox.IsChecked == true, "Deaktivierte Einstellung muss beim erneuten Öffnen vorbelegt sein.");
                    checkBox.IsChecked = true;
                    UiTests.RaiseClick(UiTests.Find<Button>(dialog, "ApplyButton"));
                    return true;
                });

            UiTests.PumpDispatcher();
            Check.True(store.Load().Settings.AutomaticUpdateCheck,
                "Erneutes Aktivieren muss gespeichert werden.");
            Check.True(UiTests.GetField<AppSettings>(window, "_settings").AutomaticUpdateCheck,
                "Erneutes Aktivieren muss im Hauptfenster ankommen.");
            Check.Equal("Automatische Update-Prüfung aktiviert.", statusText.Text,
                "Die Statusleiste muss die aktivierte automatische Prüfung melden.");
        }
        finally
        {
            CloseWindow(window);
        }
    }

    public static void UpdateWindow_ChecksAndShowsReleaseDetails()
    {
        UiTests.EnsureApplication();

        var current = new SoftwareVersion(0, 3, 0);
        var release = CreateRelease(new SoftwareVersion(0, 4, 0), "## Änderungen\n\n- Update-Dialog");
        var checkGate = new TaskCompletionSource<UpdateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeUpdateService((_, _) => checkGate.Task);
        var installation = new UpdateInstallation(UpdateInstallationKind.Installed, @"C:\Test\ShotDesk.exe", @"C:\Test");

        UpdateWindow? dialog = null;
        try
        {
            dialog = new UpdateWindow(fake, current, knownResult: null, detectInstallation: () => installation);
            dialog.Show();
            UiTests.PumpDispatcher();

            WaitUntil(() => fake.CheckCalls == 1, "Der Dialog muss beim Öffnen nach Updates suchen.");
            Check.Equal(UpdateDialogState.Checking, dialog.State, "Der Dialog muss im Prüfzustand starten.");
            Check.Equal("Suche nach Updates…", UiTests.Find<TextBlock>(dialog, "StateTitleText").Text,
                "Der Prüfzustand muss eine passende Überschrift zeigen.");
            Check.Equal(Visibility.Visible, UiTests.Find<StackPanel>(dialog, "ProgressPanel").Visibility,
                "Während der Prüfung muss der Fortschrittsbereich sichtbar sein.");
            Check.True(UiTests.Find<ProgressBar>(dialog, "DownloadProgressBar").IsIndeterminate,
                "Während der Prüfung muss der Fortschritt unbestimmt sein.");
            Check.Equal(Visibility.Collapsed, UiTests.Find<Border>(dialog, "ReleasePanel").Visibility,
                "Vor dem Ergebnis dürfen keine Release-Details erscheinen.");
            Check.Equal(Visibility.Collapsed, UiTests.Find<Button>(dialog, "PrimaryButton").Visibility,
                "Vor dem Ergebnis darf kein Download angeboten werden.");
            Check.Equal("Abbrechen", UiTests.Find<Button>(dialog, "CloseButton").Content as string,
                "Während der Prüfung muss der Dialog abbrechbar sein.");

            checkGate.TrySetResult(new UpdateCheckResult(current, release.Version, release));
            WaitUntil(() => dialog.State == UpdateDialogState.UpdateAvailable,
                "Nach der Prüfung muss das verfügbare Update angezeigt werden.");

            Check.Equal($"Update {release.Version} verfügbar", UiTests.Find<TextBlock>(dialog, "StateTitleText").Text,
                "Der verfügbare Zustand muss die neue Version nennen.");
            Check.Equal($"{current}  →  {release.Version}", UiTests.Find<TextBlock>(dialog, "VersionText").Text,
                "Der Dialog muss den Versionswechsel anzeigen.");
            Check.Equal(release.ReleaseNotes.TrimEnd(), UiTests.Find<TextBlock>(dialog, "ReleaseNotesText").Text,
                "Der Dialog muss die Release-Notizen anzeigen.");
            UpdateAsset installer = release.GetAsset(UpdateInstallationKind.Installed)
                ?? throw new VerificationException("Installer-Asset muss vorhanden sein.");
            Check.Equal("Größe: " + UpdateWindow.FormatByteSize(installer.SizeBytes),
                UiTests.Find<TextBlock>(dialog, "SizeText").Text,
                "Der Dialog muss die Größe des Installers anzeigen.");
            Check.Equal(Visibility.Visible, UiTests.Find<Border>(dialog, "ReleasePanel").Visibility,
                "Release-Details müssen sichtbar sein.");
            Button primary = UiTests.Find<Button>(dialog, "PrimaryButton");
            Check.Equal(Visibility.Visible, primary.Visibility, "Der Download-Button muss sichtbar sein.");
            Check.Equal("Herunterladen und installieren", primary.Content as string,
                "Der Download-Button muss die Aktion beschreiben.");
            Check.Equal("Später", UiTests.Find<Button>(dialog, "CloseButton").Content as string,
                "Der Dialog muss das Update aufschieben können.");
            Check.Equal(Visibility.Visible, UiTests.Find<Button>(dialog, "ReleasePageButton").Visibility,
                "Der Link zur Release-Seite muss sichtbar sein.");
            Check.True(dialog.CheckResult is { IsUpdateAvailable: true }, "Das Prüfergebnis muss gemerkt sein.");

            dialog.Close();
            dialog = null;
        }
        finally
        {
            CloseWindow(dialog);
        }

        var upToDate = new UpdateCheckResult(current, current, null);
        var currentFake = new FakeUpdateService((_, _) => Task.FromResult(upToDate));
        dialog = null;
        try
        {
            dialog = new UpdateWindow(currentFake, current);
            dialog.Show();
            UiTests.PumpDispatcher();
            WaitUntil(() => dialog.State == UpdateDialogState.UpToDate,
                "Ohne neueres Release muss der Dialog den aktuellen Stand melden.");

            Check.Equal("ShotDesk ist aktuell", UiTests.Find<TextBlock>(dialog, "StateTitleText").Text,
                "Der aktuelle Zustand muss eine passende Überschrift zeigen.");
            Check.Equal($"Du verwendest bereits die neueste Version ({current}).",
                UiTests.Find<TextBlock>(dialog, "StateMessageText").Text,
                "Der aktuelle Zustand muss die installierte Version nennen.");
            Check.Equal(Visibility.Collapsed, UiTests.Find<Button>(dialog, "PrimaryButton").Visibility,
                "Ohne Update darf kein Download angeboten werden.");
            Check.Equal(Visibility.Collapsed, UiTests.Find<Border>(dialog, "ReleasePanel").Visibility,
                "Ohne Update dürfen keine Release-Details erscheinen.");
            Check.Equal("Schließen", UiTests.Find<Button>(dialog, "CloseButton").Content as string,
                "Der aktuelle Zustand muss mit Schließen beendet werden können.");
            Check.True(dialog.CheckResult is { IsUpdateAvailable: false }, "Aktueller Stand muss als Ergebnis gemerkt sein.");
            Check.Equal(0, currentFake.DownloadCalls, "Ohne Update darf kein Download starten.");
        }
        finally
        {
            CloseWindow(dialog);
        }
    }

    public static void UpdateWindow_ShowsCheckErrorAndRetries()
    {
        UiTests.EnsureApplication();

        var current = new SoftwareVersion(0, 3, 0);
        var release = CreateRelease(new SoftwareVersion(0, 4, 0));
        int attempts = 0;
        var fake = new FakeUpdateService((_, _) =>
        {
            int attempt = Interlocked.Increment(ref attempts);
            return attempt == 1
                ? Task.FromException<UpdateCheckResult>(new UpdateException("Keine Verbindung zu GitHub."))
                : Task.FromResult(new UpdateCheckResult(current, release.Version, release));
        });

        UpdateWindow? dialog = null;
        try
        {
            dialog = new UpdateWindow(fake, current);
            dialog.Show();
            UiTests.PumpDispatcher();

            WaitUntil(() => dialog.State == UpdateDialogState.Error, "Ein Prüffehler muss im Dialog erscheinen.");
            Check.Equal("Update nicht möglich", UiTests.Find<TextBlock>(dialog, "StateTitleText").Text,
                "Der Fehlerzustand muss eine passende Überschrift zeigen.");
            Check.Equal("Keine Verbindung zu GitHub.", UiTests.Find<TextBlock>(dialog, "StateMessageText").Text,
                "Die Fehlermeldung muss unverändert angezeigt werden.");
            Button retry = UiTests.Find<Button>(dialog, "RetryButton");
            Check.Equal(Visibility.Visible, retry.Visibility, "Nach einem Prüffehler muss ein neuer Versuch möglich sein.");
            Check.True(retry.IsEnabled, "Der neue Versuch muss aktiv sein.");
            Check.Equal(Visibility.Collapsed, UiTests.Find<Button>(dialog, "PrimaryButton").Visibility,
                "Nach einem Prüffehler darf kein Download angeboten werden.");
            Check.Equal(Visibility.Collapsed, UiTests.Find<Border>(dialog, "ReleasePanel").Visibility,
                "Nach einem Prüffehler dürfen keine Release-Details erscheinen.");
            Check.Equal("Schließen", UiTests.Find<Button>(dialog, "CloseButton").Content as string,
                "Der Fehlerzustand muss geschlossen werden können.");

            UiTests.RaiseClick(retry);
            WaitUntil(() => dialog.State == UpdateDialogState.UpdateAvailable,
                "Der neue Versuch muss das Update laden können.");

            Check.Equal(2, fake.CheckCalls, "Der neue Versuch muss eine weitere Prüfung auslösen.");
            Check.Equal(Visibility.Collapsed, retry.Visibility, "Nach dem Erfolg darf kein neuer Versuch angeboten werden.");
            Check.Equal($"Update {release.Version} verfügbar", UiTests.Find<TextBlock>(dialog, "StateTitleText").Text,
                "Nach dem erneuten Versuch muss das Update erscheinen.");
            Check.Equal("Später", UiTests.Find<Button>(dialog, "CloseButton").Content as string,
                "Nach dem Erfolg muss der Dialog das Update aufschieben können.");
        }
        finally
        {
            CloseWindow(dialog);
        }
    }

    public static void UpdateWindow_DownloadsAndLaunchesHelper(string outputDirectory)
    {
        UiTests.EnsureApplication();

        string root = Path.Combine(outputDirectory, "ui-update-download-test");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        string targetDirectory = Path.Combine(root, "target");
        Directory.CreateDirectory(targetDirectory);
        string targetExecutable = Path.Combine(targetDirectory, "ShotDesk.exe");
        File.WriteAllBytes(targetExecutable, [0x4D, 0x5A, 0x01, 0x02]);
        string workDirectory = Path.Combine(root, "work");

        var current = new SoftwareVersion(0, 3, 0);
        var release = CreateRelease(new SoftwareVersion(0, 4, 0));
        var knownResult = new UpdateCheckResult(current, release.Version, release);
        var downloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var downloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        int confirmCalls = 0;
        int beforeInstallationCalls = 0;
        int createWorkCalls = 0;
        int launchCalls = 0;
        SoftwareVersion? createdVersion = null;
        string? helperPath = null;
        UpdateHelperCommand? launchedCommand = null;
        string? downloadDirectory = null;

        var fake = new FakeUpdateService(
            (_, _) => Task.FromResult(knownResult),
            async (asset, destination, progress, cancellationToken) =>
            {
                downloadDirectory = destination;
                Directory.CreateDirectory(destination);
                string filePath = Path.Combine(destination, asset.Name);
                File.WriteAllBytes(filePath, [1, 2, 3]);
                progress?.Report(new UpdateDownloadProgress(50, 100));
                downloadStarted.TrySetResult();
                await downloadGate.Task.WaitAsync(cancellationToken);
                progress?.Report(new UpdateDownloadProgress(100, 100));
                return new UpdateDownloadResult(filePath, 3, asset.Sha256 ?? new string('a', 64));
            });

        var installation = new UpdateInstallation(UpdateInstallationKind.Portable, targetExecutable, targetDirectory);
        UpdateWindow? dialog = null;
        try
        {
            dialog = new UpdateWindow(
                fake,
                current,
                knownResult,
                confirmInstallation: () =>
                {
                    confirmCalls++;
                    return true;
                },
                beforeInstallation: () => beforeInstallationCalls++,
                detectInstallation: () => installation,
                createWorkDirectory: version =>
                {
                    createWorkCalls++;
                    createdVersion = version;
                    Directory.CreateDirectory(workDirectory);
                    return workDirectory;
                },
                launchHelper: (path, command) =>
                {
                    launchCalls++;
                    helperPath = path;
                    launchedCommand = command;
                });

            dialog.Show();
            UiTests.PumpDispatcher();

            Button primary = UiTests.Find<Button>(dialog, "PrimaryButton");
            Check.Equal(0, fake.CheckCalls, "Ein bekanntes Prüfergebnis darf keinen erneuten Abruf auslösen.");
            UiTests.RaiseClick(primary);

            WaitUntil(() => downloadStarted.Task.IsCompleted, "Der Download muss angestoßen werden.");
            UiTests.PumpDispatcher();

            Check.Equal(UpdateDialogState.Downloading, dialog.State, "Während des Downloads muss der Downloadzustand aktiv sein.");
            Check.Equal(1, confirmCalls, "Vor dem Download muss die Installation bestätigt werden.");
            Check.Equal(0, beforeInstallationCalls, "Vor dem erfolgreichen Download darf nichts vorbereitet werden.");
            Check.Equal(0, launchCalls, "Vor dem erfolgreichen Download darf kein Helfer starten.");
            Check.Equal($"Update {release.Version} wird heruntergeladen…",
                UiTests.Find<TextBlock>(dialog, "StateTitleText").Text,
                "Der Downloadzustand muss die Version nennen.");
            Check.Equal(Visibility.Visible, UiTests.Find<StackPanel>(dialog, "ProgressPanel").Visibility,
                "Während des Downloads muss der Fortschrittsbereich sichtbar sein.");
            ProgressBar progressBar = UiTests.Find<ProgressBar>(dialog, "DownloadProgressBar");
            Check.False(progressBar.IsIndeterminate, "Mit bekannter Gesamtgröße muss der Fortschritt bestimmt sein.");
            Check.Near(0.5, progressBar.Value, 0.001, "Der Fortschrittsbalken muss den gemeldeten Anteil zeigen.");
            Check.Equal(
                $"50 % · {UpdateWindow.FormatByteSize(50)} von {UpdateWindow.FormatByteSize(100)}",
                UiTests.Find<TextBlock>(dialog, "ProgressText").Text,
                "Der Fortschrittstext muss Prozent und Bytes nennen.");
            Check.Equal(Visibility.Collapsed, primary.Visibility, "Während des Downloads darf der Startbutton nicht sichtbar sein.");
            Check.Equal("Abbrechen", UiTests.Find<Button>(dialog, "CloseButton").Content as string,
                "Während des Downloads muss der Dialog abbrechbar sein.");
            Check.Equal(Path.Combine(workDirectory, UpdateHelperLauncher.DownloadDirectoryName), downloadDirectory,
                "Der Download muss im Download-Unterordner des Arbeitsordners landen.");

            downloadGate.TrySetResult();
            WaitUntil(() => dialog.InstallationStarted, "Nach dem Download muss der Update-Helfer gestartet werden.");
            UiTests.PumpDispatcher();

            Check.Equal(1, beforeInstallationCalls, "Vor dem Start des Helfers müssen die Einstellungen gespeichert werden.");
            Check.Equal(1, createWorkCalls, "Der Arbeitsordner muss genau einmal angelegt werden.");
            Check.Equal(release.Version, createdVersion, "Der Arbeitsordner muss für die neue Version angelegt werden.");
            Check.Equal(1, launchCalls, "Der Update-Helfer muss genau einmal gestartet werden.");
            Check.Equal(1, fake.DownloadCalls, "Das Asset muss genau einmal heruntergeladen werden.");
            string expectedHelperPath = Path.Combine(workDirectory, UpdateHelperLauncher.HelperDirectoryName, "ShotDesk.exe");
            Check.Equal(expectedHelperPath, helperPath, "Der Helfer muss aus dem Arbeitsordner gestartet werden.");
            Check.True(File.Exists(expectedHelperPath), "Die Helfer-Kopie muss im Arbeitsordner liegen.");

            UpdateHelperCommand command = launchedCommand
                ?? throw new VerificationException("Der Update-Helfer muss ein Kommando erhalten.");
            Check.Equal(UpdateInstallationKind.Portable, command.Kind, "Der Helfer muss den portablen Modus erhalten.");
            Check.Equal(Path.Combine(workDirectory, UpdateHelperLauncher.DownloadDirectoryName, "ShotDesk.exe"),
                command.DownloadedFilePath, "Das Kommando muss auf das heruntergeladene Paket zeigen.");
            Check.Equal(targetExecutable, command.TargetExecutablePath, "Das Kommando muss auf die zu ersetzende EXE zeigen.");
            Check.Equal(Environment.ProcessId, command.ProcessId, "Das Kommando muss die PID der laufenden Instanz enthalten.");
            Check.False(dialog.IsVisible, "Nach erfolgreicher Vorbereitung muss der Dialog geschlossen sein.");
            dialog = null;
        }
        finally
        {
            CloseWindow(dialog);
            TryDeleteDirectory(root);
        }
    }

    public static void UpdateWindow_ConfirmDeclineDoesNotDownload()
    {
        UiTests.EnsureApplication();

        var current = new SoftwareVersion(0, 3, 0);
        var release = CreateRelease(new SoftwareVersion(0, 4, 0));
        var knownResult = new UpdateCheckResult(current, release.Version, release);
        var fake = new FakeUpdateService((_, _) => Task.FromResult(knownResult)) { DownloadFailsIfCalled = true };

        UpdateWindow? dialog = null;
        try
        {
            dialog = new UpdateWindow(
                fake,
                current,
                knownResult,
                confirmInstallation: () => false,
                detectInstallation: () => new UpdateInstallation(
                    UpdateInstallationKind.Portable,
                    @"C:\Test\ShotDesk.exe",
                    @"C:\Test"));

            dialog.Show();
            UiTests.PumpDispatcher();
            UiTests.RaiseClick(UiTests.Find<Button>(dialog, "PrimaryButton"));
            UiTests.PumpDispatcher();

            Check.Equal(0, fake.DownloadCalls, "Ohne Bestätigung darf kein Download starten.");
            Check.Equal(UpdateDialogState.UpdateAvailable, dialog.State,
                "Nach abgelehnter Bestätigung muss der Dialog beim Updateangebot bleiben.");
            Check.True(dialog.IsVisible, "Nach abgelehnter Bestätigung darf der Dialog nicht schließen.");
            Check.Equal(Visibility.Visible, UiTests.Find<Button>(dialog, "PrimaryButton").Visibility,
                "Der Download-Button muss weiterhin verfügbar sein.");
        }
        finally
        {
            CloseWindow(dialog);
        }
    }

    private static void WaitUntil(Func<bool> condition, string message, int timeoutMilliseconds = 5000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMilliseconds)
            {
                throw new VerificationException(message);
            }

            UiTests.PumpDispatcher();
            Thread.Sleep(10);
        }

        UiTests.PumpDispatcher();
    }

    private static void PumpFor(TimeSpan duration)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < duration)
        {
            UiTests.PumpDispatcher();
            Thread.Sleep(10);
        }
    }

    private static void InvokeWithOpenDialog<TWindow>(Action action, Func<TWindow, bool> tryInteract)
        where TWindow : Window
    {
        const int MaxAttempts = 250;

        Exception? failure = null;
        int attempts = 0;
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
        {
            Interval = TimeSpan.FromMilliseconds(20),
        };
        timer.Tick += (_, _) =>
        {
            if (failure is not null)
            {
                timer.Stop();
                return;
            }

            TWindow? dialog = Application.Current.Windows
                .OfType<TWindow>()
                .FirstOrDefault(window => window.IsLoaded && window.IsVisible);
            if (dialog is null)
            {
                if (++attempts >= MaxAttempts)
                {
                    failure = new VerificationException($"Dialog {typeof(TWindow).Name} wurde nicht geöffnet.");
                    timer.Stop();
                }

                return;
            }

            try
            {
                if (tryInteract(dialog))
                {
                    timer.Stop();
                    return;
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                timer.Stop();
                try
                {
                    dialog.Close();
                }
                catch
                {
                    // Der ursprüngliche Fehler ist ausschlaggebend.
                }

                return;
            }

            if (++attempts >= MaxAttempts)
            {
                failure = new VerificationException(
                    $"Dialog {typeof(TWindow).Name} erreichte den erwarteten Zustand nicht.");
                timer.Stop();
                try
                {
                    dialog.Close();
                }
                catch
                {
                    // Der ursprüngliche Fehler ist ausschlaggebend.
                }
            }
        };

        timer.Start();
        try
        {
            action();
        }
        catch (Exception ex) when (failure is null)
        {
            failure = ex;
        }
        finally
        {
            timer.Stop();
        }

        if (failure is VerificationException verificationFailure)
        {
            throw verificationFailure;
        }

        if (failure is not null)
        {
            throw new VerificationException(
                $"Interaktion mit {typeof(TWindow).Name} fehlgeschlagen: {failure.GetType().Name}: {failure.Message}");
        }
    }

    private static UpdateRelease CreateRelease(SoftwareVersion version, string? releaseNotes = null)
    {
        string sha256 = new('a', 64);
        string tag = $"v{version}";
        string downloadBase = $"https://github.com/paulpf/ShotDesk/releases/download/{tag}/";
        return new UpdateRelease(
            version,
            tag,
            $"ShotDesk {tag}",
            releaseNotes ?? "## Änderungen\n\n- Automatische Updates",
            new Uri($"https://github.com/paulpf/ShotDesk/releases/tag/{tag}"),
            [
                new UpdateAsset($"ShotDesk-Setup-{version}.exe", new Uri(downloadBase + $"ShotDesk-Setup-{version}.exe"), 60L * 1024 * 1024, sha256),
                new UpdateAsset(UpdateRelease.PortableAssetName, new Uri(downloadBase + UpdateRelease.PortableAssetName), 65L * 1024 * 1024, sha256),
            ]);
    }

    private static SoftwareVersion NextMinor(SoftwareVersion version)
    {
        return new SoftwareVersion(version.Major, version.Minor + 1, 0);
    }

    private static object? GetFieldValue(object target, string fieldName)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new VerificationException($"Das Feld „{fieldName}“ wurde auf {target.GetType().Name} nicht gefunden.");
        return field.GetValue(target);
    }

    private static void CloseWindow(Window? window)
    {
        if (window is null)
        {
            return;
        }

        try
        {
            window.Close();
            UiTests.PumpDispatcher();
        }
        catch
        {
            // Bereinigungsfehler dürfen das ursprüngliche Testergebnis nicht verdecken.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Aufräumfehler im Ausgabeordner dürfen den Test nicht verfälschen.
        }
    }

    private sealed class FakeUpdateService : IUpdateService
    {
        private readonly Func<SoftwareVersion, CancellationToken, Task<UpdateCheckResult>> _check;
        private readonly Func<UpdateAsset, string, IProgress<UpdateDownloadProgress>?, CancellationToken, Task<UpdateDownloadResult>>? _download;
        private int _checkCalls;
        private int _downloadCalls;

        public FakeUpdateService(
            Func<SoftwareVersion, CancellationToken, Task<UpdateCheckResult>> check,
            Func<UpdateAsset, string, IProgress<UpdateDownloadProgress>?, CancellationToken, Task<UpdateDownloadResult>>? download = null)
        {
            _check = check;
            _download = download;
        }

        public bool DownloadFailsIfCalled { get; init; }

        public int CheckCalls => Volatile.Read(ref _checkCalls);

        public int DownloadCalls => Volatile.Read(ref _downloadCalls);

        public Task<UpdateCheckResult> CheckForUpdatesAsync(
            SoftwareVersion currentVersion,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _checkCalls);
            return _check(currentVersion, cancellationToken);
        }

        public Task<UpdateDownloadResult> DownloadAsync(
            UpdateAsset asset,
            string destinationDirectory,
            IProgress<UpdateDownloadProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _downloadCalls);
            if (_download is null)
            {
                if (DownloadFailsIfCalled)
                {
                    throw new VerificationException("Download darf in diesem Test nicht aufgerufen werden.");
                }

                throw new VerificationException("Unerwarteter Download im Test.");
            }

            return _download(asset, destinationDirectory, progress, cancellationToken);
        }
    }
}
