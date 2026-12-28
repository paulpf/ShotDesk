namespace ShotDesk.Core;

/// <summary>Modifikatortasten eines globalen Hotkeys.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
}

/// <summary>Unterstützte Tasten für den Aufnahme-Hotkey.</summary>
public enum HotkeyKey
{
    A,
    B,
    C,
    D,
    E,
    F,
    G,
    H,
    I,
    J,
    K,
    L,
    M,
    N,
    O,
    P,
    Q,
    R,
    S,
    T,
    U,
    V,
    W,
    X,
    Y,
    Z,
    Number0,
    Number1,
    Number2,
    Number3,
    Number4,
    Number5,
    Number6,
    Number7,
    Number8,
    Number9,
    F1,
    F2,
    F3,
    F4,
    F5,
    F6,
    F7,
    F8,
    F9,
    F10,
    F11,
    F12,
    PrintScreen,
    Pause,
    Insert,
    Home,
    End,
}

/// <summary>Beschreibt eine unterstützte Hotkey-Taste samt Win32-Virtual-Key und Anzeigename.</summary>
public readonly record struct HotkeyKeyInfo(HotkeyKey Key, int VirtualKey, string DisplayName);

/// <summary>
/// Katalog der zulässigen Hotkey-Tasten. Die Virtual-Key-Codes entsprechen den
/// Win32-Konstanten, damit die Kernbibliothek unabhängig von WPF und P/Invoke bleibt.
/// </summary>
public static class HotkeyCatalog
{
    private static readonly HotkeyKeyInfo[] Entries = BuildEntries();

    public static IReadOnlyList<HotkeyKeyInfo> All => Entries;

    public static bool IsSupported(HotkeyKey key)
    {
        foreach (HotkeyKeyInfo info in Entries)
        {
            if (info.Key == key)
            {
                return true;
            }
        }

        return false;
    }

    public static HotkeyKeyInfo GetInfo(HotkeyKey key)
    {
        foreach (HotkeyKeyInfo info in Entries)
        {
            if (info.Key == key)
            {
                return info;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(key), key, "Die Taste wird für Hotkeys nicht unterstützt.");
    }

    private static HotkeyKeyInfo[] BuildEntries()
    {
        var entries = new List<HotkeyKeyInfo>();

        // A–Z (Virtual-Key-Codes 0x41–0x5A)
        for (int i = 0; i < 26; i++)
        {
            var key = (HotkeyKey)((int)HotkeyKey.A + i);
            entries.Add(new HotkeyKeyInfo(key, 0x41 + i, ((char)('A' + i)).ToString()));
        }

        // Ziffern 0–9 (Virtual-Key-Codes 0x30–0x39)
        for (int i = 0; i < 10; i++)
        {
            var key = (HotkeyKey)((int)HotkeyKey.Number0 + i);
            entries.Add(new HotkeyKeyInfo(key, 0x30 + i, i.ToString()));
        }

        // Funktionstasten F1–F12 (Virtual-Key-Codes 0x70–0x7B)
        for (int i = 0; i < 12; i++)
        {
            var key = (HotkeyKey)((int)HotkeyKey.F1 + i);
            entries.Add(new HotkeyKeyInfo(key, 0x70 + i, $"F{i + 1}"));
        }

        entries.Add(new HotkeyKeyInfo(HotkeyKey.PrintScreen, 0x2C, "Druck"));
        entries.Add(new HotkeyKeyInfo(HotkeyKey.Pause, 0x13, "Pause"));
        entries.Add(new HotkeyKeyInfo(HotkeyKey.Insert, 0x2D, "Einfg"));
        entries.Add(new HotkeyKeyInfo(HotkeyKey.Home, 0x24, "Pos1"));
        entries.Add(new HotkeyKeyInfo(HotkeyKey.End, 0x23, "Ende"));

        return entries.ToArray();
    }
}

/// <summary>
/// Systemweite Tastenkombination zum Starten einer Aufnahme. Gültig ist jede
/// Kombination aus mindestens einer Modifikatortaste (Strg, Alt, Umschalt) und
/// einer unterstützten Taste. Die Windows-Taste wird bewusst nicht verwendet, weil
/// sie vom Betriebssystem reserviert ist und RegisterHotKey sie nicht abbildet.
/// </summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, HotkeyKey Key)
{
    public static HotkeyGesture Default => new(HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeyKey.S);

    public bool IsValid =>
        (Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift)) != 0 &&
        (Modifiers & ~(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift)) == 0 &&
        HotkeyCatalog.IsSupported(Key);

    /// <summary>Win32-Virtual-Key-Code; 0 bei nicht unterstützter Taste.</summary>
    public int VirtualKey => HotkeyCatalog.IsSupported(Key) ? HotkeyCatalog.GetInfo(Key).VirtualKey : 0;

    /// <summary>Deutschsprachige Anzeige, z. B. <c>Strg+Alt+S</c>.</summary>
    public string DisplayName
    {
        get
        {
            var parts = new List<string>(4);
            if (Modifiers.HasFlag(HotkeyModifiers.Control))
            {
                parts.Add("Strg");
            }

            if (Modifiers.HasFlag(HotkeyModifiers.Alt))
            {
                parts.Add("Alt");
            }

            if (Modifiers.HasFlag(HotkeyModifiers.Shift))
            {
                parts.Add("Umschalt");
            }

            parts.Add(HotkeyCatalog.IsSupported(Key) ? HotkeyCatalog.GetInfo(Key).DisplayName : Key.ToString());
            return string.Join("+", parts);
        }
    }

    public override string ToString() => DisplayName;
}
