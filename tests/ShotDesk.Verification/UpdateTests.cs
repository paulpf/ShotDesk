using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>
/// Tests rund um die Update-Funktion: Versionsvergleich, Prüfsummen, Abruf der
/// GitHub-Releases und Download. Alle Netzwerkfälle laufen gegen Attrappen, damit
/// die Verifikation nie auf das Internet angewiesen ist.
/// </summary>
internal static class UpdateTests
{
    private static readonly string InstallerSha = new('a', 64);
    private static readonly string PortableSha = new('b', 64);

    public static void SoftwareVersion_ParsesAndCompares()
    {
        Check.Equal(new SoftwareVersion(0, 4, 0), SoftwareVersion.Parse("0.4.0"), "Einfache Version muss geparst werden.");
        Check.Equal(new SoftwareVersion(0, 4, 0), SoftwareVersion.Parse("v0.4.0"), "Führendes v muss akzeptiert werden.");
        Check.Equal(new SoftwareVersion(0, 4, 0), SoftwareVersion.Parse("  V0.4.0  "), "Leerraum und großes V müssen akzeptiert werden.");
        Check.Equal(new SoftwareVersion(0, 4, 0), SoftwareVersion.Parse("0.4.0+59b50ec"), "Build-Metadaten müssen ignoriert werden.");
        Check.Equal(new SoftwareVersion(0, 4, 0), SoftwareVersion.Parse("0.4.0-rc.1"), "Vorab-Kennung muss ignoriert werden.");
        Check.Equal(new SoftwareVersion(0, 4, 0), SoftwareVersion.Parse("0.4.0-rc.1+build.7"), "Vorab- und Build-Kennung müssen ignoriert werden.");
        Check.Equal(new SoftwareVersion(10, 20, 30), SoftwareVersion.Parse("10.20.30"), "Mehrstellige Teile müssen geparst werden.");
        Check.Equal(new SoftwareVersion(1, 0, 0), SoftwareVersion.Parse("v1.0.0"), "Einstellige Teile müssen geparst werden.");
        Check.Equal("0.4.0", new SoftwareVersion(0, 4, 0).ToString(), "ToString muss die Normalform liefern.");

        string?[] invalid =
        [
            null, "", "   ", "v", "1", "1.2", "1.2.3.4", "1.2.x", "a1.2.3", "1.2.-3",
            "1.2.3 foo", "1. 2.3", "1..2", "1.2.", "99999999999.0.0", "-1.2.3", "+1.2.3",
        ];

        foreach (string? candidate in invalid)
        {
            Check.False(SoftwareVersion.TryParse(candidate, out _), $"„{candidate}“ darf keine gültige Version sein.");
        }

        Check.Throws<FormatException>(() => SoftwareVersion.Parse("ungültig"), "Parse muss bei ungültiger Eingabe fehlschlagen.");

        var older = new SoftwareVersion(0, 3, 0);
        var newer = new SoftwareVersion(0, 4, 0);
        var newerMinor = new SoftwareVersion(0, 10, 0);
        var same = new SoftwareVersion(0, 4, 0);
        Check.True(older < newer, "0.3.0 muss kleiner als 0.4.0 sein.");
        Check.True(newer > older, "0.4.0 muss größer als 0.3.0 sein.");
        Check.True(newer < newerMinor, "Versionen müssen numerisch statt lexikografisch verglichen werden.");
        Check.True(newer <= same, "Gleiche Versionen müssen <= sein.");
        Check.True(newer >= same, "Gleiche Versionen müssen >= sein.");
        Check.Equal(0, newer.CompareTo(new SoftwareVersion(0, 4, 0)), "Gleiche Versionen müssen gleich verglichen werden.");
        Check.True(new SoftwareVersion(1, 0, 0) > new SoftwareVersion(0, 99, 99), "Major muss Vorrang vor Minor und Patch haben.");
        Check.True(new SoftwareVersion(0, 4, 1) > new SoftwareVersion(0, 4, 0), "Patch muss den Ausschlag geben.");
        Check.Equal(older, SoftwareVersion.Parse("0.3.0+meta"), "Vergleich muss ohne Build-Metadaten erfolgen.");
    }

    public static void UpdateChecksum_ExtractsDigestAndReleaseNotes()
    {
        string hash = new('a', 64);
        Check.True(UpdateChecksum.IsValidSha256(hash), "64 Hex-Zeichen müssen als SHA-256 gelten.");
        Check.False(UpdateChecksum.IsValidSha256(hash[..63]), "63 Hex-Zeichen dürfen nicht gültig sein.");
        Check.False(UpdateChecksum.IsValidSha256(hash + "a"), "65 Hex-Zeichen dürfen nicht gültig sein.");
        Check.False(UpdateChecksum.IsValidSha256(new string('g', 64)), "Nicht-Hex-Zeichen dürfen nicht gültig sein.");
        Check.False(UpdateChecksum.IsValidSha256(null), "Fehlende Prüfsumme ist ungültig.");

        Check.Equal(hash, UpdateChecksum.ExtractFromDigest("sha256:" + new string('A', 64)), "Digest muss kleingeschrieben werden.");
        Check.Equal(hash, UpdateChecksum.ExtractFromDigest("  SHA256:" + hash + "  "), "Verfahren und Leerraum müssen toleriert werden.");
        Check.True(UpdateChecksum.ExtractFromDigest("sha512:" + hash) is null, "Andere Verfahren dürfen nicht akzeptiert werden.");
        Check.True(UpdateChecksum.ExtractFromDigest("sha256:abc") is null, "Zu kurze Digests dürfen nicht akzeptiert werden.");
        Check.True(UpdateChecksum.ExtractFromDigest(null) is null, "Fehlender Digest muss null liefern.");
        Check.True(UpdateChecksum.ExtractFromDigest("") is null, "Leerer Digest muss null liefern.");

        string installerHash = new string('b', 64).ToUpperInvariant();
        string portableHash = new string('c', 64).ToUpperInvariant();
        string notes =
            "## Downloads\n\n" +
            "| Datei | Größe | SHA-256 |\n" +
            "| --- | --- | --- |\n" +
            $"| `ShotDesk-Setup-0.4.0.exe` | 60,0 MB | `{installerHash}` |\n" +
            $"| `ShotDesk.exe` | 65,0 MB | `{portableHash}` |\n";

        Check.Equal(new string('b', 64), UpdateChecksum.ExtractFromReleaseNotes(notes, "ShotDesk-Setup-0.4.0.exe"),
            "Prüfsumme des Installers muss aus der Tabellenzeile gelesen werden.");
        Check.Equal(new string('c', 64), UpdateChecksum.ExtractFromReleaseNotes(notes, "shotdesk.exe"),
            "Asset-Name muss ohne Beachtung der Groß-/Kleinschreibung gefunden werden.");
        Check.True(UpdateChecksum.ExtractFromReleaseNotes(notes, "anderes.exe") is null, "Unbekanntes Asset darf keine Prüfsumme liefern.");
        Check.True(UpdateChecksum.ExtractFromReleaseNotes(null, "ShotDesk.exe") is null, "Fehlende Release-Notizen müssen null liefern.");
        Check.True(UpdateChecksum.ExtractFromReleaseNotes(notes, null) is null, "Fehlender Asset-Name muss null liefern.");

        string tooShort = "| `ShotDesk.exe` | " + new string('d', 63) + " |";
        string tooLong = "| `ShotDesk.exe` | " + new string('d', 65) + " |";
        string otherLine = "| `Andere.exe` | " + new string('d', 64) + " |";
        Check.True(UpdateChecksum.ExtractFromReleaseNotes(tooShort, "ShotDesk.exe") is null, "63 Hex-Zeichen in der Zeile dürfen nicht akzeptiert werden.");
        Check.True(UpdateChecksum.ExtractFromReleaseNotes(tooLong, "ShotDesk.exe") is null, "65 Hex-Zeichen in der Zeile dürfen nicht akzeptiert werden.");
        Check.True(UpdateChecksum.ExtractFromReleaseNotes(otherLine, "ShotDesk.exe") is null, "Prüfsumme einer anderen Zeile darf nicht verwendet werden.");
    }

