using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.App;

/// <summary>Zustände des Update-Dialogs.</summary>
internal enum UpdateDialogState
{
    None,
    Checking,
    UpToDate,
    UpdateAvailable,
    Downloading,
    Preparing,
    Error,
    InstallationStarted,
}

/// <summary>
/// Modal geöffneter Update-Dialog. Er sucht nach einer neuen Version, zeigt
/// Release-Notizen und Größe, lädt das passende Paket mit Fortschritt herunter,
/// verifiziert es (im <see cref="UpdateService"/>) und startet anschließend den
/// Update-Helfer. Die eigentliche Installation erfolgt im Helferprozess.
/// </summary>
public partial class UpdateWindow : Window
{
    private static readonly Brush WarningBrush = CreateFrozenBrush(251, 191, 36);

    private readonly IUpdateService _service;
    private readonly SoftwareVersion _currentVersion;
    private readonly Func<bool> _confirmInstallation;
    private readonly Action _beforeInstallation;
    private readonly Func<UpdateInstallation> _detectInstallation;
    private readonly Func<SoftwareVersion, string> _createWorkDirectory;
    private readonly Action<string, UpdateHelperCommand> _launchHelper;
    private readonly Brush _secondaryBrush;

    private CancellationTokenSource? _operationCts;
    private UpdateRelease? _release;
    private UpdateDialogState _retryTarget = UpdateDialogState.None;
    private UpdateDialogState _state = UpdateDialogState.Checking;
    private bool _isBusy;
    private bool _isLoadedOnce;
    private bool _isClosed;

    /// <summary>Öffnet den Dialog und sucht selbst nach Updates, sofern kein Ergebnis übergeben wurde.</summary>
    /// <param name="service">Update-Dienst (Produktion: <see cref="UpdateService"/>).</param>
    /// <param name="currentVersion">Installierte Version für den Vergleich.</param>
    /// <param name="knownResult">Bereits bekanntes Prüfergebnis, z. B. von der automatischen Startprüfung.</param>
    public UpdateWindow(IUpdateService service, SoftwareVersion currentVersion, UpdateCheckResult? knownResult = null)
        : this(service, currentVersion, knownResult, null, null, null, null, null)
    {
    }

    /// <summary>Interner Konstruktor mit austauschbaren Schritten für Tests (kein echter Download, kein Helferstart).</summary>
    internal UpdateWindow(
        IUpdateService service,
        SoftwareVersion currentVersion,
        UpdateCheckResult? knownResult,
        Func<bool>? confirmInstallation = null,
        Action? beforeInstallation = null,
        Func<UpdateInstallation>? detectInstallation = null,
        Func<SoftwareVersion, string>? createWorkDirectory = null,
        Action<string, UpdateHelperCommand>? launchHelper = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        _currentVersion = currentVersion;
        _confirmInstallation = confirmInstallation ?? (() => true);
        _beforeInstallation = beforeInstallation ?? (() => { });
        _detectInstallation = detectInstallation ?? (() => UpdateInstallation.Detect());
        _createWorkDirectory = createWorkDirectory ?? UpdateHelperLauncher.CreateWorkDirectory;
        _launchHelper = launchHelper ?? UpdateHelperLauncher.LaunchHelper;

        InitializeComponent();
        _secondaryBrush = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.LightGray;
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += OnClosed;

        if (knownResult is not null)
        {
            CheckResult = knownResult;
            if (knownResult.IsUpdateAvailable && knownResult.Release is not null)
            {
                ShowUpdateAvailable(knownResult.Release);
            }
            else
            {
                ShowUpToDate();
            }
        }
        else
        {
            ShowChecking();
        }
    }

    /// <summary>Letztes erfolgreiches Prüfergebnis (auch „aktuell“); <c>null</c>, solange keine Prüfung abgeschlossen ist.</summary>
    public UpdateCheckResult? CheckResult { get; private set; }

    /// <summary><c>true</c>, sobald der Update-Helfer gestartet wurde und die Anwendung beendet werden muss.</summary>
    public bool InstallationStarted { get; private set; }

    internal UpdateDialogState State => _state;

