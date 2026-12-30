using System.IO;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>
/// Tests für Hotkey-Modell, Einstellungs-Normalisierung und die JSON-Persistenz.
/// Sie arbeiten ausschließlich mit temporären Dateien im Ausgabeordner und fassen
/// die echten Benutzereinstellungen unter %APPDATA% nicht an.
/// </summary>
internal static class SettingsTests
{
    public static void HotkeyGesture_ValidatesAndFormats()
    {
        HotkeyGesture normal = HotkeyGesture.Default;
        Check.True(normal.IsValid, "Standard-Hotkey muss gültig sein.");
        Check.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, normal.Modifiers, "Standard-Hotkey muss Strg+Alt verwenden.");
        Check.Equal(HotkeyKey.S, normal.Key, "Standardtaste muss S sein.");
        Check.Equal(0x53, normal.VirtualKey, "Virtual-Key von S muss 0x53 sein.");
        Check.Equal("Strg+Alt+S", normal.DisplayName, "Standard-Hotkey muss als Strg+Alt+S formatiert werden.");

        var shifted = new HotkeyGesture(
            HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift,
            HotkeyKey.F12);
        Check.True(shifted.IsValid, "Strg+Alt+Umschalt+F12 muss gültig sein.");
        Check.Equal(0x7B, shifted.VirtualKey, "Virtual-Key von F12 muss 0x7B sein.");
        Check.Equal("Strg+Alt+Umschalt+F12", shifted.DisplayName, "Modifikatoren müssen in fester Reihenfolge erscheinen.");

        var onlyAlt = new HotkeyGesture(HotkeyModifiers.Alt, HotkeyKey.Number0);
        Check.True(onlyAlt.IsValid, "Alt+0 muss gültig sein.");
        Check.Equal(0x30, onlyAlt.VirtualKey, "Virtual-Key von 0 muss 0x30 sein.");
        Check.Equal("Alt+0", onlyAlt.DisplayName, "Zifferntaste muss als Ziffer angezeigt werden.");

        Check.False(new HotkeyGesture(HotkeyModifiers.None, HotkeyKey.S).IsValid, "Hotkey ohne Modifikator muss ungültig sein.");
        Check.False(new HotkeyGesture((HotkeyModifiers)128 | HotkeyModifiers.Control, HotkeyKey.S).IsValid,
            "Unbekannte Modifikator-Bits müssen ungültig sein.");
        Check.False(new HotkeyGesture(HotkeyModifiers.Control, (HotkeyKey)9999).IsValid,
            "Nicht unterstützte Taste muss ungültig sein.");
        Check.Equal(0, new HotkeyGesture(HotkeyModifiers.Control, (HotkeyKey)9999).VirtualKey,
            "Nicht unterstützte Taste darf keinen Virtual-Key liefern.");

        Check.Equal(53, HotkeyCatalog.All.Count, "Katalog muss 26 Buchstaben, 10 Ziffern, 12 Funktionstasten und 5 Sondertasten enthalten.");
        var virtualKeys = new HashSet<int>();
        foreach (HotkeyKeyInfo info in HotkeyCatalog.All)
        {
            Check.True(info.VirtualKey > 0 && info.VirtualKey <= 0xFF, $"Virtual-Key für {info.Key} muss im gültigen Bereich liegen.");
            Check.True(virtualKeys.Add(info.VirtualKey), $"Virtual-Key {info.VirtualKey} darf nicht doppelt vorkommen.");
            Check.True(!string.IsNullOrWhiteSpace(info.DisplayName), $"Anzeigename für {info.Key} darf nicht leer sein.");
            Check.True(HotkeyCatalog.IsSupported(info.Key), $"{info.Key} muss als unterstützt gelten.");
        }

