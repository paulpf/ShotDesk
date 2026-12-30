namespace ShotDesk.App.Services;

/// <summary>
/// Hilfsfunktionen rund um die SHA-256-Prüfsumme von Release-Assets. Die API von
/// GitHub liefert die Prüfsumme als <c>digest</c>; als Rückfallebene (und für
/// ältere Releases) wird sie aus der Hash-Tabelle der Release-Notizen gelesen.
/// </summary>
public static class UpdateChecksum
{
    public const int Sha256HexLength = 64;

    /// <summary>Prüft, ob <paramref name="value"/> aus genau 64 Hex-Zeichen besteht.</summary>
    public static bool IsValidSha256(string? value)
    {
        return TryNormalizeSha256(value, out _);
    }

    /// <summary>Normalisiert eine SHA-256-Prüfsumme auf 64 kleingeschriebene Hex-Zeichen.</summary>
    public static bool TryNormalizeSha256(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (value is null)
        {
            return false;
        }

        string trimmed = value.Trim();
        if (trimmed.Length != Sha256HexLength)
        {
            return false;
        }

        foreach (char character in trimmed)
        {
            if (!IsHexDigit(character))
            {
                return false;
            }
        }

        normalized = trimmed.ToLowerInvariant();
        return true;
    }

    /// <summary>
    /// Liest die Prüfsumme aus dem GitHub-Feld <c>digest</c> (<c>sha256:&lt;hex&gt;</c>).
    /// Liefert <c>null</c>, wenn das Feld fehlt, ein anderes Verfahren nennt oder ungültig ist.
    /// </summary>
    public static string? ExtractFromDigest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest))
        {
            return null;
        }

        const string prefix = "sha256:";
        string trimmed = digest.Trim();
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return TryNormalizeSha256(trimmed[prefix.Length..], out string normalized) ? normalized : null;
    }

    /// <summary>
    /// Sucht in den Release-Notizen die Zeile mit dem Asset-Namen und liefert daraus
    /// das erste Token aus genau 64 Hex-Zeichen. Erwartet wird das Tabellenformat der
    /// ShotDesk-Release-Notizen (Asset-Name und Prüfsumme in derselben Zeile).
    /// </summary>
    public static string? ExtractFromReleaseNotes(string? releaseNotes, string? assetName)
    {
        if (string.IsNullOrWhiteSpace(releaseNotes) || string.IsNullOrWhiteSpace(assetName))
        {
            return null;
        }

        string name = assetName.Trim();
        string[] lines = releaseNotes.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string line in lines)
        {
            if (line.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            string? candidate = FindHexToken(line);
            if (candidate is not null)
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? FindHexToken(string line)
    {
        int index = 0;
        while (index < line.Length)
        {
            if (!IsHexDigit(line[index]))
            {
                index++;
                continue;
            }

            int start = index;
            while (index < line.Length && IsHexDigit(line[index]))
            {
                index++;
            }

            int length = index - start;
            if (length == Sha256HexLength)
            {
                return line.Substring(start, length).ToLowerInvariant();
            }
        }

        return null;
    }

    private static bool IsHexDigit(char character)
    {
        return character is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
    }
}
