using System.Globalization;

namespace ShotDesk.Core;

/// <summary>
/// Dreiteilige Softwareversion (Major.Minor.Patch) für Update-Vergleiche.
/// Release-Tags wie <c>v0.4.0</c>, Build-Metadaten (<c>0.4.0+abc</c>) und
/// Vorab-Kennungen (<c>0.4.0-rc.1</c>) werden akzeptiert; verglichen wird
/// ausschließlich der numerische Kern.
/// </summary>
public readonly record struct SoftwareVersion(int Major, int Minor, int Patch) : IComparable<SoftwareVersion>
{
    /// <summary>Parst eine Version und wirft bei ungültiger Eingabe eine <see cref="FormatException"/>.</summary>
    public static SoftwareVersion Parse(string? text)
    {
        if (!TryParse(text, out SoftwareVersion version))
        {
            throw new FormatException($"„{text}“ ist keine gültige Softwareversion.");
        }

        return version;
    }

    /// <summary>
    /// Parst eine Version mit genau drei numerischen Teilen. Ein führendes <c>v</c>/<c>V</c>
    /// sowie alles ab dem ersten <c>+</c> oder <c>-</c> wird ignoriert.
    /// </summary>
    public static bool TryParse(string? text, out SoftwareVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        if (trimmed.Length > 0 && (trimmed[0] == 'v' || trimmed[0] == 'V'))
        {
            trimmed = trimmed[1..];
        }

        int suffixIndex = trimmed.IndexOfAny(['+', '-']);
        if (suffixIndex >= 0)
        {
            trimmed = trimmed[..suffixIndex];
        }

        string[] parts = trimmed.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        if (!TryParsePart(parts[0], out int major) ||
            !TryParsePart(parts[1], out int minor) ||
            !TryParsePart(parts[2], out int patch))
        {
            return false;
        }

        version = new SoftwareVersion(major, minor, patch);
        return true;
    }

    public int CompareTo(SoftwareVersion other)
    {
        int result = Major.CompareTo(other.Major);
        if (result != 0)
        {
            return result;
        }

        result = Minor.CompareTo(other.Minor);
        return result != 0 ? result : Patch.CompareTo(other.Patch);
    }

    public static bool operator <(SoftwareVersion left, SoftwareVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(SoftwareVersion left, SoftwareVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(SoftwareVersion left, SoftwareVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SoftwareVersion left, SoftwareVersion right) => left.CompareTo(right) >= 0;

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
    }

    private static bool TryParsePart(string part, out int value)
    {
        value = 0;
        if (part.Length == 0)
        {
            return false;
        }

        foreach (char character in part)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
