using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ShotDesk.App.Services;

/// <summary>
/// Führt einen Update-Auftrag im separaten Helferprozess aus: wartet auf das Ende
/// der alten ShotDesk-Instanz, startet bei installierter Kopie den stillen Installer
/// bzw. ersetzt bei der portablen Kopie die EXE und startet ShotDesk anschließend neu.
/// </summary>
public static class UpdateHelper
{
    public const string InstallerArguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER";
    public const string ReleasePageUrl = "https://github.com/paulpf/ShotDesk/releases";

    public static readonly TimeSpan DefaultProcessExitTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan DefaultInstallerTimeout = TimeSpan.FromMinutes(10);

    private const int DefaultReplaceAttempts = 20;
    private static readonly TimeSpan DefaultReplaceRetryDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Einstiegspunkt des Helferprozesses. Gibt <c>0</c> bei Erfolg zurück; bei
    /// Fehlern wird eine Meldung angezeigt und <c>1</c> geliefert.
    /// </summary>
    public static int Run(UpdateHelperCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        try
        {
            ApplyAsync(
                    command,
                    WaitForProcessExitAsync,
                    (installerPath, cancellationToken) => RunInstallerAsync(installerPath, DefaultInstallerTimeout, cancellationToken),
                    StartTargetProcess,
                    DefaultProcessExitTimeout)
                .GetAwaiter()
                .GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            string message = ex is UpdateException
                ? ex.Message
                : $"Das Update konnte nicht abgeschlossen werden: {ex.Message}";
            MessageBox.Show(
                $"{message}\n\nBitte lade die neue Version bei Bedarf manuell von der Release-Seite herunter:\n{ReleasePageUrl}",
                "ShotDesk – Update fehlgeschlagen",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return 1;
        }
    }

    /// <summary>
    /// Kernablauf des Helfers mit austauschbaren Prozessschritten, damit die Logik
    /// ohne echten Installer und ohne Start der Oberfläche getestet werden kann.
    /// </summary>
    internal static async Task ApplyAsync(
        UpdateHelperCommand command,
        Func<int, TimeSpan, CancellationToken, Task<bool>> waitForProcessExit,
        Func<string, CancellationToken, Task<int>> runInstaller,
        Action<string> startTarget,
        TimeSpan processExitTimeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(waitForProcessExit);
        ArgumentNullException.ThrowIfNull(runInstaller);
        ArgumentNullException.ThrowIfNull(startTarget);

        bool exited = await waitForProcessExit(command.ProcessId, processExitTimeout, cancellationToken).ConfigureAwait(false);
        if (!exited)
        {
            throw new UpdateException(
                "ShotDesk wurde nicht rechtzeitig beendet. Das Update wurde abgebrochen; " +
                "bitte starte ShotDesk neu und versuche es erneut.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        switch (command.Kind)
        {
            case UpdateInstallationKind.Installed:
                int exitCode = await runInstaller(command.DownloadedFilePath, cancellationToken).ConfigureAwait(false);
                if (exitCode != 0)
                {
                    throw new UpdateException(
                        $"Der Installer wurde mit Fehlercode {exitCode} beendet. Das Update wurde nicht abgeschlossen.");
                }

                break;

            case UpdateInstallationKind.Portable:
                ReplaceExecutable(
                    command.DownloadedFilePath,
                    command.TargetExecutablePath,
                    cancellationToken: cancellationToken);
                break;

            default:
                throw new UpdateException("Die Installationsart des Updates ist unbekannt.");
        }

        try
        {
            startTarget(command.TargetExecutablePath);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            throw new UpdateException(
                $"Das aktualisierte ShotDesk konnte nicht gestartet werden ({ex.Message}). " +
                "Bitte starte es manuell.",
                ex);
        }
    }

    /// <summary>
    /// Wartet, bis der Prozess mit <paramref name="processId"/> beendet ist. Liefert
    /// <c>true</c>, wenn der Prozess nicht (mehr) läuft; <c>false</c> bei Zeitüberschreitung.
    /// </summary>
    public static async Task<bool> WaitForProcessExitAsync(
        int processId,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        if (processId <= 0)
        {
            return true;
        }

        Process process;
        try
        {
            process = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }

        using (process)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(timeout);
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                // Der Prozess war zwischen Abfrage und Warteaufruf bereits beendet.
                return true;
            }
            catch (Win32Exception)
            {
                // Ohne Zugriff auf den Prozess kann nicht gewartet werden; der Update-Versuch läuft weiter.
                return true;
            }
        }
    }

    /// <summary>Startet den Inno-Setup-Installer still und wartet auf dessen Exitcode.</summary>
    public static Task<int> RunInstallerAsync(string installerPath, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        return RunProcessAndWaitAsync(installerPath, InstallerArguments, timeout, cancellationToken);
    }

    /// <summary>Startet einen Prozess ohne Shell, wartet mit Zeitlimit und liefert dessen Exitcode.</summary>
    internal static async Task<int> RunProcessAndWaitAsync(
        string fileName,
        string arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        try
        {
            if (!process.Start())
            {
                throw new UpdateException("Der Installer konnte nicht gestartet werden.");
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new UpdateException($"Der Installer konnte nicht gestartet werden ({ex.Message}).", ex);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // Der Prozess ist bereits beendet oder nicht mehr erreichbar.
            }

            throw new UpdateException("Der Installer hat nicht rechtzeitig geantwortet und wurde beendet.");
        }

        return process.ExitCode;
    }

    /// <summary>
    /// Ersetzt die laufende portable EXE durch die heruntergeladene Datei. Da Windows
    /// die alte Datei erst nach Prozessende freigibt, wird der Kopiervorgang mehrfach
    /// mit kurzer Wartezeit wiederholt.
    /// </summary>
    public static void ReplaceExecutable(
        string sourcePath,
        string targetPath,
        int maxAttempts = DefaultReplaceAttempts,
        TimeSpan? retryDelay = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            throw new UpdateException("Die heruntergeladene Update-Datei wurde nicht gefunden.");
        }

        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new ArgumentException("Es wurde kein Zielpfad angegeben.", nameof(targetPath));
        }

        if (maxAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAttempts), "Es muss mindestens ein Versuch erlaubt sein.");
        }

        TimeSpan delay = retryDelay ?? DefaultReplaceRetryDelay;
        Exception? lastError = null;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Copy(sourcePath, targetPath, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                if (attempt < maxAttempts)
                {
                    if (cancellationToken.WaitHandle.WaitOne(delay))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }
            }
        }

        throw new UpdateException(
            $"Die laufende Programmdatei konnte nicht ersetzt werden ({lastError?.Message ?? "unbekannter Fehler"}). " +
            "Bitte lade das Update bei Bedarf manuell von der Release-Seite herunter.");
    }

    internal static void StartTargetProcess(string targetExecutablePath)
    {
        string directory = Path.GetDirectoryName(targetExecutablePath) ?? string.Empty;
        var startInfo = new ProcessStartInfo
        {
            FileName = targetExecutablePath,
            WorkingDirectory = directory,
            UseShellExecute = true,
        };

        Process? process = Process.Start(startInfo);
        if (process is null)
        {
            throw new UpdateException("Das aktualisierte ShotDesk konnte nicht gestartet werden.");
        }

        process.Dispose();
    }
}
