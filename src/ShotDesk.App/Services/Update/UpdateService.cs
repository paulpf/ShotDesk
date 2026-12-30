using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using ShotDesk.Core;

namespace ShotDesk.App.Services;

/// <summary>
/// Prüft GitHub-Releases auf eine neuere ShotDesk-Version und lädt das passende
/// Asset mit Größen- und SHA-256-Prüfung herunter. Alle Zeitlimits werden pro
/// Aufruf gesetzt, damit ein großer Download nicht am pauschalen Timeout des
/// <see cref="HttpClient"/> scheitert. Für Tests kann ein eigener Client bzw.
/// <see cref="HttpMessageHandler"/> übergeben werden.
/// </summary>
public sealed class UpdateService : IUpdateService, IDisposable
{
    public const string DefaultRepository = "paulpf/ShotDesk";
    public const long MaxDownloadBytes = 300L * 1024 * 1024;

    public static readonly TimeSpan DefaultCheckTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan DefaultDownloadTimeout = TimeSpan.FromMinutes(10);

    public const string ApiAcceptHeader = "application/vnd.github+json";
    public const string ApiVersionHeader = "2022-11-28";

    private const int BufferSize = 81920;

    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;
    private readonly Uri _latestReleaseUri;
    private readonly string _repository;
    private readonly string _userAgent;
    private readonly TimeSpan _checkTimeout;
    private readonly TimeSpan _downloadTimeout;
    private readonly long _maxDownloadBytes;

    public UpdateService(HttpClient httpClient, string repository = DefaultRepository)
        : this(httpClient, repository, DefaultCheckTimeout, DefaultDownloadTimeout, MaxDownloadBytes, ownsClient: false)
    {
    }

    /// <summary>Interner Konstruktor mit frei wählbaren Grenzwerten (für Tests und <see cref="CreateDefault"/>).</summary>
    internal UpdateService(
        HttpClient httpClient,
        string repository,
        TimeSpan checkTimeout,
        TimeSpan downloadTimeout,
        long maxDownloadBytes = MaxDownloadBytes,
        bool ownsClient = false)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        if (string.IsNullOrWhiteSpace(repository))
        {
            throw new ArgumentException("Es wurde kein Repository angegeben.", nameof(repository));
        }

