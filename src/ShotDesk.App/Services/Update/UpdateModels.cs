using ShotDesk.Core;

namespace ShotDesk.App.Services;

/// <summary>Installationsart der laufenden Kopie; bestimmt das passende Release-Asset.</summary>
public enum UpdateInstallationKind
{
    Portable,
    Installed,
}

/// <summary>Ein herunterladbares Release-Asset samt erwarteter Größe und Prüfsumme.</summary>
/// <param name="Name">Dateiname im Release, z. B. <c>ShotDesk.exe</c>.</param>
/// <param name="DownloadUri">Download-Adresse aus der GitHub-API.</param>
/// <param name="SizeBytes">Erwartete Größe in Bytes; <c>0</c>, wenn unbekannt.</param>
/// <param name="Sha256">Erwartete SHA-256-Prüfsumme (64 Hex-Zeichen, kleingeschrieben) oder <c>null</c>.</param>
public sealed record UpdateAsset(string Name, Uri DownloadUri, long SizeBytes, string? Sha256);

/// <summary>Ein GitHub-Release mit den für das Update relevanten Angaben.</summary>
public sealed record UpdateRelease(
    SoftwareVersion Version,
    string TagName,
    string Title,
    string ReleaseNotes,
    Uri ReleasePageUri,
    IReadOnlyList<UpdateAsset> Assets)
{
    public const string PortableAssetName = "ShotDesk.exe";
    public const string InstallerAssetPrefix = "ShotDesk-Setup-";

    /// <summary>Dateiname des Installers für diese Version, z. B. <c>ShotDesk-Setup-0.4.0.exe</c>.</summary>
    public string ExpectedInstallerName => $"{InstallerAssetPrefix}{Version}.exe";

    /// <summary>Sucht ein Asset anhand seines Dateinamens (ohne Beachtung der Groß-/Kleinschreibung).</summary>
    public UpdateAsset? FindAsset(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        foreach (UpdateAsset asset in Assets)
        {
            if (string.Equals(asset.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return asset;
            }
        }

        return null;
    }

    /// <summary>Wählt das Asset passend zur Installationsart: Installer oder portable EXE.</summary>
    public UpdateAsset? GetAsset(UpdateInstallationKind kind)
    {
        return kind == UpdateInstallationKind.Installed
            ? FindAsset(ExpectedInstallerName)
            : FindAsset(PortableAssetName);
    }
}

/// <summary>Ergebnis einer Update-Prüfung. <see cref="Release"/> ist nur gesetzt, wenn ein neueres Release vorliegt.</summary>
public sealed record UpdateCheckResult(SoftwareVersion CurrentVersion, SoftwareVersion LatestVersion, UpdateRelease? Release)
{
    public bool IsUpdateAvailable => Release is not null;
}

/// <summary>Fortschritt eines laufenden Downloads. <see cref="TotalBytes"/> ist <c>0</c>, wenn die Gesamtgröße unbekannt ist.</summary>
public sealed record UpdateDownloadProgress(long BytesReceived, long TotalBytes)
{
    public double? Fraction => TotalBytes > 0
        ? Math.Clamp((double)BytesReceived / TotalBytes, 0d, 1d)
        : null;
}

/// <summary>Ergebnis eines erfolgreich heruntergeladenen und geprüften Updates.</summary>
public sealed record UpdateDownloadResult(string FilePath, long SizeBytes, string Sha256);