        Check.Throws<ArgumentOutOfRangeException>(
            () => HotkeyCatalog.GetInfo((HotkeyKey)9999),
            "GetInfo muss für unbekannte Tasten fehlschlagen.");
    }

    public static void AppSettings_NormalizesInvalidValues()
    {
        AppSettings defaults = AppSettings.Default.Normalize();
        Check.Equal(HotkeyGesture.Default, defaults.Hotkey, "Standard-Hotkey muss Strg+Alt+S sein.");
        Check.Equal(CaptureTarget.Region, defaults.CaptureTarget, "Standardmodus muss Bereich sein.");
        Check.Equal(0, defaults.CaptureDelaySeconds, "Standardverzögerung muss 0 sein.");
        Check.False(defaults.IncludeCursor, "Mauszeiger darf standardmäßig nicht mit aufgenommen werden.");
        Check.True(defaults.AutomaticUpdateCheck, "Automatische Update-Prüfung muss standardmäßig aktiv sein.");
        Check.Equal(AppSettings.DefaultStyleColor, defaults.StyleColor, "Standardfarbe muss Rot sein.");
        Check.Equal(4.0, defaults.StrokeThickness, "Standard-Linienstärke muss 4 sein.");
        Check.Equal(24.0, defaults.FontSize, "Standard-Schriftgröße muss 24 sein.");
        Check.Equal(1240.0, defaults.WindowWidth, "Standard-Fensterbreite muss 1240 sein.");
        Check.Equal(800.0, defaults.WindowHeight, "Standard-Fensterhöhe muss 800 sein.");

        var invalid = new AppSettings
        {
            SchemaVersion = 7,
            Hotkey = new HotkeyGesture(HotkeyModifiers.None, HotkeyKey.S),
            CaptureTarget = (CaptureTarget)42,
            CaptureDelaySeconds = 7,
            LastDirectory = "   ",
            StyleColor = new ArgbColor(0, 10, 20, 30),
            StrokeThickness = 5,
            FontSize = 30,
            WindowWidth = 100,
            WindowHeight = double.NaN,
        };
        AppSettings normalized = invalid.Normalize();
        Check.Equal(AppSettings.CurrentSchemaVersion, normalized.SchemaVersion, "Schema-Version muss auf die aktuelle Version normalisiert werden.");
        Check.Equal(HotkeyGesture.Default, normalized.Hotkey, "Ungültiger Hotkey muss auf den Standard fallen.");
        Check.Equal(CaptureTarget.Region, normalized.CaptureTarget, "Ungültiger Aufnahmemodus muss auf Bereich fallen.");
        Check.Equal(0, normalized.CaptureDelaySeconds, "Nicht angebotene Verzögerung muss auf 0 fallen.");
        Check.Equal<string?>(null, normalized.LastDirectory, "Leerer Ordnerpfad muss zu null werden.");
        Check.Equal(AppSettings.DefaultStyleColor, normalized.StyleColor, "Transparente Farbe muss auf den Standard fallen.");
        Check.Equal(4.0, normalized.StrokeThickness, "Nicht angebotene Linienstärke muss auf 4 fallen.");
        Check.Equal(24.0, normalized.FontSize, "Nicht angebotene Schriftgröße muss auf 24 fallen.");
        Check.Equal(1240.0, normalized.WindowWidth, "Zu kleine Fensterbreite muss auf den Standard fallen.");
        Check.Equal(800.0, normalized.WindowHeight, "NaN-Fensterhöhe muss auf den Standard fallen.");

        var valid = new AppSettings
        {
            Hotkey = new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, HotkeyKey.F9),
            CaptureTarget = CaptureTarget.Window,
            CaptureDelaySeconds = 5,
            IncludeCursor = true,
            AutomaticUpdateCheck = false,
            LastDirectory = "  C:\\Temp\\Bilder  ",
            StyleColor = new ArgbColor(255, 0x1E, 0x88, 0xE5),
            StrokeThickness = 6,
            FontSize = 32,
            WindowWidth = 1600,
            WindowHeight = 1000,
            WindowMaximized = true,
        };
        AppSettings kept = valid.Normalize();
        Check.Equal(valid with { LastDirectory = "C:\\Temp\\Bilder" }, kept, "Gültige Werte müssen erhalten bleiben (Ordner getrimmt).");
    }

    public static void SettingsStore_RoundTripsAndHandlesBrokenFiles(string outputDirectory)
    {
        string root = Path.Combine(outputDirectory, "settings-test");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);
        string filePath = Path.Combine(root, "nested", "settings.json");
        var store = new SettingsStore(filePath);

        SettingsLoadResult missing = store.Load();
        Check.Equal(AppSettings.Default, missing.Settings, "Fehlende Datei muss Standardwerte liefern.");
        Check.Equal<string?>(null, missing.Warning, "Fehlende Datei ist kein Warnfall.");

        var expected = new AppSettings
        {
            Hotkey = new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, HotkeyKey.F12),
            CaptureTarget = CaptureTarget.Window,
            CaptureDelaySeconds = 10,
            IncludeCursor = true,
            AutomaticUpdateCheck = false,
            LastDirectory = root,
            StyleColor = new ArgbColor(255, 0x1E, 0x88, 0xE5),
            StrokeThickness = 8,
            FontSize = 48,
            WindowWidth = 1500,
            WindowHeight = 950,
            WindowMaximized = true,
        };

        SettingsSaveResult save = store.Save(expected);
        Check.True(save.Success, $"Speichern muss erfolgreich sein ({save.Error}).");
        Check.True(File.Exists(filePath), "Einstellungsdatei muss angelegt worden sein.");
        string json = File.ReadAllText(filePath);
        Check.True(json.Contains("\"HotkeyKey\": \"F12\"", StringComparison.Ordinal), "JSON muss die Hotkey-Taste lesbar enthalten.");
        Check.True(json.Contains("\"CaptureTarget\": \"Window\"", StringComparison.Ordinal), "JSON muss den Aufnahmemodus lesbar enthalten.");
        Check.True(json.Contains("\"IncludeCursor\": true", StringComparison.Ordinal), "JSON muss die Mauszeiger-Option lesbar enthalten.");
        Check.True(json.Contains("\"AutomaticUpdateCheck\": false", StringComparison.Ordinal), "JSON muss die Update-Option lesbar enthalten.");

        SettingsLoadResult loaded = store.Load();
        Check.Equal<string?>(null, loaded.Warning, "Gültige Datei darf keine Warnung erzeugen.");
        Check.Equal(expected, loaded.Settings, "Gespeicherte Einstellungen müssen exakt zurückgelesen werden.");
        Check.False(Directory.EnumerateFiles(Path.GetDirectoryName(filePath)!, "*.tmp").Any(), "Nach dem Speichern dürfen keine temporären Dateien bleiben.");

        // Beschädigtes JSON: Standardwerte plus Warnung, keine Ausnahme.
        File.WriteAllText(filePath, "{ das ist kein JSON");
        SettingsLoadResult broken = store.Load();
        Check.Equal(AppSettings.Default, broken.Settings, "Beschädigte Datei muss Standardwerte liefern.");
        Check.True(broken.Warning is not null && broken.Warning.Contains("gelesen", StringComparison.Ordinal), "Beschädigte Datei muss eine Warnung liefern.");

        // Leere Datei.
        File.WriteAllText(filePath, "   \r\n");
        SettingsLoadResult empty = store.Load();
        Check.True(empty.Warning is not null && empty.Warning.Contains("leer", StringComparison.Ordinal), "Leere Datei muss eine Warnung liefern.");
        Check.Equal(AppSettings.Default, empty.Settings, "Leere Datei muss Standardwerte liefern.");

        // Neuere Schema-Version wird nicht interpretiert.
        File.WriteAllText(filePath, "{\"schemaVersion\": 2, \"hotkeyKey\": \"F9\"}");
        SettingsLoadResult future = store.Load();
        Check.Equal(AppSettings.Default, future.Settings, "Zukünftige Schema-Version muss Standardwerte liefern.");
        Check.True(future.Warning is not null && future.Warning.Contains("neueren", StringComparison.Ordinal), "Zukünftige Schema-Version muss eine Warnung liefern.");

        // Einzelne ungültige Werte werden ersetzt und gemeldet.
        File.WriteAllText(
            filePath,
            "{\"schemaVersion\": 1, \"hotkeyModifiers\": \"None\", \"hotkeyKey\": \"S\", \"captureDelaySeconds\": 99, \"strokeThickness\": 5, \"fontSize\": 24, \"windowWidth\": 1240, \"windowHeight\": 800, \"styleColor\": \"#FFE53935\"}");
        SettingsLoadResult partiallyInvalid = store.Load();
        Check.True(partiallyInvalid.Warning is not null && partiallyInvalid.Warning.Contains("ungültig", StringComparison.Ordinal),
            "Ungültige Einzelwerte müssen eine Warnung erzeugen.");
        Check.Equal(HotkeyGesture.Default, partiallyInvalid.Settings.Hotkey, "Ungültiger Hotkey in Datei muss auf den Standard fallen.");
        Check.Equal(0, partiallyInvalid.Settings.CaptureDelaySeconds, "Ungültige Verzögerung in Datei muss auf 0 fallen.");
        Check.Equal(4.0, partiallyInvalid.Settings.StrokeThickness, "Ungültige Linienstärke in Datei muss auf 4 fallen.");

        // Fehlende Eigenschaften werden mit Standardwerten ergänzt (Vorwärts-/Rückwärtskompatibilität).
        File.WriteAllText(filePath, "{\"hotkeyKey\": \"F9\", \"windowMaximized\": true}");
        SettingsLoadResult partial = store.Load();
        Check.Equal(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeyKey.F9), partial.Settings.Hotkey,
            "Vorhandene Hotkey-Taste muss mit Standardmodifikatoren kombiniert werden.");
        Check.True(partial.Settings.WindowMaximized, "Vorhandenes Fenster-Flag muss übernommen werden.");
        Check.Equal(CaptureTarget.Region, partial.Settings.CaptureTarget, "Fehlender Aufnahmemodus muss Bereich sein.");
        Check.False(partial.Settings.IncludeCursor, "Fehlende Mauszeiger-Option muss deaktiviert sein.");
        Check.True(partial.Settings.AutomaticUpdateCheck, "Fehlende Update-Option muss in älteren Dateien aktiv sein.");

        // Auch kleingeschriebene Update-Option aus von Hand bearbeiteten Dateien wird übernommen.
        File.WriteAllText(filePath, "{\"hotkeyKey\": \"F9\", \"automaticUpdateCheck\": false}");
        SettingsLoadResult updateDisabled = store.Load();
        Check.Equal<string?>(null, updateDisabled.Warning, "Gültige Update-Option darf keine Warnung erzeugen.");
        Check.False(updateDisabled.Settings.AutomaticUpdateCheck, "Deaktivierte Update-Option muss übernommen werden.");

        // Schreibfehler (Ziel ist ein Verzeichnis) dürfen nicht als Ausnahme entweichen.
        string directoryAsFile = Path.Combine(root, "ist-ein-ordner");
        Directory.CreateDirectory(directoryAsFile);
        var failingStore = new SettingsStore(directoryAsFile);
        SettingsSaveResult failed = failingStore.Save(expected);
        Check.False(failed.Success, "Speichern auf ein Verzeichnis muss fehlschlagen.");
        Check.True(failed.Error is not null, "Fehlgeschlagenes Speichern muss eine Fehlermeldung liefern.");
        Check.False(Directory.EnumerateFiles(root, "*.tmp").Any(), "Auch nach einem Fehler dürfen keine temporären Dateien bleiben.");
    }
}