    public static void UpdateService_ReportsCurrentAssemblyVersion()
    {
        Assembly assembly = typeof(UpdateService).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        SoftwareVersion expected = SoftwareVersion.Parse(informational);
        Check.Equal(expected, UpdateService.GetCurrentVersion(),
            "Aktuelle Version muss aus der Informationsversion ohne Build-Metadaten stammen.");
        Check.True(UpdateService.GetCurrentVersion() >= new SoftwareVersion(0, 1, 0), "Version muss plausibel sein.");
    }

    public static void UpdateService_ChecksReleaseAndSelectsAsset()
    {
        RunAsync(async () =>
        {
            string notes =
                "## Änderungen\n\n" +
                "| Datei | Größe | SHA-256 |\n" +
                "| --- | --- | --- |\n" +
                $"| `ShotDesk.exe` | 65,0 MB | `{PortableSha.ToUpperInvariant()}` |\n";

            string json = BuildReleaseJson(
                tagName: "v0.4.0",
                title: "ShotDesk v0.4.0",
                body: notes,
                htmlUrl: "https://github.com/paulpf/ShotDesk/releases/tag/v0.4.0",
                installerDigest: "sha256:" + InstallerSha.ToUpperInvariant(),
                portableDigestProperty: null,
                installerSize: 123456,
                portableSize: 654321);

            var handler = new StubHttpMessageHandler(_ => JsonResponse(json));
            using var client = new HttpClient(handler);
            using var service = new UpdateService(client);

            UpdateCheckResult result = await service.CheckForUpdatesAsync(new SoftwareVersion(0, 3, 0));
            Check.True(result.IsUpdateAvailable, "Neueres Release muss als Update erkannt werden.");
            Check.Equal(new SoftwareVersion(0, 3, 0), result.CurrentVersion, "Aktuelle Version muss übernommen werden.");
            Check.Equal(new SoftwareVersion(0, 4, 0), result.LatestVersion, "Neueste Version muss aus dem Tag stammen.");

            UpdateRelease release = result.Release
                ?? throw new VerificationException("Bei verfügbarem Update muss das Release enthalten sein.");
            Check.Equal("v0.4.0", release.TagName, "Tag-Name muss erhalten bleiben.");
            Check.Equal("ShotDesk v0.4.0", release.Title, "Titel muss aus dem Release stammen.");
            Check.Equal(notes, release.ReleaseNotes, "Release-Notizen müssen vollständig erhalten bleiben.");
            Check.Equal("https://github.com/paulpf/ShotDesk/releases/tag/v0.4.0", release.ReleasePageUri.ToString(),
                "Release-Seite muss aus html_url stammen.");
            Check.Equal(2, release.Assets.Count, "Beide Assets müssen gelesen werden.");

            UpdateAsset installer = release.GetAsset(UpdateInstallationKind.Installed)
                ?? throw new VerificationException("Installer-Asset muss gefunden werden.");
            Check.Equal("ShotDesk-Setup-0.4.0.exe", installer.Name, "Installierte Kopie muss den Installer erhalten.");
            Check.Equal(123456L, installer.SizeBytes, "Asset-Größe muss gelesen werden.");
            Check.Equal(InstallerSha, installer.Sha256, "API-Digest muss bevorzugt und normalisiert werden.");
            Check.Equal("https://github.com/paulpf/ShotDesk/releases/download/v0.4.0/ShotDesk-Setup-0.4.0.exe",
                installer.DownloadUri.ToString(), "Download-Adresse muss übernommen werden.");

            UpdateAsset portable = release.GetAsset(UpdateInstallationKind.Portable)
                ?? throw new VerificationException("Portables Asset muss gefunden werden.");
            Check.Equal("ShotDesk.exe", portable.Name, "Portable Kopie muss die portable EXE erhalten.");
            Check.Equal(654321L, portable.SizeBytes, "Portable Größe muss gelesen werden.");
            Check.Equal(PortableSha, portable.Sha256, "Ohne API-Digest muss die Prüfsumme aus den Release-Notizen stammen.");

            Check.True(ReferenceEquals(portable, release.FindAsset("shotdesk.exe")),
                "Asset-Suche muss Groß-/Kleinschreibung ignorieren.");
            Check.True(release.FindAsset("fehlt.exe") is null, "Unbekanntes Asset muss null liefern.");
            Check.True(release.FindAsset(null) is null, "Fehlender Name muss null liefern.");

            Check.Equal(1, handler.Requests.Count, "Es darf genau eine API-Anfrage gesendet werden.");
            RecordedRequest request = handler.Requests[0];
            Check.Equal("https://api.github.com/repos/paulpf/ShotDesk/releases/latest", request.Uri.ToString(),
                "API-Adresse muss das Standard-Repository verwenden.");
            Check.Equal(UpdateService.ApiAcceptHeader, request.Accept, "Accept-Header muss gesetzt sein.");
            Check.True(request.UserAgent is not null && request.UserAgent.StartsWith("ShotDesk-Updater/", StringComparison.Ordinal),
                "User-Agent muss gesetzt sein.");
            Check.Equal(UpdateService.ApiVersionHeader, request.ApiVersion, "API-Version muss gesetzt sein.");

            // Gleiche oder ältere Version: kein Update, kein Release in der Antwort.
            UpdateCheckResult upToDate = await service.CheckForUpdatesAsync(new SoftwareVersion(0, 4, 0));
            Check.False(upToDate.IsUpdateAvailable, "Gleiche Version darf kein Update sein.");
            Check.True(upToDate.Release is null, "Ohne Update darf kein Release geliefert werden.");
            Check.Equal(new SoftwareVersion(0, 4, 0), upToDate.LatestVersion, "Neueste Version muss trotzdem gemeldet werden.");

            UpdateCheckResult newerLocal = await service.CheckForUpdatesAsync(new SoftwareVersion(0, 5, 0));
            Check.False(newerLocal.IsUpdateAvailable, "Älteres Release darf kein Update sein.");

            // Minimale API-Antwort: fehlende Felder werden tolerant ergänzt.
            var minimalHandler = new StubHttpMessageHandler(_ => JsonResponse("{\"tag_name\":\"v0.5.0\",\"assets\":[]}"));
            using var minimalClient = new HttpClient(minimalHandler);
            using var minimalService = new UpdateService(minimalClient);
            UpdateCheckResult minimal = await minimalService.CheckForUpdatesAsync(new SoftwareVersion(0, 4, 0));
            Check.True(minimal.IsUpdateAvailable, "Minimales Release mit höherer Version muss Update sein.");
            UpdateRelease minimalRelease = minimal.Release
                ?? throw new VerificationException("Minimales Release muss geliefert werden.");
            Check.Equal("v0.5.0", minimalRelease.Title, "Ohne Titel muss der Tag-Name als Titel dienen.");
            Check.Equal("", minimalRelease.ReleaseNotes, "Fehlende Release-Notizen müssen leer sein.");
            Check.Equal("https://github.com/paulpf/ShotDesk/releases", minimalRelease.ReleasePageUri.ToString(),
                "Ohne html_url muss auf die Release-Übersicht verwiesen werden.");
            Check.Equal(0, minimalRelease.Assets.Count, "Leere Asset-Liste muss erhalten bleiben.");
            Check.True(minimalRelease.GetAsset(UpdateInstallationKind.Portable) is null, "Fehlendes Asset muss null liefern.");
        });
    }

