using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>
/// Tests rund um die Update-Funktion: Versionsvergleich, Prüfsummen, Abruf der
/// GitHub-Releases und Download. Alle Netzwerkfälle laufen gegen Attrappen, damit
/// die Verifikation nie auf das Internet angewiesen ist.
/// </summary>
internal static class UpdateTests
{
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
}
