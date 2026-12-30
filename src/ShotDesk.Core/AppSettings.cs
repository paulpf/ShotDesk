namespace ShotDesk.Core;

/// <summary>Art der Aufnahme, die Schaltfläche und Hotkey auslösen.</summary>
public enum CaptureTarget
{
    Region,
    Window,
}

/// <summary>
/// Persistente Benutzereinstellungen. Die Klasse ist unveränderlich; Änderungen
/// entstehen über <c>with</c>. <see cref="Normalize"/> ersetzt fehlende oder
/// ungültige Werte zuverlässig durch Standardwerte, sodass beschädigte oder von
/// Hand bearbeitete Einstellungsdateien die Anwendung nie in einen ungültigen
/// Zustand versetzen.
/// </summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public const double MinWindowWidth = 1040;
    public const double MinWindowHeight = 660;
    public const double MaxWindowExtent = 10000;
    public const double DefaultWindowWidth = 1240;
    public const double DefaultWindowHeight = 800;

    public static readonly int[] AllowedCaptureDelays = [0, 3, 5, 10];
    public static readonly double[] AllowedStrokeThicknesses = [2, 3, 4, 6, 8];
    public static readonly double[] AllowedFontSizes = [16, 20, 24, 32, 40, 48];
    public static readonly ArgbColor DefaultStyleColor = new(255, 229, 57, 53);

    public static AppSettings Default => new();

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public HotkeyGesture Hotkey { get; init; } = HotkeyGesture.Default;

    public CaptureTarget CaptureTarget { get; init; } = CaptureTarget.Region;

    public int CaptureDelaySeconds { get; init; }

    /// <summary>Zeichnet den Mauszeiger an seiner Position beim Auslösen der Aufnahme mit ins Bild.</summary>
    public bool IncludeCursor { get; init; }

    /// <summary>
    /// Sucht beim Start automatisch nach Updates. Die manuelle Suche bleibt unabhängig
    /// davon jederzeit möglich; bei <c>false</c> findet vor der manuellen Suche kein
    /// Netzwerkzugriff statt.
    /// </summary>
    public bool AutomaticUpdateCheck { get; init; } = true;

    /// <summary>Zuletzt verwendeter Speicherordner; wird beim Start nur genutzt, wenn er existiert.</summary>
    public string? LastDirectory { get; init; }

    public ArgbColor StyleColor { get; init; } = DefaultStyleColor;

    public double StrokeThickness { get; init; } = 4;

    public double FontSize { get; init; } = 24;

    public double WindowWidth { get; init; } = DefaultWindowWidth;

    public double WindowHeight { get; init; } = DefaultWindowHeight;

    public bool WindowMaximized { get; init; }

    /// <summary>Liefert eine Einstellungsinstanz, in der jeder Wert gültig ist.</summary>
    public AppSettings Normalize()
    {
        HotkeyGesture hotkey = Hotkey.IsValid ? Hotkey : HotkeyGesture.Default;

        CaptureTarget target = Enum.IsDefined(CaptureTarget)
            ? CaptureTarget
            : ShotDesk.Core.CaptureTarget.Region;

        int delay = AllowedCaptureDelays.Contains(CaptureDelaySeconds) ? CaptureDelaySeconds : 0;

        string? lastDirectory = string.IsNullOrWhiteSpace(LastDirectory) ? null : LastDirectory.Trim();

        ArgbColor color = StyleColor.A == 255 ? StyleColor : DefaultStyleColor;

        double strokeThickness = IsAllowed(AllowedStrokeThicknesses, StrokeThickness) ? StrokeThickness : 4;
        double fontSize = IsAllowed(AllowedFontSizes, FontSize) ? FontSize : 24;

        double windowWidth = IsInRange(WindowWidth, MinWindowWidth, MaxWindowExtent)
            ? WindowWidth
            : DefaultWindowWidth;
        double windowHeight = IsInRange(WindowHeight, MinWindowHeight, MaxWindowExtent)
            ? WindowHeight
            : DefaultWindowHeight;

        return this with
        {
            SchemaVersion = CurrentSchemaVersion,
            Hotkey = hotkey,
            CaptureTarget = target,
            CaptureDelaySeconds = delay,
            LastDirectory = lastDirectory,
            StyleColor = color,
            StrokeThickness = strokeThickness,
            FontSize = fontSize,
            WindowWidth = windowWidth,
            WindowHeight = windowHeight,
        };
    }

    private static bool IsAllowed(double[] allowed, double value)
    {
        foreach (double candidate in allowed)
        {
            if (candidate == value)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInRange(double value, double minimum, double maximum)
    {
        return double.IsFinite(value) && value >= minimum && value <= maximum;
    }
}
