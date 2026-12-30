using ShotDesk.Core;

namespace ShotDesk.App.Services;

/// <summary>
/// Abstraktion des Update-Dienstes, damit Oberflächentests ohne Netzwerk gegen
/// eine Attrappe laufen können. Produktiv wird <see cref="UpdateService"/> verwendet.
/// </summary>
public interface IUpdateService
{
    /// <summary>Ruft das neueste Release ab und vergleicht es mit <paramref name="currentVersion"/>.</summary>
    Task<UpdateCheckResult> CheckForUpdatesAsync(SoftwareVersion currentVersion, CancellationToken cancellationToken = default);

    /// <summary>Lädt ein Asset herunter, prüft Größe und SHA-256 und liefert die fertige Datei.</summary>
    Task<UpdateDownloadResult> DownloadAsync(
        UpdateAsset asset,
        string destinationDirectory,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
