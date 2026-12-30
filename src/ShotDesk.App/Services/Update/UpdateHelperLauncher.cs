using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using ShotDesk.Core;

namespace ShotDesk.App.Services;

/// <summary>
/// Bereitet den Update-Helfer vor und startet ihn. Der Helfer ist eine Kopie der
/// laufenden ShotDesk.exe in einem eigenen Temp-Ordner, damit die installierte
/// bzw. portable EXE während des Updates nicht gesperrt bleibt.
/// </summary>
public static class UpdateHelperLauncher
{
    public const string HelperDirectoryName = "helper";
    public const string DownloadDirectoryName = "download";

    /// <summary>Alter, ab dem liegen gebliebene Update-Ordner beim Programmstart entfernt werden.</summary>
    public static readonly TimeSpan DefaultCleanupAge = TimeSpan.FromHours(24);

    /// <summary>Basisordner aller Update-Arbeitsordner (<c>%TEMP%\ShotDesk\Update</c>).</summary>
    public static string GetUpdateRootDirectory(string? tempRoot = null)
    {
        string root = string.IsNullOrWhiteSpace(tempRoot) ? Path.GetTempPath() : tempRoot;
        return Path.Combine(Path.GetFullPath(root), "ShotDesk", "Update");
    }

    /// <summary>Legt einen eindeutigen Arbeitsordner unter <c>%TEMP%\ShotDesk\Update\</c> an.</summary>
    public static string CreateWorkDirectory(SoftwareVersion version)
    {
        return CreateWorkDirectory(version, Path.GetTempPath());
    }

    internal static string CreateWorkDirectory(SoftwareVersion version, string tempRoot)
    {
        if (string.IsNullOrWhiteSpace(tempRoot))
        {
            throw new ArgumentException("Es wurde kein Temp-Ordner angegeben.", nameof(tempRoot));
        }

        string path = Path.Combine(GetUpdateRootDirectory(tempRoot), $"{version}-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new UpdateException($"Der Update-Ordner konnte nicht angelegt werden: {ex.Message}", ex);
        }

        return path;
    }

    /// <summary>
    /// Entfernt liegen gebliebene Update-Arbeitsordner (älter als <paramref name="minimumAge"/>).
    /// Der Helfer kann sich nicht selbst löschen; deshalb räumt der nächste reguläre
    /// Programmstart auf. Fehler beim Löschen einzelner Ordner werden bewusst ignoriert.
    /// </summary>
    /// <returns>Anzahl der entfernten Arbeitsordner.</returns>
    public static int CleanupOldWorkDirectories(TimeSpan? minimumAge = null, string? tempRoot = null)
    {
        TimeSpan age = minimumAge ?? DefaultCleanupAge;
        if (age < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumAge), "Das Mindestalter darf nicht negativ sein.");
        }

        string root = GetUpdateRootDirectory(tempRoot);
        int removed = 0;
        try
        {
            if (!Directory.Exists(root))
            {
                return 0;
            }

            DateTime cutoffUtc = DateTime.UtcNow - age;
            foreach (string directory in Directory.EnumerateDirectories(root))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(directory) > cutoffUtc)
                    {
                        continue;
                    }

                    Directory.Delete(directory, recursive: true);
                    removed++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Noch gesperrte oder in Benutzung befindliche Ordner bleiben für den nächsten Start liegen.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Das Aufräumen ist nur eine Gefälligkeit und darf den Programmstart nie stören.
        }

        return removed;
    }

    /// <summary>Unterordner eines Arbeitsordners, in den das Release-Asset geladen wird.</summary>
    public static string GetDownloadDirectory(string workDirectory)
    {
        return Path.Combine(workDirectory, DownloadDirectoryName);
    }

    /// <summary>Kopiert die laufende EXE als Helfer in den Arbeitsordner und liefert deren Pfad.</summary>
    public static string PrepareHelperExecutable(string workDirectory, string currentExecutablePath)
    {
        if (string.IsNullOrWhiteSpace(workDirectory))
        {
            throw new ArgumentException("Es wurde kein Arbeitsordner angegeben.", nameof(workDirectory));
        }

        if (string.IsNullOrWhiteSpace(currentExecutablePath))
        {
            throw new ArgumentException("Es wurde kein Pfad der laufenden Programmdatei angegeben.", nameof(currentExecutablePath));
        }

        string fileName = Path.GetFileName(currentExecutablePath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new UpdateException("Der Pfad der laufenden Programmdatei ist ungültig.");
        }

        string helperDirectory = Path.Combine(workDirectory, HelperDirectoryName);
        string helperPath = Path.Combine(helperDirectory, fileName);
        try
        {
            Directory.CreateDirectory(helperDirectory);
            File.Copy(currentExecutablePath, helperPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new UpdateException($"Der Update-Helfer konnte nicht vorbereitet werden: {ex.Message}", ex);
        }

        return helperPath;
    }

    /// <summary>Baut die Startinformationen für den Helfer; die Argumente werden einzeln übergeben.</summary>
    public static ProcessStartInfo CreateHelperStartInfo(string helperExecutablePath, UpdateHelperCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(helperExecutablePath))
        {
            throw new ArgumentException("Es wurde kein Pfad für den Update-Helfer angegeben.", nameof(helperExecutablePath));
        }

        string fullHelperPath = Path.GetFullPath(helperExecutablePath);
        var startInfo = new ProcessStartInfo
        {
            FileName = fullHelperPath,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(fullHelperPath) ?? string.Empty,
        };

        foreach (string argument in command.ToArguments())
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    /// <summary>Startet den Helferprozess; der Aufrufer beendet danach die laufende Anwendung.</summary>
    public static void LaunchHelper(string helperExecutablePath, UpdateHelperCommand command)
    {
        ProcessStartInfo startInfo = CreateHelperStartInfo(helperExecutablePath, command);
        try
        {
            Process? process = Process.Start(startInfo);
            if (process is null)
            {
                throw new UpdateException("Der Update-Helfer konnte nicht gestartet werden.");
            }

            process.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            throw new UpdateException($"Der Update-Helfer konnte nicht gestartet werden ({ex.Message}).", ex);
        }
    }
}
