using System.Globalization;
using System.IO;

namespace ShotDesk.App.Services;

/// <summary>
/// Kommandozeilenauftrag für den Update-Helfer. Der Helfer ist eine Kopie der
/// laufenden ShotDesk.exe im Temp-Ordner und wird mit
/// <c>--apply-update &lt;Modus&gt; &lt;Download&gt; &lt;Ziel-EXE&gt; &lt;PID&gt;</c> gestartet.
/// </summary>
public sealed record UpdateHelperCommand(
    UpdateInstallationKind Kind,
    string DownloadedFilePath,
    string TargetExecutablePath,
    int ProcessId)
{
    public const string Switch = "--apply-update";
    public const string InstalledMode = "installed";
    public const string PortableMode = "portable";
    public const int ArgumentCount = 5;

    /// <summary>Erzeugt ein Kommando; Pfade müssen absolut sein, die Prozess-ID positiv.</summary>
    public static UpdateHelperCommand Create(
        UpdateInstallationKind kind,
        string downloadedFilePath,
        string targetExecutablePath,
        int processId)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), "Unbekannte Installationsart.");
        }

        ValidateAbsolutePath(downloadedFilePath, nameof(downloadedFilePath));
        ValidateAbsolutePath(targetExecutablePath, nameof(targetExecutablePath));
        if (processId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(processId), "Die Prozess-ID muss positiv sein.");
        }

        return new UpdateHelperCommand(
            kind,
            Path.GetFullPath(downloadedFilePath),
            Path.GetFullPath(targetExecutablePath),
            processId);
    }

    /// <summary>Argumente, die dem Helferprozess übergeben werden (ohne Programmnamen).</summary>
    public IReadOnlyList<string> ToArguments()
    {
        return
        [
            Switch,
            ModeToText(Kind),
            DownloadedFilePath,
            TargetExecutablePath,
            ProcessId.ToString(CultureInfo.InvariantCulture),
        ];
    }

    /// <summary>Prüft, ob die Argumentliste überhaupt für den Update-Helfer gedacht ist.</summary>
    public static bool IsApplyUpdateSwitch(IReadOnlyList<string>? arguments)
    {
        return arguments is { Count: > 0 } &&
               string.Equals(arguments[0], Switch, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Parst die Argumente aus <see cref="System.Windows.StartupEventArgs.Args"/>.
    /// Bei ungültiger Anzahl, Richtung oder Werten liefert die Methode <c>false</c>.
    /// </summary>
    public static bool TryParse(IReadOnlyList<string>? arguments, out UpdateHelperCommand? command)
    {
        command = null;
        if (arguments is null || arguments.Count != ArgumentCount)
        {
            return false;
        }

        if (!string.Equals(arguments[0], Switch, StringComparison.OrdinalIgnoreCase) ||
            !TryParseMode(arguments[1], out UpdateInstallationKind kind) ||
            !IsAbsolutePath(arguments[2]) ||
            !IsAbsolutePath(arguments[3]))
        {
            return false;
        }

        if (!int.TryParse(arguments[4], NumberStyles.None, CultureInfo.InvariantCulture, out int processId) ||
            processId <= 0)
        {
            return false;
        }

        command = new UpdateHelperCommand(
            kind,
            Path.GetFullPath(arguments[2]),
            Path.GetFullPath(arguments[3]),
            processId);
        return true;
    }

    private static string ModeToText(UpdateInstallationKind kind)
    {
        return kind switch
        {
            UpdateInstallationKind.Installed => InstalledMode,
            UpdateInstallationKind.Portable => PortableMode,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), "Unbekannte Installationsart."),
        };
    }

    private static bool TryParseMode(string text, out UpdateInstallationKind kind)
    {
        if (string.Equals(text, InstalledMode, StringComparison.OrdinalIgnoreCase))
        {
            kind = UpdateInstallationKind.Installed;
            return true;
        }

        if (string.Equals(text, PortableMode, StringComparison.OrdinalIgnoreCase))
        {
            kind = UpdateInstallationKind.Portable;
            return true;
        }

        kind = default;
        return false;
    }

    private static void ValidateAbsolutePath(string path, string parameterName)
    {
        if (!IsAbsolutePath(path))
        {
            throw new ArgumentException("Der Pfad muss absolut und nicht leer sein.", parameterName);
        }
    }

    private static bool IsAbsolutePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Path.IsPathFullyQualified(path);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