    public static void UpdateService_ReportsCheckErrorsAndCancellation()
    {
        RunAsync(async () =>
        {
            UpdateException forbidden = await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)),
                "403",
                "zu vieler Zugriffe");
            Check.True(forbidden.Message.Contains("später", StringComparison.Ordinal), "Rate-Limit-Meldung muss auf später verweisen.");

            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)),
                "429",
                "begrenzt");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)),
                "404",
                "nicht gefunden");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
                "500",
                "Status 500");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{ kaputt", Encoding.UTF8, "application/json") }),
                "Ungültiges JSON",
                "nicht gelesen");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(JsonResponse("[]")),
                "Kein Objekt",
                "unerwartetes Format");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(JsonResponse("{\"name\":\"ohne Tag\"}")),
                "Fehlender Tag",
                "keine Versionsbezeichnung");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(JsonResponse("{\"tag_name\":\"nightly\"}")),
                "Ungültiger Tag",
                "nightly");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(JsonResponse("{\"tag_name\":42}")),
                "Nicht-textlicher Tag",
                "keine Versionsbezeichnung");
            await ExpectCheckErrorAsync(
                (_, _) => Task.FromResult(JsonResponse("\"nur ein Text\"")),
                "Kein JSON-Objekt",
                "unerwartetes Format");

            UpdateException network = await ExpectCheckErrorAsync(
                (_, _) => throw new HttpRequestException("Verbindung fehlgeschlagen"),
                "Netzwerkfehler",
                "Internetverbindung");
            Check.True(network.InnerException is HttpRequestException, "Netzwerkfehler muss als innere Ausnahme erhalten bleiben.");

            await ExpectCheckErrorAsync(
                async (_, cancellationToken) =>
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                    return new HttpResponseMessage(HttpStatusCode.OK);
                },
                "Zeitüberschreitung",
                "zu lange",
                checkTimeout: TimeSpan.FromMilliseconds(100));

            // Abbruch durch den Aufrufer muss als OperationCanceledException ankommen.
            var cancelHandler = new StubHttpMessageHandler(async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            using var cancelClient = new HttpClient(cancelHandler);
            using var cancelService = new UpdateService(cancelClient);
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            await ThrowsAsync<OperationCanceledException>(
                () => cancelService.CheckForUpdatesAsync(new SoftwareVersion(0, 3, 0), cts.Token),
                "Abbruch durch den Aufrufer muss OperationCanceledException liefern.");
        });
    }

    public static void UpdateService_DownloadsAndVerifiesWithProgress(string outputDirectory)
    {
        RunAsync(async () =>
        {
            byte[] payload = CreatePayload(200_000);
            string sha = ComputeSha256(payload);
            string downloadUrl = "https://github.com/paulpf/ShotDesk/releases/download/v0.4.0/ShotDesk.exe";

            var handler = new StubHttpMessageHandler(request =>
            {
                Check.Equal(downloadUrl, request.RequestUri!.ToString(), "Download muss die Asset-URL verwenden.");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
            });
            using var client = new HttpClient(handler);
            using var service = new UpdateService(client);

            string root = CreateTempDirectory(outputDirectory, "update-download");
            string targetDirectory = Path.Combine(root, "nested", "update");
            var asset = new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, sha.ToUpperInvariant());
            var reports = new List<UpdateDownloadProgress>();
            var progress = new InlineProgress<UpdateDownloadProgress>(reports.Add);

            UpdateDownloadResult result = await service.DownloadAsync(asset, targetDirectory, progress);
            string expectedPath = Path.Combine(targetDirectory, "ShotDesk.exe");
            Check.Equal(expectedPath, result.FilePath, "Datei muss im Zielordner unter dem Asset-Namen liegen.");
            Check.Equal((long)payload.Length, result.SizeBytes, "Ergebnis muss die tatsächliche Größe nennen.");
            Check.Equal(sha, result.Sha256, "Ergebnis muss die berechnete Prüfsumme nennen.");
            Check.True(File.ReadAllBytes(expectedPath).AsSpan().SequenceEqual(payload), "Dateiinhalt muss exakt übereinstimmen.");
            Check.Equal(1, handler.Requests.Count, "Es darf genau eine Download-Anfrage gesendet werden.");
            Check.True(handler.Requests[0].UserAgent?.StartsWith("ShotDesk-Updater/", StringComparison.Ordinal) == true,
                "User-Agent muss auch beim Download gesetzt sein.");
            Check.True(reports.Count > 0, "Der Download muss Fortschritt melden.");
            Check.Equal((long)payload.Length, reports[^1].BytesReceived, "Letzter Fortschritt muss die volle Größe melden.");
            Check.Equal((long)payload.Length, reports[^1].TotalBytes, "Gesamtgröße muss aus der Asset-Größe stammen.");
            Check.Near(1.0, reports[^1].Fraction ?? double.NaN, 1e-9, "Letzter Fortschritt muss 100 % melden.");
            Check.False(Directory.EnumerateFiles(targetDirectory).Any(file => file.EndsWith(".partial", StringComparison.Ordinal)),
                "Nach erfolgreichem Download dürfen keine Teildateien bleiben.");
            Check.Equal(1, Directory.EnumerateFiles(targetDirectory).Count(), "Im Zielordner darf nur die fertige Datei liegen.");

            // Ein erneuter Download überschreibt eine vorhandene Datei.
            UpdateDownloadResult again = await service.DownloadAsync(asset, targetDirectory);
            Check.Equal(expectedPath, again.FilePath, "Erneuter Download muss dieselbe Zieldatei liefern.");
            Check.False(Directory.EnumerateFiles(targetDirectory, "*.partial").Any(), "Auch beim Überschreiben dürfen keine Teildateien bleiben.");
        });
    }

    public static void UpdateService_RejectsUnsafeAndInvalidDownloads(string outputDirectory)
    {
        RunAsync(async () =>
        {
            byte[] payload = CreatePayload(300_000);
            string sha = ComputeSha256(payload);
            const string downloadUrl = "https://github.com/paulpf/ShotDesk/releases/download/v0.4.0/ShotDesk.exe";
            string root = CreateTempDirectory(outputDirectory, "update-invalid");

            var handler = new StubHttpMessageHandler(request =>
            {
                if (request.RequestUri!.ToString() == downloadUrl)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            using var client = new HttpClient(handler);
            using var service = new UpdateService(client);

            int callsBefore = handler.Requests.Count;
            string validationDirectory = Path.Combine(root, "validierung");
            string untouchedDirectory = Path.Combine(root, "nicht-angelegt");

            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, null),
                "Fehlende Prüfsumme", "Prüfsumme", targetDirectory: validationDirectory);
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, "abc"),
                "Ungültige Prüfsumme", "Prüfsumme", targetDirectory: validationDirectory);
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri("http://github.com/ShotDesk.exe"), payload.Length, sha),
                "HTTP-Adresse", "HTTPS", targetDirectory: validationDirectory);
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), UpdateService.MaxDownloadBytes + 1, sha),
                "Zu große Asset-Angabe", "größer als zulässig", targetDirectory: validationDirectory);
            await ExpectDownloadErrorAsync(service, new UpdateAsset("../ShotDesk.exe", new Uri(downloadUrl), payload.Length, sha),
                "Pfad im Dateinamen", "Dateiname", targetDirectory: validationDirectory);
            Check.Equal(callsBefore, handler.Requests.Count, "Ungültige Anfragen dürfen kein Netzwerk erreichen.");
            Check.False(Directory.Exists(validationDirectory), "Ungültige Anfragen dürfen keinen Zielordner anlegen.");
            Check.False(Directory.Exists(untouchedDirectory), "Nicht verwendete Zielordner dürfen nicht entstehen.");

            // Unbekanntes Asset: Serverfehler 404, keine Dateien.
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl + ".fehlt"), payload.Length, sha),
                "Unbekanntes Asset", "404", targetDirectory: untouchedDirectory);
            Check.False(Directory.EnumerateFiles(untouchedDirectory).Any(), "Nach 404 dürfen keine Dateien bleiben.");

            // Fehlerantwort des Servers.
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, sha),
                "Serverfehler", null, responseOverride: () => new HttpResponseMessage(HttpStatusCode.InternalServerError), targetDirectory: untouchedDirectory);
            Check.False(Directory.EnumerateFiles(untouchedDirectory).Any(), "Nach Serverfehler dürfen keine Dateien bleiben.");

            // Netzwerkfehler beim Download.
            var failingHandler = new StubHttpMessageHandler((_, _) => throw new HttpRequestException("kein Netz"));
            using var failingClient = new HttpClient(failingHandler);
            using var failingService = new UpdateService(failingClient);
            UpdateException network = await ExpectDownloadErrorAsync(
                failingService,
                new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, sha),
                "Netzwerkfehler",
                "Internetverbindung",
                targetDirectory: untouchedDirectory);
            Check.True(network.InnerException is HttpRequestException, "Netzwerkfehler muss als innere Ausnahme erhalten bleiben.");

            // Abweichende Größe: kleiner und größer als deklariert.
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length + 10, sha),
                "Zu kleine Datei", "erwarteten Größe", targetDirectory: untouchedDirectory);
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length - 1000, sha),
                "Zu große Datei", "größer als erwartet", targetDirectory: untouchedDirectory);
            Check.False(Directory.EnumerateFiles(untouchedDirectory).Any(), "Nach Größenfehlern dürfen keine Dateien bleiben.");

            // Falsche Prüfsumme: Datei wird verworfen.
            await ExpectDownloadErrorAsync(service, new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, new string('0', 64)),
                "Falsche Prüfsumme", "Prüfsumme", targetDirectory: untouchedDirectory);
            Check.False(Directory.EnumerateFiles(untouchedDirectory).Any(), "Nach Prüfsummenfehler dürfen keine Dateien bleiben.");

            // Streambegrenzung greift auch dann, wenn die deklarierte Größe klein ist.
            var limitedHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });
            using var limitedClient = new HttpClient(limitedHandler);
            using var limitedService = new UpdateService(
                limitedClient,
                UpdateService.DefaultRepository,
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(5),
                maxDownloadBytes: 1024);
            string limitedDirectory = Path.Combine(root, "begrenzt");
            await ExpectDownloadErrorAsync(
                limitedService,
                new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), 100, sha),
                "Stream-Begrenzung",
                "größer",
                targetDirectory: limitedDirectory);
            Check.False(Directory.EnumerateFiles(limitedDirectory).Any(), "Nach Größenbegrenzung dürfen keine Dateien bleiben.");

            // Zeitüberschreitung beim Lesen des Streams.
            var stallingHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new StallingStream()),
            });
            using var stallingClient = new HttpClient(stallingHandler);
            using var stallingService = new UpdateService(
                stallingClient,
                UpdateService.DefaultRepository,
                TimeSpan.FromSeconds(5),
                TimeSpan.FromMilliseconds(100));
            string stallingDirectory = Path.Combine(root, "zeitlimit");
            await ExpectDownloadErrorAsync(
                stallingService,
                new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, sha),
                "Zeitüberschreitung",
                "zu lange",
                targetDirectory: stallingDirectory);
            Check.False(Directory.EnumerateFiles(stallingDirectory).Any(), "Nach Zeitüberschreitung dürfen keine Dateien bleiben.");

            // Abbruch durch den Aufrufer: Teildatei wird entfernt, Abbruch kommt als OperationCanceledException an.
            string cancelDirectory = Path.Combine(root, "abbruch");
            using var cancelCts = new CancellationTokenSource();
            var cancelProgress = new InlineProgress<UpdateDownloadProgress>(_ => cancelCts.Cancel());
            await ThrowsAsync<OperationCanceledException>(
                () => service.DownloadAsync(
                    new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, sha),
                    cancelDirectory,
                    cancelProgress,
                    cancelCts.Token),
                "Abbruch durch den Aufrufer muss OperationCanceledException liefern.");
            Check.False(Directory.Exists(cancelDirectory) && Directory.EnumerateFiles(cancelDirectory).Any(),
                "Nach Abbruch dürfen keine Dateien oder Teildateien bleiben.");

            // Bereits abgebrochener Token: Abbruch, keine Dateien oder Teildateien.
            string cancelledDirectory = Path.Combine(root, "vorab-abgebrochen");
            using var alreadyCanceled = new CancellationTokenSource();
            alreadyCanceled.Cancel();
            await ThrowsAsync<OperationCanceledException>(
                () => service.DownloadAsync(
                    new UpdateAsset("ShotDesk.exe", new Uri(downloadUrl), payload.Length, sha),
                    cancelledDirectory,
                    cancellationToken: alreadyCanceled.Token),
                "Bereits abgebrochener Token muss OperationCanceledException liefern.");
            Check.False(Directory.Exists(cancelledDirectory) && Directory.EnumerateFiles(cancelledDirectory).Any(),
                "Bei bereits abgebrochenem Token dürfen keine Dateien entstehen.");
        });
    }

    public static void UpdateInstallation_DetectsInstallationKind(string outputDirectory)
    {
        string root = CreateTempDirectory(outputDirectory, "update-installation");
        string portableDirectory = Path.Combine(root, "portable");
        Directory.CreateDirectory(portableDirectory);
        string portableExe = Path.Combine(portableDirectory, "ShotDesk.exe");
        File.WriteAllText(portableExe, "exe");

        UpdateInstallation portable = UpdateInstallation.Detect(portableExe);
        Check.Equal(UpdateInstallationKind.Portable, portable.Kind, "Ohne unins000.exe muss die Kopie portabel sein.");
        Check.Equal(portableExe, portable.ExecutablePath, "Pfad der laufenden EXE muss erhalten bleiben.");
        Check.Equal(portableDirectory, portable.InstallDirectory, "Installationsordner muss das Verzeichnis der EXE sein.");
        Check.False(portable.IsInstalled, "Portable Kopie darf nicht als installiert gelten.");

        File.WriteAllText(Path.Combine(portableDirectory, UpdateInstallation.UninstallerFileName), "unins");
        UpdateInstallation installed = UpdateInstallation.Detect(portableExe);
        Check.Equal(UpdateInstallationKind.Installed, installed.Kind, "Mit unins000.exe muss die Kopie installiert sein.");
        Check.True(installed.IsInstalled, "Installierte Kopie muss als installiert gelten.");
        Check.Equal(portableExe, installed.ExecutablePath, "Pfad muss auch installiert erhalten bleiben.");

        // Relative Pfade werden auf absolute Pfade aufgelöst; die Existenz der EXE ist nicht nötig.
        UpdateInstallation relative = UpdateInstallation.Detect("ShotDesk.exe");
        Check.True(Path.IsPathFullyQualified(relative.ExecutablePath), "Erkannter Pfad muss absolut sein.");
        Check.Equal(Path.GetFullPath("ShotDesk.exe"), relative.ExecutablePath, "Relativer Pfad muss aufgelöst werden.");

        // Ohne Argument zählt die laufende Prozessdatei.
        UpdateInstallation current = UpdateInstallation.Detect();
        Check.Equal(Path.GetFullPath(Environment.ProcessPath!), current.ExecutablePath, "Ohne Argument muss der laufende Prozess verwendet werden.");
        Check.True(Path.IsPathFullyQualified(current.ExecutablePath), "Laufender Prozesspfad muss absolut sein.");

        Check.Throws<UpdateException>(() => UpdateInstallation.Detect("ungültig\0pfad"), "Pfad mit Nullzeichen muss UpdateException liefern.");
    }

    public static void UpdateHelperCommand_BuildsAndParsesArguments()
    {
        string download = Path.Combine(Path.GetTempPath(), "ShotDesk", "update.exe");
        string target = Path.Combine(Path.GetTempPath(), "ShotDesk", "app", "ShotDesk.exe");

        UpdateHelperCommand command = UpdateHelperCommand.Create(UpdateInstallationKind.Installed, download, target, 4242);
        IReadOnlyList<string> arguments = command.ToArguments();
        Check.Equal(5, arguments.Count, "Ein Update-Auftrag muss aus fünf Argumenten bestehen.");
        Check.Equal("--apply-update", arguments[0], "Erstes Argument muss der Schalter sein.");
        Check.Equal("installed", arguments[1], "Installierte Kopie muss den Modus installed verwenden.");
        Check.Equal(download, arguments[2], "Download-Pfad muss übergeben werden.");
        Check.Equal(target, arguments[3], "Ziel-EXE muss übergeben werden.");
        Check.Equal("4242", arguments[4], "PID muss übertragen werden.");

        Check.True(UpdateHelperCommand.IsApplyUpdateSwitch(arguments), "Eigene Argumente müssen als Update-Auftrag erkannt werden.");
        Check.True(UpdateHelperCommand.IsApplyUpdateSwitch(["--APPLY-UPDATE"]), "Schalter muss ohne Groß-/Kleinschreibung erkannt werden.");
        Check.False(UpdateHelperCommand.IsApplyUpdateSwitch([]), "Leere Argumente sind kein Update-Auftrag.");
        Check.False(UpdateHelperCommand.IsApplyUpdateSwitch(null), "Fehlende Argumente sind kein Update-Auftrag.");
        Check.False(UpdateHelperCommand.IsApplyUpdateSwitch(["anderer-schalter"]), "Fremder Schalter ist kein Update-Auftrag.");

        Check.True(UpdateHelperCommand.TryParse(arguments, out UpdateHelperCommand? parsed), "Eigene Argumente müssen parsebar sein.");
        Check.Equal(command, parsed, "Hin- und Rückweg muss denselben Auftrag liefern.");

        Check.True(UpdateHelperCommand.TryParse(["--apply-update", "portable", download, target, "1"], out UpdateHelperCommand? portable), "Portabler Auftrag muss parsebar sein.");
        Check.Equal(UpdateInstallationKind.Portable, portable!.Kind, "Modus portable muss erkannt werden.");
        Check.True(UpdateHelperCommand.TryParse(["--APPLY-UPDATE", "INSTALLED", download, target, "7"], out _), "Schalter und Modus müssen ohne Groß-/Kleinschreibung gültig sein.");

        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "installed", download, target, "0"], out UpdateHelperCommand? invalidPid) && invalidPid is null, "PID 0 ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "installed", download, target, "-3"], out _), "Negative PID ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "installed", download, target, "abc"], out _), "Nicht-numerische PID ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "unbekannt", download, target, "1"], out _), "Unbekannter Modus ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "installed", "relativ.exe", target, "1"], out _), "Relativer Download-Pfad ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "installed", download, "relativ.exe", "1"], out _), "Relativer Zielpfad ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "installed", download, target], out _), "Zu wenige Argumente sind ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--apply-update", "installed", download, target, "1", "extra"], out _), "Zu viele Argumente sind ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["--anderer-schalter", "installed", download, target, "1"], out _), "Fremder Schalter ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(["installed", download, target, "1"], out _), "Fehlender Schalter ist ungültig.");
        Check.False(UpdateHelperCommand.TryParse(null, out _), "Fehlende Argumentliste ist ungültig.");

        Check.Throws<ArgumentException>(() => UpdateHelperCommand.Create(UpdateInstallationKind.Installed, "relativ.exe", target, 1), "Relative Download-Pfade müssen abgelehnt werden.");
        Check.Throws<ArgumentException>(() => UpdateHelperCommand.Create(UpdateInstallationKind.Installed, download, "relativ.exe", 1), "Relative Zielpfade müssen abgelehnt werden.");
        Check.Throws<ArgumentOutOfRangeException>(() => UpdateHelperCommand.Create(UpdateInstallationKind.Installed, download, target, 0), "PID 0 muss abgelehnt werden.");
        Check.Throws<ArgumentOutOfRangeException>(() => UpdateHelperCommand.Create((UpdateInstallationKind)99, download, target, 5), "Unbekannte Installationsart muss abgelehnt werden.");
    }

    public static void UpdateHelper_AppliesPortableAndInstalledUpdates(string outputDirectory)
    {
        RunAsync(async () =>
        {
            string root = CreateTempDirectory(outputDirectory, "update-helper");
            string downloadDirectory = Path.Combine(root, "download");
            Directory.CreateDirectory(downloadDirectory);
            string source = Path.Combine(downloadDirectory, "ShotDesk.exe");
            File.WriteAllText(source, "neue Version");
            string targetDirectory = Path.Combine(root, "app");
            Directory.CreateDirectory(targetDirectory);
            string target = Path.Combine(targetDirectory, "ShotDesk.exe");
            File.WriteAllText(target, "alte Version");

            // Portable Kopie: warten, EXE ersetzen, starten – kein Installer.
            var portable = UpdateHelperCommand.Create(UpdateInstallationKind.Portable, source, target, 1234);
            var events = new List<string>();
            await UpdateHelper.ApplyAsync(
                portable,
                (pid, timeout, _) =>
                {
                    events.Add($"wait:{pid}:{timeout.TotalSeconds}");
                    return Task.FromResult(true);
                },
                (_, _) =>
                {
                    events.Add("installer");
                    return Task.FromResult(0);
                },
                path => events.Add($"start:{path}"),
                TimeSpan.FromSeconds(3));

            Check.Equal("neue Version", File.ReadAllText(target), "Portable EXE muss durch die neue Datei ersetzt werden.");
            Check.Equal(2, events.Count, "Portabler Ablauf besteht aus Warten und Starten.");
            Check.Equal("wait:1234:3", events[0], "Zuerst muss auf das Ende der alten Instanz gewartet werden.");
            Check.Equal($"start:{target}", events[1], "Danach muss die Ziel-EXE gestartet werden.");

            // Installierte Kopie: warten, Installer ausführen, starten – die EXE wird nicht direkt ersetzt.
            File.WriteAllText(target, "alte Version");
            var installed = UpdateHelperCommand.Create(UpdateInstallationKind.Installed, source, target, 4321);
            events.Clear();
            await UpdateHelper.ApplyAsync(
                installed,
                (pid, _, _) =>
                {
                    events.Add($"wait:{pid}");
                    return Task.FromResult(true);
                },
                (path, _) =>
                {
                    events.Add($"installer:{path}");
                    return Task.FromResult(0);
                },
                path => events.Add($"start:{path}"),
                TimeSpan.FromSeconds(3));

            Check.Equal(3, events.Count, "Installierter Ablauf besteht aus Warten, Installer und Starten.");
            Check.Equal("wait:4321", events[0], "Zuerst muss auf das Ende der alten Instanz gewartet werden.");
            Check.Equal($"installer:{source}", events[1], "Der Installer muss mit der heruntergeladenen Datei gestartet werden.");
            Check.Equal($"start:{target}", events[2], "Danach muss die Ziel-EXE gestartet werden.");
            Check.Equal("alte Version", File.ReadAllText(target), "Der Helfer selbst darf die installierte EXE nicht ersetzen.");

            // Installer endet mit Fehlercode: kein Start der Anwendung.
            events.Clear();
            UpdateException installerFailure = await ThrowsAsync<UpdateException>(
                () => UpdateHelper.ApplyAsync(
                    installed,
                    (_, _, _) => Task.FromResult(true),
                    (_, _) => Task.FromResult(5),
                    _ => events.Add("start"),
                    TimeSpan.FromSeconds(3)),
                "Exitcode ungleich 0 muss als UpdateException gemeldet werden.");
            Check.True(installerFailure.Message.Contains("5", StringComparison.Ordinal), "Meldung muss den Exitcode nennen.");
            Check.Equal(0, events.Count, "Nach einem Installerfehler darf die Anwendung nicht gestartet werden.");

            // Alte Instanz beendet sich nicht: Abbruch, keine weiteren Schritte.
            events.Clear();
            UpdateException stillRunning = await ThrowsAsync<UpdateException>(
                () => UpdateHelper.ApplyAsync(
                    portable,
                    (_, _, _) => Task.FromResult(false),
                    (_, _) =>
                    {
                        events.Add("installer");
                        return Task.FromResult(0);
                    },
                    _ => events.Add("start"),
                    TimeSpan.FromSeconds(3)),
                "Nicht beendete Instanz muss zum Abbruch führen.");
            Check.True(stillRunning.Message.Contains("nicht rechtzeitig", StringComparison.Ordinal), "Meldung muss die Zeitüberschreitung nennen.");
            Check.Equal(0, events.Count, "Nach Zeitüberschreitung darf nichts ausgeführt werden.");

            // Portable Kopie mit fehlender Download-Datei: kein Start.
            events.Clear();
            var missingSource = UpdateHelperCommand.Create(
                UpdateInstallationKind.Portable,
                Path.Combine(root, "fehlt.exe"),
                target,
                99);
            UpdateException missing = await ThrowsAsync<UpdateException>(
                () => UpdateHelper.ApplyAsync(
                    missingSource,
                    (_, _, _) => Task.FromResult(true),
                    (_, _) => Task.FromResult(0),
                    _ => events.Add("start"),
                    TimeSpan.FromSeconds(3)),
                "Fehlende Update-Datei muss gemeldet werden.");
            Check.True(missing.Message.Contains("nicht gefunden", StringComparison.Ordinal), "Meldung muss die fehlende Datei nennen.");
            Check.Equal(0, events.Count, "Ohne Update-Datei darf die Anwendung nicht gestartet werden.");

            // Fehler beim Starten der Ziel-EXE wird als UpdateException gemeldet.
            UpdateException startFailure = await ThrowsAsync<UpdateException>(
                () => UpdateHelper.ApplyAsync(
                    installed,
                    (_, _, _) => Task.FromResult(true),
                    (_, _) => Task.FromResult(0),
                    _ => throw new Win32Exception("Start verweigert"),
                    TimeSpan.FromSeconds(3)),
                "Startfehler muss als UpdateException ankommen.");
            Check.True(startFailure.Message.Contains("nicht gestartet", StringComparison.Ordinal), "Meldung muss den Startfehler nennen.");
            Check.True(startFailure.InnerException is Win32Exception, "Ursprünglicher Startfehler muss erhalten bleiben.");
        });
    }

    public static void UpdateHelper_WaitsAndRunsProcessesWithLimits()
    {
        RunAsync(async () =>
        {
            int currentPid = Environment.ProcessId;
            Check.False(
                await UpdateHelper.WaitForProcessExitAsync(currentPid, TimeSpan.FromMilliseconds(100)),
                "Laufender Prozess darf nach Zeitlimit nicht als beendet gelten.");
            Check.True(
                await UpdateHelper.WaitForProcessExitAsync(int.MaxValue, TimeSpan.FromSeconds(1)),
                "Nicht vorhandener Prozess muss sofort als beendet gelten.");
            Check.True(
                await UpdateHelper.WaitForProcessExitAsync(0, TimeSpan.FromSeconds(1)),
                "PID 0 muss als bereits beendet gelten.");

            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            await ThrowsAsync<OperationCanceledException>(
                () => UpdateHelper.WaitForProcessExitAsync(currentPid, TimeSpan.FromSeconds(5), canceled.Token),
                "Abbruch durch den Aufrufer muss OperationCanceledException liefern.");

            string cmd = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            using var shortProcess = Process.Start(new ProcessStartInfo
            {
                FileName = cmd,
                Arguments = "/d /c exit 0",
                UseShellExecute = false,
                CreateNoWindow = true,
            }) ?? throw new VerificationException("Kurzlebiger Testprozess konnte nicht gestartet werden.");
            Check.True(
                await UpdateHelper.WaitForProcessExitAsync(shortProcess.Id, TimeSpan.FromSeconds(10)),
                "Endender Prozess muss als beendet erkannt werden.");

            int exitCode = await UpdateHelper.RunProcessAndWaitAsync(cmd, "/d /c exit 7", TimeSpan.FromSeconds(10));
            Check.Equal(7, exitCode, "Exitcode des Prozesses muss zurückgegeben werden.");

            UpdateException timeout = await ThrowsAsync<UpdateException>(
                () => UpdateHelper.RunProcessAndWaitAsync(cmd, "/d /c ping -n 6 127.0.0.1 > nul", TimeSpan.FromMilliseconds(250)),
                "Prozess, der das Zeitlimit überschreitet, muss abgebrochen werden.");
            Check.True(timeout.Message.Contains("nicht rechtzeitig", StringComparison.Ordinal), "Meldung muss die Zeitüberschreitung nennen.");

            string missingProgram = Path.Combine(Path.GetTempPath(), $"gibt-es-nicht-{Guid.NewGuid():N}.exe");
            await ThrowsAsync<UpdateException>(
                () => UpdateHelper.RunProcessAndWaitAsync(missingProgram, string.Empty, TimeSpan.FromSeconds(2)),
                "Fehlende Programmdatei muss UpdateException liefern.");

            Check.Equal(
                "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER",
                UpdateHelper.InstallerArguments,
                "Stille Installer-Argumente müssen unverändert bleiben.");
        });
    }

    public static void UpdateHelper_ReplacesExecutableWithRetries(string outputDirectory)
    {
        string root = CreateTempDirectory(outputDirectory, "update-replace");
        string source = Path.Combine(root, "neu.exe");
        string target = Path.Combine(root, "ShotDesk.exe");
        File.WriteAllText(source, "neu");
        File.WriteAllText(target, "alt");

        UpdateHelper.ReplaceExecutable(source, target, retryDelay: TimeSpan.FromMilliseconds(1));
        Check.Equal("neu", File.ReadAllText(target), "Ziel-EXE muss durch die neue Datei ersetzt werden.");
        Check.Equal("neu", File.ReadAllText(source), "Quelldatei muss unverändert erhalten bleiben.");
        Check.Equal(2, Directory.GetFiles(root).Length, "Es dürfen keine Hilfsdateien im Ordner bleiben.");

        Check.Throws<UpdateException>(
            () => UpdateHelper.ReplaceExecutable(Path.Combine(root, "fehlt.exe"), target),
            "Fehlende Quelle muss UpdateException liefern.");
        Check.Throws<ArgumentException>(
            () => UpdateHelper.ReplaceExecutable(source, " "),
            "Fehlender Zielpfad muss abgelehnt werden.");
        Check.Throws<ArgumentOutOfRangeException>(
            () => UpdateHelper.ReplaceExecutable(source, target, maxAttempts: 0),
            "Null Versuche müssen abgelehnt werden.");

        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            Check.Throws<OperationCanceledException>(
                () => UpdateHelper.ReplaceExecutable(source, target, cancellationToken: canceled.Token),
                "Abbruch durch den Aufrufer muss OperationCanceledException liefern.");
        }

        // Gesperrte Zieldatei: nach allen Versuchen Fehlermeldung, kein beschädigter Inhalt.
        File.WriteAllText(target, "alt");
        using (var blocked = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            UpdateException locked = Check.Throws<UpdateException>(
                () => UpdateHelper.ReplaceExecutable(source, target, maxAttempts: 3, retryDelay: TimeSpan.FromMilliseconds(5)),
                "Gesperrte Ziel-EXE muss nach allen Versuchen UpdateException liefern.");
            Check.True(locked.Message.Contains("nicht ersetzt", StringComparison.Ordinal), "Meldung muss das fehlgeschlagene Ersetzen nennen.");
        }

        Check.Equal("alt", File.ReadAllText(target), "Gesperrte Datei darf nicht beschädigt werden.");

        // Wird die Sperre während der Wiederholungen freigegeben, gelingt das Ersetzen noch.
        FileStream retryLock = new(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Task release = Task.Run(async () =>
        {
            await Task.Delay(150);
            retryLock.Dispose();
        });

        try
        {
            Task.Run(() => UpdateHelper.ReplaceExecutable(
                source,
                target,
                maxAttempts: 40,
                retryDelay: TimeSpan.FromMilliseconds(50))).GetAwaiter().GetResult();
        }
        finally
        {
            release.GetAwaiter().GetResult();
        }

        Check.Equal("neu", File.ReadAllText(target), "Nach Freigabe muss das Ersetzen im Wiederholungsversuch gelingen.");
    }

    public static void UpdateHelperLauncher_PreparesCleansAndStarts(string outputDirectory)
    {
        string root = CreateTempDirectory(outputDirectory, "update-launcher");
        string tempRoot = Path.Combine(root, "temp");
        Directory.CreateDirectory(tempRoot);
        var version = new SoftwareVersion(0, 4, 0);

        string workDirectory = UpdateHelperLauncher.CreateWorkDirectory(version, tempRoot);
        string expectedRoot = Path.Combine(tempRoot, "ShotDesk", "Update");
        Check.Equal(expectedRoot, Path.GetDirectoryName(workDirectory), "Arbeitsordner muss unter <Temp>\\ShotDesk\\Update liegen.");
        Check.True(Path.GetFileName(workDirectory).StartsWith("0.4.0-", StringComparison.Ordinal), "Ordnername muss Version und Kennung enthalten.");
        Check.True(Directory.Exists(workDirectory), "Arbeitsordner muss angelegt sein.");
        Check.True(
            workDirectory != UpdateHelperLauncher.CreateWorkDirectory(version, tempRoot),
            "Jeder Update-Lauf muss einen eigenen Arbeitsordner erhalten.");

        string downloadDirectory = UpdateHelperLauncher.GetDownloadDirectory(workDirectory);
        Check.Equal(Path.Combine(workDirectory, "download"), downloadDirectory, "Download-Ordner muss im Arbeitsordner liegen.");

        string fakeCurrentExe = Path.Combine(root, "aktuell", "ShotDesk.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(fakeCurrentExe)!);
        File.WriteAllBytes(fakeCurrentExe, [1, 2, 3, 4]);
        string helperPath = UpdateHelperLauncher.PrepareHelperExecutable(workDirectory, fakeCurrentExe);
        Check.Equal(Path.Combine(workDirectory, "helper", "ShotDesk.exe"), helperPath, "Helfer muss als Kopie im Unterordner helper liegen.");
        Check.True(File.ReadAllBytes(helperPath).AsSpan().SequenceEqual(new byte[] { 1, 2, 3, 4 }), "Helfer muss eine identische Kopie der laufenden EXE sein.");

        UpdateHelperCommand command = UpdateHelperCommand.Create(
            UpdateInstallationKind.Portable,
            Path.Combine(downloadDirectory, "ShotDesk.exe"),
            fakeCurrentExe,
            777);
        ProcessStartInfo startInfo = UpdateHelperLauncher.CreateHelperStartInfo(helperPath, command);
        Check.Equal(helperPath, startInfo.FileName, "Helfer muss direkt gestartet werden.");
        Check.Equal(Path.GetDirectoryName(helperPath), startInfo.WorkingDirectory, "Arbeitsverzeichnis muss der Helfer-Ordner sein.");
        Check.False(startInfo.UseShellExecute, "Helfer muss ohne Shell gestartet werden.");
        Check.True(startInfo.ArgumentList.SequenceEqual(command.ToArguments()), "Argumente müssen einzeln übergeben werden.");

        Check.Throws<UpdateException>(
            () => UpdateHelperLauncher.PrepareHelperExecutable(workDirectory, Path.Combine(root, "fehlt", "ShotDesk.exe")),
            "Fehlende laufende EXE muss UpdateException liefern.");
        Check.Throws<UpdateException>(
            () => UpdateHelperLauncher.LaunchHelper(Path.Combine(root, "fehlt", "ShotDesk.exe"), command),
            "Fehlender Helfer muss UpdateException liefern.");

        // Aufräumen: nur alte Arbeitsordner werden entfernt, frische bleiben liegen.
        string oldDirectory = Path.Combine(expectedRoot, "alt-1");
        string freshDirectory = Path.Combine(expectedRoot, "neu-1");
        Directory.CreateDirectory(Path.Combine(oldDirectory, "download"));
        File.WriteAllText(Path.Combine(oldDirectory, "download", "ShotDesk.exe"), "alt");
        Directory.CreateDirectory(freshDirectory);
        Directory.SetLastWriteTimeUtc(oldDirectory, DateTime.UtcNow - TimeSpan.FromHours(3));
        Directory.SetLastWriteTimeUtc(freshDirectory, DateTime.UtcNow);

        int removed = UpdateHelperLauncher.CleanupOldWorkDirectories(TimeSpan.FromHours(1), tempRoot);
        Check.Equal(1, removed, "Genau ein alter Arbeitsordner muss entfernt werden.");
        Check.False(Directory.Exists(oldDirectory), "Alter Arbeitsordner muss gelöscht sein.");
        Check.True(Directory.Exists(freshDirectory), "Frischer Arbeitsordner muss erhalten bleiben.");
        Check.Equal(
            0,
            UpdateHelperLauncher.CleanupOldWorkDirectories(TimeSpan.FromHours(1), Path.Combine(root, "gibt-es-nicht")),
            "Ohne Basisordner darf das Aufräumen nichts tun.");
        Check.Throws<ArgumentOutOfRangeException>(
            () => UpdateHelperLauncher.CleanupOldWorkDirectories(TimeSpan.FromSeconds(-1), tempRoot),
            "Negatives Mindestalter muss abgelehnt werden.");
    }

    private static async Task<UpdateException> ExpectDownloadErrorAsync(
        UpdateService service,
        UpdateAsset asset,
        string message,
        string? expectedMessagePart,
        string? targetDirectory = null,
        Func<HttpResponseMessage>? responseOverride = null)
    {
        if (responseOverride is not null)
        {
            var handler = new StubHttpMessageHandler(_ => responseOverride());
            using var client = new HttpClient(handler);
            using var overrideService = new UpdateService(client);
            return await ExpectDownloadErrorAsync(overrideService, asset, message, expectedMessagePart, targetDirectory);
        }

        string directory = targetDirectory ?? Path.Combine(Path.GetTempPath(), "ShotDesk.Verification", Guid.NewGuid().ToString("N"));
        UpdateException error = await ThrowsAsync<UpdateException>(
            () => service.DownloadAsync(asset, directory),
            message);
        if (expectedMessagePart is not null)
        {
            Check.True(error.Message.Contains(expectedMessagePart, StringComparison.Ordinal),
                $"{message} – Meldung muss „{expectedMessagePart}“ enthalten, war aber: {error.Message}");
        }

        return error;
    }

    private static async Task<UpdateException> ExpectCheckErrorAsync(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder,
        string message,
        string? expectedMessagePart = null,
        TimeSpan? checkTimeout = null)
    {
        var handler = new StubHttpMessageHandler(responder);
        using var client = new HttpClient(handler);
        using var service = new UpdateService(
            client,
            UpdateService.DefaultRepository,
            checkTimeout ?? TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5));

        UpdateException error = await ThrowsAsync<UpdateException>(
            () => service.CheckForUpdatesAsync(new SoftwareVersion(0, 3, 0)),
            message);
        if (expectedMessagePart is not null)
        {
            Check.True(error.Message.Contains(expectedMessagePart, StringComparison.Ordinal),
                $"{message} – Meldung muss „{expectedMessagePart}“ enthalten, war aber: {error.Message}");
        }

        return error;
    }

    private static string BuildReleaseJson(
        string tagName,
        string title,
        string body,
        string htmlUrl,
        string installerDigest,
        string? portableDigestProperty,
        long installerSize,
        long portableSize)
    {
        string portableDigest = portableDigestProperty is null
            ? string.Empty
            : $",\n      \"digest\": {JsonSerializer.Serialize(portableDigestProperty)}";

        return $$"""
        {
          "tag_name": {{JsonSerializer.Serialize(tagName)}},
          "name": {{JsonSerializer.Serialize(title)}},
          "body": {{JsonSerializer.Serialize(body)}},
          "html_url": {{JsonSerializer.Serialize(htmlUrl)}},
          "assets": [
            {
              "name": "ShotDesk-Setup-{{tagName.TrimStart('v')}}.exe",
              "size": {{installerSize}},
              "digest": {{JsonSerializer.Serialize(installerDigest)}},
              "browser_download_url": "https://github.com/paulpf/ShotDesk/releases/download/{{tagName}}/ShotDesk-Setup-{{tagName.TrimStart('v')}}.exe"
            },
            {
              "name": "ShotDesk.exe",
              "size": {{portableSize}}{{portableDigest}},
              "browser_download_url": "https://github.com/paulpf/ShotDesk/releases/download/{{tagName}}/ShotDesk.exe"
            }
          ]
        }
        """;
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private static async Task<TException> ThrowsAsync<TException>(Func<Task> action, string message)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new VerificationException(
                $"{message} – erwartet wurde {typeof(TException).Name}, geworfen wurde {ex.GetType().Name}: {ex.Message}");
        }

        throw new VerificationException($"{message} – es wurde keine Ausnahme geworfen, erwartet wurde {typeof(TException).Name}.");
    }

    private static void RunAsync(Func<Task> action)
    {
        // Der Testläufer ist Single-Threaded-STA; die asynchronen Testkörper laufen ohne
        // Synchronisationskontext, damit niemand versehentlich auf den Dispatcher wartet.
        Task.Run(action).GetAwaiter().GetResult();
    }

    private static byte[] CreatePayload(int size)
    {
        var bytes = new byte[size];
        for (int i = 0; i < size; i++)
        {
            bytes[i] = (byte)((i * 31 + 7) % 251);
        }

        return bytes;
    }

    private static string ComputeSha256(byte[] data)
    {
        return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }

    private static string CreateTempDirectory(string outputDirectory, string name)
    {
        string path = Path.Combine(outputDirectory, name);
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
        return path;
    }

    private sealed record RecordedRequest(Uri Uri, string? Accept, string? UserAgent, string? ApiVersion);

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            : this((request, _) => Task.FromResult(responder(request)))
        {
        }

        public List<RecordedRequest> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new RecordedRequest(
                request.RequestUri!,
                GetHeader(request, "Accept"),
                GetHeader(request, "User-Agent"),
                GetHeader(request, "X-GitHub-Api-Version")));
            return _responder(request, cancellationToken);
        }

        private static string? GetHeader(HttpRequestMessage request, string name)
        {
            return request.Headers.TryGetValues(name, out IEnumerable<string>? values)
                ? string.Join(",", values)
                : null;
        }
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _report;

        public InlineProgress(Action<T> report)
        {
            _report = report;
        }

        public void Report(T value)
        {
            _report(value);
        }
    }

    /// <summary>Liefert einen antwortenden Stream, der beim Lesen hängt, bis der Token abgebrochen wird.</summary>
    private sealed class StallingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