    /// <summary>Formatiert eine Bytegröße für die Anzeige (KB/MB/GB mit einer Dezimalstelle).</summary>
    internal static string FormatByteSize(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        if (bytes >= 1024L * 1024 * 1024)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0.00} GB", bytes / (1024d * 1024 * 1024));
        }

        if (bytes >= 1024L * 1024)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0.0} MB", bytes / (1024d * 1024));
        }

        if (bytes >= 1024)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0.0} KB", bytes / 1024d);
        }

        return string.Format(CultureInfo.CurrentCulture, "{0:0} Bytes", bytes);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isLoadedOnce)
        {
            return;
        }

        _isLoadedOnce = true;
        if (_state == UpdateDialogState.Checking && !_isBusy)
        {
            _ = StartCheckAsync();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // Während der Installationsvorbereitung darf der Dialog nicht geschlossen werden.
        if (_state == UpdateDialogState.Preparing)
        {
            e.Cancel = true;
            return;
        }

        CancelOperation();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        CancelOperation();
    }

    /// <summary>Fragt das neueste Release ab und wechselt in den passenden Zustand.</summary>
    internal async Task StartCheckAsync()
    {
        if (_isBusy || _isClosed)
        {
            return;
        }

        CancelOperation();
        var cts = new CancellationTokenSource();
        _operationCts = cts;
        _isBusy = true;
        _release = null;
        ShowChecking();

        try
        {
            UpdateCheckResult result = await _service.CheckForUpdatesAsync(_currentVersion, cts.Token);
            if (cts.IsCancellationRequested || _isClosed)
            {
                return;
            }

            CheckResult = result;
            if (result.IsUpdateAvailable && result.Release is not null)
            {
                ShowUpdateAvailable(result.Release);
            }
            else
            {
                ShowUpToDate();
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Dialog wurde geschlossen; es gibt nichts anzuzeigen.
        }
        catch (UpdateException ex)
        {
            if (!cts.IsCancellationRequested && !_isClosed)
            {
                ShowError(ex.Message, UpdateDialogState.Checking);
            }
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested && !_isClosed)
            {
                ShowError($"Bei der Update-Prüfung ist ein unerwarteter Fehler aufgetreten: {ex.Message}", UpdateDialogState.Checking);
            }
        }
        finally
        {
            if (ReferenceEquals(_operationCts, cts))
            {
                _operationCts = null;
            }

            _isBusy = false;
            cts.Dispose();
        }
    }

    /// <summary>
    /// Bestätigt die Installation, lädt das passende Asset herunter, bereitet den
    /// Update-Helfer vor und startet ihn. Bei Fehlern bleibt der Dialog mit einer
    /// Meldung offen.
    /// </summary>
    internal async Task StartDownloadAndInstallAsync()
    {
        if (_isBusy || _isClosed || _state != UpdateDialogState.UpdateAvailable || _release is not { } release)
        {
            return;
        }

        UpdateInstallation installation;
        UpdateAsset? asset;
        try
        {
            installation = _detectInstallation();
            asset = release.GetAsset(installation.Kind);
            if (asset is null)
            {
                string expected = installation.IsInstalled
                    ? release.ExpectedInstallerName
                    : UpdateRelease.PortableAssetName;
                throw new UpdateException(
                    $"Im Release {release.Version} wurde kein passendes Paket für diese Installation gefunden (erwartet: {expected}).");
            }
        }
        catch (UpdateException ex)
        {
            ShowError(ex.Message, UpdateDialogState.UpdateAvailable);
            return;
        }

        if (!_confirmInstallation())
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _operationCts = cts;
        _isBusy = true;

        try
        {
            string workDirectory = _createWorkDirectory(release.Version);
            string downloadDirectory = UpdateHelperLauncher.GetDownloadDirectory(workDirectory);
            ShowDownloading(asset);

            // Fortschritt wird ausdrücklich über den Fenster-Dispatcher gemeldet, damit
            // die Aktualisierung auch ohne ambienten SynchronizationContext UI-threadsicher bleibt.
            var progress = new DispatcherProgress<UpdateDownloadProgress>(Dispatcher, OnDownloadProgress);
            UpdateDownloadResult downloaded = await _service.DownloadAsync(asset, downloadDirectory, progress, cts.Token);
            if (cts.IsCancellationRequested || _isClosed)
            {
                return;
            }

            ShowPreparing();
            _beforeInstallation();

            string helperPath = UpdateHelperLauncher.PrepareHelperExecutable(workDirectory, installation.ExecutablePath);
            UpdateHelperCommand command = UpdateHelperCommand.Create(
                installation.Kind,
                downloaded.FilePath,
                installation.ExecutablePath,
                Environment.ProcessId);
            _launchHelper(helperPath, command);

            InstallationStarted = true;
            _state = UpdateDialogState.InstallationStarted;
            Close();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Vom Benutzer abgebrochen; die unvollständige Datei entfernt der Dienst.
        }
        catch (UpdateException ex)
        {
            if (!_isClosed)
            {
                ShowError(ex.Message, UpdateDialogState.UpdateAvailable);
            }
        }
        catch (Exception ex)
        {
            if (!_isClosed)
            {
                ShowError($"Das Update konnte nicht vorbereitet werden: {ex.Message}", UpdateDialogState.UpdateAvailable);
            }
        }
        finally
        {
            if (ReferenceEquals(_operationCts, cts))
            {
                _operationCts = null;
            }

            _isBusy = false;
            cts.Dispose();
        }
    }

    private async void OnPrimaryClick(object sender, RoutedEventArgs e)
    {
        await StartDownloadAndInstallAsync();
    }

    private void OnRetryClick(object sender, RoutedEventArgs e)
    {
        if (_isBusy || _isClosed)
        {
            return;
        }

        if (_retryTarget == UpdateDialogState.Checking)
        {
            _ = StartCheckAsync();
        }
        else if (_retryTarget == UpdateDialogState.UpdateAvailable && _release is not null)
        {
            ShowUpdateAvailable(_release);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnReleasePageClick(object sender, RoutedEventArgs e)
    {
        Uri? uri = _release?.ReleasePageUri;
        if (uri is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(
                this,
                $"Die Release-Seite konnte nicht geöffnet werden:\n{ex.Message}\n\n{uri.AbsoluteUri}",
                "ShotDesk – Update",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnDownloadProgress(UpdateDownloadProgress progress)
    {
        if (_isClosed || _state != UpdateDialogState.Downloading)
        {
            return;
        }

        if (progress.Fraction is double fraction)
        {
            DownloadProgressBar.IsIndeterminate = false;
            DownloadProgressBar.Value = fraction;
            ProgressText.Text =
                $"{fraction * 100:0} % · {FormatByteSize(progress.BytesReceived)} von {FormatByteSize(progress.TotalBytes)}";
        }
        else
        {
            DownloadProgressBar.IsIndeterminate = true;
            ProgressText.Text = $"{FormatByteSize(progress.BytesReceived)} heruntergeladen";
        }
    }

    private void ShowChecking()
    {
        _state = UpdateDialogState.Checking;
        _retryTarget = UpdateDialogState.None;
        StateTitleText.Text = "Suche nach Updates…";
        StateMessageText.Text = "ShotDesk prüft bei GitHub, ob eine neue Version verfügbar ist.";
        StateMessageText.Foreground = _secondaryBrush;
        ReleasePanel.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        DownloadProgressBar.Value = 0;
        ProgressText.Text = "Verbindung zu GitHub wird hergestellt…";
        PrimaryButton.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        CloseButton.Content = "Abbrechen";
        CloseButton.IsEnabled = true;
        ConfigureReleasePageButton();
    }

    private void ShowUpToDate()
    {
        _state = UpdateDialogState.UpToDate;
        _retryTarget = UpdateDialogState.None;
        StateTitleText.Text = "ShotDesk ist aktuell";
        StateMessageText.Text = $"Du verwendest bereits die neueste Version ({_currentVersion}).";
        StateMessageText.Foreground = _secondaryBrush;
        ReleasePanel.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Collapsed;
        PrimaryButton.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        CloseButton.Content = "Schließen";
        CloseButton.IsEnabled = true;
        ConfigureReleasePageButton();
    }

    private void ShowUpdateAvailable(UpdateRelease release)
    {
        _release = release;
        _state = UpdateDialogState.UpdateAvailable;
        _retryTarget = UpdateDialogState.None;
        StateTitleText.Text = $"Update {release.Version} verfügbar";
        StateMessageText.Text =
            $"ShotDesk {_currentVersion} ist installiert. Version {release.Version} kann heruntergeladen und installiert werden.";
        StateMessageText.Foreground = _secondaryBrush;
        VersionText.Text = $"{_currentVersion}  →  {release.Version}";
        ReleaseNotesText.Text = string.IsNullOrWhiteSpace(release.ReleaseNotes)
            ? "Keine Release-Notizen veröffentlicht."
            : release.ReleaseNotes.TrimEnd();
        SizeText.Text = BuildSizeText(release);
        ReleasePanel.Visibility = Visibility.Visible;
        ProgressPanel.Visibility = Visibility.Collapsed;
        PrimaryButton.Visibility = Visibility.Visible;
        PrimaryButton.IsEnabled = true;
        RetryButton.Visibility = Visibility.Collapsed;
        CloseButton.Content = "Später";
        CloseButton.IsEnabled = true;
        ConfigureReleasePageButton();
    }

    private string BuildSizeText(UpdateRelease release)
    {
        try
        {
            UpdateInstallation installation = _detectInstallation();
            UpdateAsset? asset = release.GetAsset(installation.Kind);
            if (asset is { SizeBytes: > 0 })
            {
                return $"Größe: {FormatByteSize(asset.SizeBytes)}";
            }
        }
        catch (UpdateException)
        {
            // Ohne erkennbare Installation bleibt die Größe unbekannt; der Klick meldet den Fehler.
        }

        return "Größe: unbekannt";
    }

    private void ShowDownloading(UpdateAsset asset)
    {
        _state = UpdateDialogState.Downloading;
        _retryTarget = UpdateDialogState.None;
        StateTitleText.Text = $"Update {_release?.Version} wird heruntergeladen…";
        StateMessageText.Text = $"{asset.Name} wird heruntergeladen und anschließend überprüft.";
        StateMessageText.Foreground = _secondaryBrush;
        ReleasePanel.Visibility = _release is not null ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        DownloadProgressBar.Value = 0;
        ProgressText.Text = "Download wird vorbereitet…";
        PrimaryButton.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        CloseButton.Content = "Abbrechen";
        CloseButton.IsEnabled = true;
        ConfigureReleasePageButton();
    }

    private void ShowPreparing()
    {
        _state = UpdateDialogState.Preparing;
        _retryTarget = UpdateDialogState.None;
        StateTitleText.Text = "Update wird installiert…";
        StateMessageText.Text = "ShotDesk wird beendet und anschließend in der neuen Version gestartet.";
        StateMessageText.Foreground = _secondaryBrush;
        ReleasePanel.Visibility = _release is not null ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        ProgressText.Text = "Installation wird vorbereitet…";
        PrimaryButton.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        CloseButton.Content = "Schließen";
        CloseButton.IsEnabled = false;
        ConfigureReleasePageButton();
    }

    private void ShowError(string message, UpdateDialogState retryTarget)
    {
        _state = UpdateDialogState.Error;
        _retryTarget = retryTarget;
        StateTitleText.Text = "Update nicht möglich";
        StateMessageText.Text = message;
        StateMessageText.Foreground = WarningBrush;
        ReleasePanel.Visibility = _release is not null ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Collapsed;
        PrimaryButton.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = retryTarget != UpdateDialogState.None ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.IsEnabled = true;
        CloseButton.Content = "Schließen";
        CloseButton.IsEnabled = true;
        ConfigureReleasePageButton();
    }

    private void ConfigureReleasePageButton()
    {
        ReleasePageButton.Visibility = _release?.ReleasePageUri is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void CancelOperation()
    {
        CancellationTokenSource? cts = _operationCts;
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Der Vorgang war bereits abgeschlossen.
        }
    }

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>Leitet Fortschrittsmeldungen unabhängig vom aufrufenden Thread an den UI-Dispatcher.</summary>
    private sealed class DispatcherProgress<T> : IProgress<T>
    {
        private readonly Dispatcher _dispatcher;
        private readonly Action<T> _handler;

        public DispatcherProgress(Dispatcher dispatcher, Action<T> handler)
        {
            _dispatcher = dispatcher;
            _handler = handler;
        }

        public void Report(T value)
        {
            if (_dispatcher.CheckAccess())
            {
                _handler(value);
                return;
            }

            _dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => _handler(value)));
        }
    }
}
