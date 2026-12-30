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
