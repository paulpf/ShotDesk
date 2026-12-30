using System.IO;

namespace ShotDesk.App.Services;

/// <summary>
/// Beschreibt die laufende Kopie von ShotDesk: installiert über den Inno-Setup-Installer
/// (im Programmordner liegt <c>unins000.exe</c>) oder portabel (direkte EXE).
/// </summary>
public sealed record UpdateInstallation(UpdateInstallationKind Kind, string ExecutablePath, string InstallDirectory)
{
    public const string UninstallerFileName = "unins000.exe";

    public bool IsInstalled => Kind == UpdateInstallationKind.Installed;

    /// <summary>
    /// Ermittelt Installationsart und Pfade. Ohne Argument wird die laufende
    /// Programmdatei (<see cref="Environment.ProcessPath"/>) verwendet.
    /// </summary>
    public static UpdateInstallation Detect(string? executablePath = null)
    {
        string? path = executablePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            path = Environment.ProcessPath;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            throw new UpdateException("Der Pfad der laufenden Programmdatei konnte nicht ermittelt werden.");
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new UpdateException("Der Pfad der laufenden Programmdatei ist ungültig.", ex);
        }

        string directory = Path.GetDirectoryName(fullPath) ?? string.Empty;
        bool installed = directory.Length > 0 && File.Exists(Path.Combine(directory, UninstallerFileName));
        return new UpdateInstallation(
            installed ? UpdateInstallationKind.Installed : UpdateInstallationKind.Portable,
            fullPath,
            directory);
    }
}