        if (checkTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(checkTimeout), "Das Zeitlimit muss positiv sein.");
        }

        if (downloadTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(downloadTimeout), "Das Zeitlimit muss positiv sein.");
        }

        if (maxDownloadBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDownloadBytes), "Die Größenbegrenzung muss positiv sein.");
        }

        _repository = repository.Trim();
        _checkTimeout = checkTimeout;
        _downloadTimeout = downloadTimeout;
        _maxDownloadBytes = maxDownloadBytes;
        _ownsClient = ownsClient;
        _userAgent = $"ShotDesk-Updater/{GetCurrentVersion()}";
        _latestReleaseUri = new Uri($"https://api.github.com/repos/{_repository}/releases/latest");
        _httpClient = httpClient;

        // Die Zeitlimits setzt UpdateService pro Anfrage über CancellationTokenSource.
        // Ein bereits verwendeter Client lässt das Ändern des Timeouts nicht mehr zu;
        // dann gilt sein eigenes Timeout als Obergrenze.
        try
        {
            httpClient.Timeout = Timeout.InfiniteTimeSpan;
        }
        catch (InvalidOperationException)
        {
        }
    }

    /// <summary>Erzeugt einen Dienst mit eigenem <see cref="HttpClient"/> für den Produktiveinsatz.</summary>
    public static UpdateService CreateDefault()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };

        var client = new HttpClient(handler);
        return new UpdateService(
            client,
            DefaultRepository,
            DefaultCheckTimeout,
            DefaultDownloadTimeout,
            MaxDownloadBytes,
            ownsClient: true);
    }

    /// <summary>
    /// Ermittelt die Version der laufenden Anwendung aus der Informationsversion
    /// (Build-Metadaten hinter <c>+</c> werden ignoriert) mit Rückfall auf die
    /// Assembly-Version.
    /// </summary>
    public static SoftwareVersion GetCurrentVersion()
    {
        Assembly assembly = typeof(UpdateService).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (SoftwareVersion.TryParse(informational, out SoftwareVersion version))
        {
            return version;
        }

        Version? assemblyVersion = assembly.GetName().Version;
        if (assemblyVersion is not null)
        {
            return new SoftwareVersion(
                Math.Max(0, assemblyVersion.Major),
                Math.Max(0, assemblyVersion.Minor),
                Math.Max(0, assemblyVersion.Build));
        }

        return new SoftwareVersion(0, 0, 0);
    }

    /// <summary>
    /// Ruft das neueste Release ab und vergleicht es mit <paramref name="currentVersion"/>.
    /// Ist kein neueres Release vorhanden, bleibt <see cref="UpdateCheckResult.Release"/> leer.
    /// </summary>
    /// <exception cref="UpdateException">Netzwerk-, Protokoll- oder Formatfehler mit deutscher Meldung.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> wurde abgebrochen.</exception>
    public async Task<UpdateCheckResult> CheckForUpdatesAsync(
        SoftwareVersion currentVersion,
        CancellationToken cancellationToken = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_checkTimeout);
        using HttpRequestMessage request = CreateApiRequest(_latestReleaseUri);

        try
        {
            using HttpResponseMessage response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw CreateStatusException(response.StatusCode, "Die Update-Prüfung ist fehlgeschlagen");
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using JsonDocument document = await JsonDocument
                .ParseAsync(stream, cancellationToken: timeoutCts.Token)
                .ConfigureAwait(false);

            UpdateRelease release = ParseRelease(document.RootElement, _repository);
            return release.Version > currentVersion
                ? new UpdateCheckResult(currentVersion, release.Version, release)
                : new UpdateCheckResult(currentVersion, release.Version, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException(
                "Die Update-Prüfung hat zu lange gedauert. Bitte prüfe deine Internetverbindung und versuche es erneut.");
        }
        catch (HttpRequestException ex)
        {
            throw new UpdateException(
                "Die Update-Prüfung ist fehlgeschlagen. Bitte prüfe deine Internetverbindung und versuche es erneut.",
                ex);
        }
        catch (IOException ex)
        {
            throw new UpdateException("Die Update-Antwort von GitHub konnte nicht gelesen werden.", ex);
        }
        catch (JsonException ex)
        {
            throw new UpdateException("Die Update-Antwort von GitHub konnte nicht gelesen werden.", ex);
        }
    }

    /// <summary>
    /// Lädt das angegebene Asset nach <paramref name="destinationDirectory"/>, berechnet
    /// dabei die SHA-256-Prüfsumme und prüft Größe sowie Prüfsumme. Bei jedem Fehler
    /// oder Abbruch wird die unvollständige Datei entfernt.
    /// </summary>
    /// <exception cref="UpdateException">Ungültige Parameter, Netzwerk-, Größen- oder Prüfsummenfehler.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> wurde abgebrochen.</exception>
    public async Task<UpdateDownloadResult> DownloadAsync(
        UpdateAsset asset,
        string destinationDirectory,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (string.IsNullOrWhiteSpace(destinationDirectory))
        {
            throw new ArgumentException("Es wurde kein Zielordner angegeben.", nameof(destinationDirectory));
        }

        if (asset.DownloadUri is null || asset.DownloadUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new UpdateException(
                "Das Update wird aus Sicherheitsgründen nur über eine verschlüsselte HTTPS-Verbindung heruntergeladen.");
        }

        if (!UpdateChecksum.TryNormalizeSha256(asset.Sha256, out string expectedSha256))
        {
            throw new UpdateException(
                "Für dieses Update ist keine gültige Prüfsumme verfügbar. Der Download wurde aus Sicherheitsgründen abgebrochen.");
        }

        if (asset.SizeBytes > _maxDownloadBytes)
        {
            throw new UpdateException("Das Update ist größer als zulässig und wird nicht heruntergeladen.");
        }

        string fileName = Path.GetFileName(asset.Name);
        if (string.IsNullOrWhiteSpace(fileName) ||
            !string.Equals(fileName, asset.Name, StringComparison.Ordinal) ||
            fileName is "." or "..")
        {
            throw new UpdateException("Der Dateiname des Updates ist ungültig.");
        }

        string finalPath = Path.Combine(Path.GetFullPath(destinationDirectory), fileName);
        string partialPath = finalPath + ".partial";

        try
        {
            Directory.CreateDirectory(destinationDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new UpdateException($"Der Downloadordner konnte nicht angelegt werden: {ex.Message}", ex);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_downloadTimeout);

        bool moved = false;
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, asset.DownloadUri);
            request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
            request.Headers.TryAddWithoutValidation("Accept", "application/octet-stream");

            using HttpResponseMessage response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw CreateStatusException(response.StatusCode, "Der Download ist fehlgeschlagen");
            }

            long? contentLength = response.Content.Headers.ContentLength;
            if (contentLength is > 0 && contentLength.Value > _maxDownloadBytes)
            {
                throw new UpdateException("Das Update ist größer als zulässig und wird nicht heruntergeladen.");
            }

            long progressTotal = asset.SizeBytes > 0 ? asset.SizeBytes : contentLength ?? 0;

            await using Stream input = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long received = 0;
            byte[] buffer = new byte[BufferSize];

            try
            {
                await using (var output = new FileStream(
                    partialPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    BufferSize,
                    useAsync: true))
                {
                    while (true)
                    {
                        int read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), timeoutCts.Token).ConfigureAwait(false);
                        if (read == 0)
                        {
                            break;
                        }

                        received += read;
                        if (received > _maxDownloadBytes || (asset.SizeBytes > 0 && received > asset.SizeBytes))
                        {
                            throw new UpdateException("Der Download ist größer als erwartet und wurde abgebrochen.");
                        }

                        hash.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), timeoutCts.Token).ConfigureAwait(false);
                        progress?.Report(new UpdateDownloadProgress(received, progressTotal));
                    }

                    await output.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
                }
            }
            catch (IOException ex)
            {
                throw new UpdateException($"Das Update konnte nicht gespeichert werden: {ex.Message}", ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new UpdateException($"Das Update konnte nicht gespeichert werden: {ex.Message}", ex);
            }

            if (received == 0)
            {
                throw new UpdateException("Die heruntergeladene Update-Datei ist leer.");
            }

            if (asset.SizeBytes > 0 && received != asset.SizeBytes)
            {
                throw new UpdateException("Der Download ist unvollständig oder weicht von der erwarteten Größe ab.");
            }

            string actualSha256 = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (!string.Equals(actualSha256, expectedSha256, StringComparison.Ordinal))
            {
                throw new UpdateException(
                    "Die Prüfsumme des heruntergeladenen Updates stimmt nicht überein. Der Download wurde verworfen.");
            }

            File.Move(partialPath, finalPath, overwrite: true);
            moved = true;
            return new UpdateDownloadResult(finalPath, received, actualSha256);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException(
                "Der Download hat zu lange gedauert. Bitte prüfe deine Internetverbindung und versuche es erneut.");
        }
        catch (HttpRequestException ex)
        {
            throw new UpdateException(
                "Der Download ist fehlgeschlagen. Bitte prüfe deine Internetverbindung und versuche es erneut.",
                ex);
        }
        catch (IOException ex)
        {
            throw new UpdateException($"Das Update konnte nicht gespeichert werden: {ex.Message}", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new UpdateException($"Das Update konnte nicht gespeichert werden: {ex.Message}", ex);
        }
        finally
        {
            if (!moved)
            {
                TryDeleteFile(partialPath);
            }
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    private HttpRequestMessage CreateApiRequest(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("Accept", ApiAcceptHeader);
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", ApiVersionHeader);
        return request;
    }

    private static UpdateRelease ParseRelease(JsonElement root, string repository)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new UpdateException("Die Update-Antwort von GitHub hat ein unerwartetes Format.");
        }

        string? tagName = GetOptionalString(root, "tag_name");
        if (string.IsNullOrWhiteSpace(tagName))
        {
            throw new UpdateException("Die Update-Antwort von GitHub enthält keine Versionsbezeichnung.");
        }

        if (!SoftwareVersion.TryParse(tagName, out SoftwareVersion version))
        {
            throw new UpdateException($"Das neueste Release hat eine unerwartete Versionsbezeichnung („{tagName}“).");
        }

        string title = GetOptionalString(root, "name") ?? tagName;
        string releaseNotes = GetOptionalString(root, "body") ?? string.Empty;
        string? htmlUrl = GetOptionalString(root, "html_url");
        Uri releasePageUri = Uri.TryCreate(htmlUrl, UriKind.Absolute, out Uri? parsedPage) &&
                             parsedPage.Scheme == Uri.UriSchemeHttps
            ? parsedPage
            : new Uri($"https://github.com/{repository}/releases");

        var assets = new List<UpdateAsset>();
        if (root.TryGetProperty("assets", out JsonElement assetsElement) &&
            assetsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement assetElement in assetsElement.EnumerateArray())
            {
                if (assetElement.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string? name = GetOptionalString(assetElement, "name");
                string? url = GetOptionalString(assetElement, "browser_download_url");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? downloadUri) ||
                    (downloadUri.Scheme != Uri.UriSchemeHttps && downloadUri.Scheme != Uri.UriSchemeHttp))
                {
                    continue;
                }

                long size = 0;
                if (assetElement.TryGetProperty("size", out JsonElement sizeElement) &&
                    sizeElement.ValueKind == JsonValueKind.Number &&
                    sizeElement.TryGetInt64(out long parsedSize) &&
                    parsedSize >= 0)
                {
                    size = parsedSize;
                }

                // Bevorzugt die von GitHub berechnete Prüfsumme; fehlt sie, gilt die
                // Hash-Tabelle in den Release-Notizen als Rückfallebene.
                string? digest = GetOptionalString(assetElement, "digest");
                string? sha256 = UpdateChecksum.ExtractFromDigest(digest)
                    ?? UpdateChecksum.ExtractFromReleaseNotes(releaseNotes, name);
                assets.Add(new UpdateAsset(name, downloadUri, size, sha256));
            }
        }

        return new UpdateRelease(version, tagName, title, releaseNotes, releasePageUri, assets);
    }

    private static string? GetOptionalString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static UpdateException CreateStatusException(HttpStatusCode statusCode, string description)
    {
        string message = statusCode switch
        {
            HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests =>
                $"{description}: GitHub hat die Anfrage wegen zu vieler Zugriffe vorübergehend begrenzt " +
                $"(Status {(int)statusCode}). Bitte versuche es später erneut.",
            HttpStatusCode.NotFound =>
                $"{description}: GitHub meldet „nicht gefunden“ (Status 404).",
            _ => $"{description} (GitHub antwortet mit Status {(int)statusCode}).",
        };

        return new UpdateException(message);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Die ursprüngliche Fehlermeldung darf nicht von der Bereinigung verdeckt werden.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
