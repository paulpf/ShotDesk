using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ShotDesk.Core;

namespace ShotDesk.App.Services;

/// <summary>Ergebnis eines Ladevorgangs. <see cref="Warning"/> ist <c>null</c>, wenn alles fehlerfrei war.</summary>
public sealed record SettingsLoadResult(AppSettings Settings, string? Warning);

/// <summary>Ergebnis eines Speichervorgangs.</summary>
public sealed record SettingsSaveResult(bool Success, string? Error);

/// <summary>
/// Lädt und speichert <see cref="AppSettings"/> als JSON unter
/// <c>%APPDATA%\ShotDesk\settings.json</c>. Fehler beim Lesen oder Schreiben
/// werden nicht geworfen, sondern als Ergebnis gemeldet: ShotDesk soll auch mit
/// fehlenden, beschädigten oder schreibgeschützten Einstellungen vollständig
/// funktionieren.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public SettingsStore(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Es wurde kein Dateipfad angegeben.", nameof(filePath));
        }

        FilePath = Path.GetFullPath(filePath);
    }

    /// <summary>Standardspeicherort im Benutzerprofil.</summary>
    public static SettingsStore CreateDefault()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new SettingsStore(Path.Combine(appData, "ShotDesk", "settings.json"));
    }

    public string FilePath { get; }

    public SettingsLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            return new SettingsLoadResult(AppSettings.Default, null);
        }

        try
        {
            string json = File.ReadAllText(FilePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new SettingsLoadResult(
                    AppSettings.Default,
                    "Die Einstellungsdatei ist leer. Es werden Standardwerte verwendet.");
            }

            SettingsDto? dto = JsonSerializer.Deserialize<SettingsDto>(json, ReadOptions);
            if (dto is null)
            {
                return new SettingsLoadResult(
                    AppSettings.Default,
                    "Die Einstellungsdatei enthält keine gültigen Daten. Es werden Standardwerte verwendet.");
            }

            if (dto.SchemaVersion > AppSettings.CurrentSchemaVersion)
            {
                return new SettingsLoadResult(
                    AppSettings.Default,
                    "Die Einstellungsdatei stammt aus einer neueren ShotDesk-Version. Es werden Standardwerte verwendet.");
            }

            AppSettings raw = FromDto(dto);
            AppSettings normalized = raw.Normalize();
            string? warning = normalized == raw
                ? null
                : "Einige gespeicherte Einstellungen waren ungültig und wurden durch Standardwerte ersetzt.";

            return new SettingsLoadResult(normalized, warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new SettingsLoadResult(
                AppSettings.Default,
                $"Die Einstellungsdatei konnte nicht gelesen werden ({ex.Message}). Es werden Standardwerte verwendet.");
        }
    }

    public SettingsSaveResult Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings normalized = settings.Normalize();
        string? directory = Path.GetDirectoryName(FilePath);
        string tempPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(ToDto(normalized), WriteOptions);
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(json);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, FilePath, overwrite: true);
            return new SettingsSaveResult(true, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new SettingsSaveResult(false, ex.Message);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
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

    private static AppSettings FromDto(SettingsDto dto)
    {
        // Fehlende oder unlesbare Einzelwerte werden zunächst mit den Standardwerten
        // kombiniert; Normalize() prüft anschließend die Kombination als Ganzes.
        HotkeyModifiers modifiers = HotkeyGesture.Default.Modifiers;
        if (!string.IsNullOrWhiteSpace(dto.HotkeyModifiers) &&
            Enum.TryParse(dto.HotkeyModifiers, ignoreCase: true, out HotkeyModifiers parsedModifiers))
        {
            modifiers = parsedModifiers;
        }

        HotkeyKey key = HotkeyGesture.Default.Key;
        if (!string.IsNullOrWhiteSpace(dto.HotkeyKey) &&
            Enum.TryParse(dto.HotkeyKey, ignoreCase: true, out HotkeyKey parsedKey))
        {
            key = parsedKey;
        }

        var hotkey = new HotkeyGesture(modifiers, key);

        CaptureTarget captureTarget = ShotDesk.Core.CaptureTarget.Region;
        if (Enum.TryParse(dto.CaptureTarget, ignoreCase: true, out CaptureTarget parsedTarget) &&
            Enum.IsDefined(parsedTarget))
        {
            captureTarget = parsedTarget;
        }

        ArgbColor color = AppSettings.DefaultStyleColor;
        if (!string.IsNullOrWhiteSpace(dto.StyleColor) &&
            ArgbColor.TryParseHex(dto.StyleColor, out ArgbColor parsedColor))
        {
            color = parsedColor;
        }

        return new AppSettings
        {
            SchemaVersion = dto.SchemaVersion ?? AppSettings.CurrentSchemaVersion,
            Hotkey = hotkey,
            CaptureTarget = captureTarget,
            CaptureDelaySeconds = dto.CaptureDelaySeconds ?? 0,
            IncludeCursor = dto.IncludeCursor ?? false,
            AutomaticUpdateCheck = dto.AutomaticUpdateCheck ?? true,
            LastDirectory = dto.LastDirectory,
            StyleColor = color,
            StrokeThickness = dto.StrokeThickness ?? 4,
            FontSize = dto.FontSize ?? 24,
            WindowWidth = dto.WindowWidth ?? AppSettings.DefaultWindowWidth,
            WindowHeight = dto.WindowHeight ?? AppSettings.DefaultWindowHeight,
            WindowMaximized = dto.WindowMaximized ?? false,
        };
    }

    private static SettingsDto ToDto(AppSettings settings)
    {
        return new SettingsDto
        {
            SchemaVersion = settings.SchemaVersion,
            HotkeyModifiers = settings.Hotkey.Modifiers.ToString(),
            HotkeyKey = settings.Hotkey.Key.ToString(),
            CaptureTarget = settings.CaptureTarget.ToString(),
            CaptureDelaySeconds = settings.CaptureDelaySeconds,
            IncludeCursor = settings.IncludeCursor,
            AutomaticUpdateCheck = settings.AutomaticUpdateCheck,
            LastDirectory = settings.LastDirectory,
            StyleColor = settings.StyleColor.ToHex(),
            StrokeThickness = settings.StrokeThickness,
            FontSize = settings.FontSize,
            WindowWidth = settings.WindowWidth,
            WindowHeight = settings.WindowHeight,
            WindowMaximized = settings.WindowMaximized,
        };
    }

    /// <summary>
    /// Flaches Datentransferobjekt. Bewusst mit nullbaren Feldern, damit fehlende
    /// Eigenschaften in älteren oder unvollständigen Dateien erkannt und durch
    /// Standardwerte ersetzt werden können.
    /// </summary>
    private sealed class SettingsDto
    {
        public int? SchemaVersion { get; set; }

        public string? HotkeyModifiers { get; set; }

        public string? HotkeyKey { get; set; }

        public string? CaptureTarget { get; set; }

        public int? CaptureDelaySeconds { get; set; }

        public bool? IncludeCursor { get; set; }

        public bool? AutomaticUpdateCheck { get; set; }

        public string? LastDirectory { get; set; }

        public string? StyleColor { get; set; }

        public double? StrokeThickness { get; set; }

        public double? FontSize { get; set; }

        public double? WindowWidth { get; set; }

        public double? WindowHeight { get; set; }

        public bool? WindowMaximized { get; set; }
    }
}
