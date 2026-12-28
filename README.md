# ShotDesk 0.1.0

Kostenloser Screenshot-Editor für Windows – der erste, bewusst klar abgegrenzte Schritt
zu einer langfristigen Snagit-Alternative. ShotDesk 0.1 konzentriert sich auf einen
vollständigen, stabilen Kern: **Bildschirm aufnehmen → Bereich auswählen → im Editor
mit Pfeilen, Rechtecken und Text kommentieren → als PNG speichern oder in die
Zwischenablage kopieren.**

Geschrieben in C# mit WPF auf **.NET 10** – ohne externe NuGet-Abhängigkeiten, ohne
Konto, ohne Telemetrie und ohne Netzwerkzugriff zur Laufzeit. Lizenz: MIT.

---

## Funktionen in Version 0.1

### Aufnahme
- Bildschirmaufnahme des gesamten virtuellen Desktops (alle Monitore) per GDI-`BitBlt`.
- Bereichsauswahl in einem randlosen, obersten Überlagerungsfenster: abgedunkelter
  Desktop, live angezeigte Auswahlgröße in Pixeln, **Esc** oder **Rechtsklick** bricht ab.
- Sehr kleine Auswahlflächen (< 2 × 2 px) werden verworfen, statt einen leeren
  Screenshot zu öffnen.
- Globaler Hotkey **Strg+Alt+S** (bewusst nicht Strg+Shift+S, um „Speichern unter“
  anderer Programme nicht zu kapern). Ist der Hotkey bereits belegt, startet ShotDesk
  normal und weist in der Statusleiste darauf hin; die Schaltfläche „Aufnehmen“ und
  der lokale Hotkey innerhalb des Fensters funktionieren weiterhin.

### Editor
- **Pfeil**, **Rechteck** und **Text** als Annotationen; **Auswahl** zum Anklicken und
  Verschieben.
- **Umschalt** beim Ziehen rastet Pfeile auf 45°-Schritte und erzwingt bei Rechtecken
  ein Quadrat.
- **Text**: Klick auf die Zeichenfläche öffnet ein Inline-Eingabefeld an der Position.
  **Enter** übernimmt, **Umschalt+Enter** erzeugt einen Zeilenumbruch, **Esc** verwirft.
  Ein Klick auf eine Schaltfläche oder auf die Zeichenfläche außerhalb des Eingabefelds
  übernimmt den Text ebenfalls automatisch.
- **Stil**: 8 Farben, Linienstärken 2/3/4/6/8 px, Schriftgrößen 16/20/24/32/40/48 px.
  Die Einstellung gilt für neue Annotationen; wird eine vorhandene Annotation
  ausgewählt, übernimmt die Werkzeugleiste deren Stil und Änderungen wirken sofort
  auf die Auswahl.
- **Rückgängig / Wiederholen** mit Historie von bis zu 100 Schritten.
- **Löschen** der ausgewählten Annotation per Schaltfläche oder **Entf**.
- **Zoom** von 10 % bis 800 %: Presets über die Schaltflächen, „Einpassen“ (nie über
  100 %), Strg+Mausrad sowie Tastenkürzel.
- **Ungespeichert-Hinweis** in der Werkzeugleiste und im Fenstertitel; beim Schließen
  und vor einer neuen Aufnahme wird nachgefragt, bevor Änderungen verloren gehen.

### Ausgabe
- **Als PNG speichern** über den Windows-Dateidialog. Geschrieben wird atomar über
  eine temporäre Datei im Zielordner; ein Fehler kann keine beschädigte Zieldatei
  hinterlassen. Vorhandene Dateien werden nach Rückfrage überschrieben.
- **In die Zwischenablage kopieren** mit Wiederholungsversuchen, falls ein anderes
  Programm die Zwischenablage kurzzeitig sperrt, und `Clipboard.Flush()`, damit das
  Bild auch nach dem Beenden von ShotDesk verfügbar bleibt.
- Export und Zwischenablage laufen über einen eigenen **Software-Rasterizer**
  (`SoftwareCompositor`), der weder GPU noch aktive WPF-Rendering-Pipeline benötigt.
  Das Ergebnis ist pixelgenau und entspricht der Vorschau (gleiche Schriftmetriken
  über `FormattedText.BuildGeometry`).

### Anwendung
- Einzelinstanz-Schutz (wegen des globalen Hotkeys).
- Dunkles, deutschsprachiges UI mit Icon, das per Skript erzeugt wird.
- Abgefangene UI-Ausnahmen mit verständlicher Meldung statt stillem Absturz.

---

## Installation und Start

Fertige Downloads stehen auf der [Releases-Seite](https://github.com/paulpf/ShotDesk/releases)
(z. B. `v0.1.0` mit Installer und portabler EXE). Wer selbst baut, findet die Artefakte
anschließend hier:

| Artefakt | Pfad | Hinweis |
| --- | --- | --- |
| Installer | `artifacts\installer\ShotDesk-Setup-0.1.0.exe` | Inno Setup, ca. 57 MB, Installation pro Benutzer **ohne Administratorrechte** |
| Portable EXE | `artifacts\publish\win-x64\ShotDesk.exe` | Self-Contained-Single-File, ca. 62 MB, keine .NET-Installation nötig |

Der Installer legt Startmenü-Verknüpfung, optional eine Desktop-Verknüpfung und einen
Uninstaller an. Standardziel ist `%LOCALAPPDATA%\Programs\ShotDesk`.

**Voraussetzungen:** Windows 10 ab Version 22H2 (Build 19045) oder Windows 11, 64-Bit (x64).
Weitere Laufzeitabhängigkeiten bestehen nicht.

> **Hinweis zur Code-Signierung:** Der Installer und die EXE sind nicht signiert.
> Windows SmartScreen kann deshalb beim ersten Start warnen.

---

## Bedienung und Tastenkürzel

| Kürzel | Aktion |
| --- | --- |
| `Strg+Alt+S` | Bildschirmbereich aufnehmen (global; im Fenster auch als lokaler Fallback) |
| `Strg+S` | Als PNG speichern |
| `Strg+C` | Screenshot in die Zwischenablage kopieren |
| `Strg+Z` | Rückgängig |
| `Strg+Y` oder `Strg+Umschalt+Z` | Wiederholen |
| `Entf` | Ausgewählte Annotation löschen |
| `Esc` | Zeichnen abbrechen, Auswahl aufheben (im Textfeld: Eingabe verwerfen) |
| `Strg++` / `Strg+−` | Vergrößern / Verkleinern |
| `Strg+0` | Bild einpassen |
| `Strg+1` | Zoom 100 % |
| `Strg+Mausrad` | Zoomen |
| `Umschalt` beim Ziehen | Pfeil auf 45°-Schritte rasten, Rechteck als Quadrat |

Solange das Text-Eingabefeld offen ist, gehören die Bearbeitungskürzel (Strg+Z, Strg+C,
Entf usw.) dem Textfeld selbst; **Enter** übernimmt den Text, **Esc** verwirft ihn.
**Strg+Alt+S** zum Aufnehmen funktioniert auch während einer Texteingabe und übernimmt
den eingegebenen Text zuvor.

Maus:
- **Auswahlwerkzeug:** Klick auf eine Annotation wählt sie aus; Ziehen verschiebt sie
  innerhalb der Bildgrenzen. Klick auf leere Fläche hebt die Auswahl auf.
- **Pfeil / Rechteck:** Mit gedrückter linker Maustaste aufziehen. Rechte Maustaste
  bricht eine laufende Geste ab.
- **Text:** Auf die gewünschte Position klicken und tippen. Klick auf eine andere Stelle
  der Zeichenfläche übernimmt den Text und beginnt an der neuen Position eine weitere
  Texteingabe (im Textwerkzeug).
- **Aufnahme-Overlay:** Linke Maustaste aufziehen und loslassen; Rechtsklick oder Esc
  bricht die Aufnahme ab, ohne den aktuellen Screenshot zu verändern.

---

## Build aus dem Quellcode

### Voraussetzungen für die Entwicklung
- Windows 10 (22H2+) oder Windows 11, x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (getestet mit 10.0.401)
- Optional für den Installer: [Inno Setup 6](https://jrsoftware.org/isinfo.php)
  (getestet mit 6.7.3), z. B.:
  ```powershell
  winget install --id JRSoftware.InnoSetup --exact --silent --accept-package-agreements --accept-source-agreements
  ```
- Inno Setup muss nicht im `PATH` liegen; `build.ps1` findet es auch unter
  `%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe` bzw. in den üblichen
  `Program Files`-Ordnern.

### Ein-Befehl-Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Ablauf des Skripts:
1. Prüft Windows und .NET-10-SDK.
2. `dotnet restore` und `dotnet build` der Solution in `Release`.
3. Führt die Verifikationssuite aus (`tests\ShotDesk.Verification`) und bricht bei
   Fehlern ab. Protokoll: `artifacts\verification\log.txt`.
4. Veröffentlicht die App self-contained als Single-File-EXE nach
   `artifacts\publish\win-x64`.
5. Erstellt mit Inno Setup den Installer unter `artifacts\installer`. Fehlt ISCC,
   läuft der Build mit einer Warnung durch (mit `-RequireInstaller` bricht er ab).

Parameter:

| Parameter | Bedeutung |
| --- | --- |
| `-Configuration Debug\|Release` | Build-Konfiguration (Standard: `Release`) |
| `-Version x.y.z` | Version für Publish und Installer (Standard: `0.1.0`) |
| `-SkipTests` | Verifikationssuite überspringen |
| `-SkipInstaller` | Keinen Installer erzeugen |
| `-RequireInstaller` | Fehler, wenn Inno Setup nicht gefunden wird |

### Manuelle Schritte

```powershell
dotnet build .\ShotDesk.sln -c Release
dotnet run --project .\tests\ShotDesk.Verification\ShotDesk.Verification.csproj -c Release -- --output .\artifacts\verification
dotnet publish .\src\ShotDesk.App\ShotDesk.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
  -p:Version=0.1.0 -o .\artifacts\publish\win-x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.1.0 .\installer\ShotDesk.iss
```

### App-Icon neu erzeugen (optional)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Generate-AppIcon.ps1
```

Das Skript schreibt `src\ShotDesk.App\Assets\app.ico` mit neun Auflösungen (16–256 px).

---

## Projektstruktur

```
ShotDesk.sln
build.ps1                        Ein-Befehl-Build (Restore, Build, Tests, Publish, Installer)
LICENSE                          MIT-Lizenz
README.md
src/
  ShotDesk.Core/                 Plattformunabhängige Kernlogik (net10.0, keine UI-Abhängigkeiten)
    Primitives.cs                PointD, RectD, ArgbColor
    Annotations.cs               Unveränderliche Records: ArrowAnnotation, RectangleAnnotation, TextAnnotation
    Geometry.cs                  Pfeilspitzen, Abstandsberechnung, Winkel-/Quadratrastung
    PixelRect.cs                 Umrechnung einer Auswahl in ganzzahlige, begrenzte Bildpixel
    AnnotationDocument.cs        Annotationen + Undo/Redo-Historie (max. 100 Schritte)
  ShotDesk.App/                  WPF-Anwendung (net10.0-windows)
    App.xaml(.cs)                Dunkles Theme, Start, Einzelinstanz, Fehlerbehandlung
    MainWindow.xaml(.cs)         Hauptfenster: Aufnahmeablauf, Werkzeugleiste, Speichern, Zoom, Hotkey
    Capture/                     Auswahl-Overlay (Fenster + Zeichenfläche)
    Editor/                      EditorView (Vorschau, Mausgesten, Textfeld, Auswahl), EditorTool
    Rendering/                   AnnotationRenderer (Vorschau), SoftwareCompositor (Export)
    Services/                    ScreenCapturer, BitmapOperations, ClipboardService, NativeMethods
    Assets/app.ico               App-Icon
tests/
  ShotDesk.Verification/         Abhängigkeitsfreier Testläufer (Konsolen-EXE, eigener STA-Thread)
    CoreTests.cs                 Kernlogik-Tests
    IntegrationTests.cs          Rendering, PNG, Aufnahme, Zwischenablage
    UiTests.cs                   Oberflächennaher Workflow des Hauptfensters
installer/ShotDesk.iss           Inno-Setup-Skript
tools/
  Generate-AppIcon.ps1           Erzeugt das App-Icon
  Capture-WindowScreenshot.ps1   Diagnosehilfe: nimmt ein Fenster per PrintWindow auf
docs/
  ARCHITEKTUR.md                 Aufbau, Entscheidungen, Erweiterungspunkte
  VERIFIKATION.md                Testumfang, Ergebnisse und Grenzen der Prüfung
```

---

## Tests

Die Verifikationssuite ist ein eigenständiges Konsolenprojekt ohne Test-Framework
und ohne NuGet-Pakete. Jeder Test wird einzeln ausgeführt und protokolliert; der
Exitcode ist 0 nur, wenn kein Test fehlschlägt. Tests, die in der aktuellen Umgebung
prinzipbedingt nicht ausführbar sind (z. B. echte Bildschirmaufnahme in einer
getrennten RDP-Sitzung), werden als **ÜBERSPRUNGEN** mit Begründung ausgewiesen und
nicht als bestanden gezählt.

Abgedeckt sind u. a.:
- Geometrie, Farb-Parsing, Auswahlrundung, Pfeilberechnung, Undo/Redo inkl. Historienlimit.
- Pixelgenaue Komposition von Pfeil, Rechteck und Text (einschließlich Schriftumrissen).
- Zuschneiden, atomares PNG-Speichern, Überschreiben, PNG-Roundtrip.
- Normalisierung der GDI-Aufnahme zu deckendem Pbgra32.
- Zwischenablage-Roundtrip mit echtem `Clipboard`.
- Oberflächennaher Workflow des echten Hauptfensters: Laden, Zoom, Werkzeug-/Stilwahl,
  Textwerkzeug, Auswahl/Trefferprüfung, Löschen, Undo/Redo, Kopieren, Speichern, Reset.

Der letzte Prüfbericht mit Umgebung, Ergebnissen und der Liste dessen, was in dieser
Umgebung **nicht** ausgeführt werden konnte, steht in [`docs/VERIFIKATION.md`](docs/VERIFIKATION.md).

Kurzfassung des letzten Laufs (Release-Build, 2026-12-28, getrennte RDP-Sitzung):
**12 bestanden, 0 fehlgeschlagen, 1 übersprungen** (echte Desktopaufnahme).
Der Installer wurde zusätzlich still in den Standardpfad installiert, die installierte
App gestartet und alles wieder deinstalliert.

---

## Bekannte Einschränkungen von Version 0.1

ShotDesk 0.1 ist bewusst ein schlanker, stabiler Kern. Folgendes ist **noch nicht**
enthalten bzw. bekannt:

- **Aufnahme:** nur gesamter virtueller Desktop + Rechteckauswahl; keine Einzelfenster-,
  Scroll- oder verzögerte Aufnahme, kein Freihand-Aufnahmemodus.
- **Werkzeuge:** nur Pfeil, Rechteck, Text. Keine Linien, Ellipsen, Freihandstriche,
  Unschärfe/Mosaik, Nummerierungen oder Sprechblasen.
- **Bearbeitung:** Annotationen lassen sich verschieben und löschen, aber nicht in der
  Größe ändern oder drehen. Es gibt keine Textnachbearbeitung nach dem Übernehmen.
- **Stile:** feste Farbpalette und feste Größen-Presets; keine freie Farbwahl (Hex/Picker),
  keine eigene Schriftart oder Fettschreibung.
- **Dateien:** kein „Öffnen“ bestehender Bilder, keine mehrere Dokumente/Tabs, keine
  Projektdatei mit editierbaren Annotationen. Gespeichert wird ausschließlich das
  zusammengesetzte PNG; jedes Speichern öffnet den Dateidialog.
- **Einstellungen:** keine Persistenz von Fenstergröße, Zoom, zuletzt verwendetem Ordner
  oder Werkzeugstil über Sitzungen hinweg.
- **Hotkey:** fest auf Strg+Alt+S, nicht konfigurierbar.
- **Aufnahme in getrennten Sitzungen:** GDI-`BitBlt` benötigt einen aktiven
  Eingabe-Desktop. In einer getrennten (disconnected) RDP-Sitzung oder ohne angemeldeten
  Desktop schlägt die Aufnahme fehl; ShotDesk meldet das als Fehler und bleibt offen.
- **Mehrere Monitore mit unterschiedlicher DPI:** Das Overlay setzt physische Grenzen
  und korrigiert DPI-Wechsel; dieses Szenario wurde mangels Multi-Monitor-Umgebung
  nicht praktisch geprüft.
- **Plattform:** nur Windows x64; keine ARM64-Variante, nur deutsche Oberfläche.
- **Signierung/Verteilung:** keine Code-Signierung, keine automatische Aktualisierung,
  kein Microsoft-Store-Paket.
- **Barrierefreiheit:** grundlegende Automatisierungsnamen sind gesetzt, aber
  Bildschirmleser-Unterstützung und vollständige Tastaturbedienung der Zeichenfläche
  sind nicht systematisch geprüft.

---

## Roadmap (nach 0.1)

1. **Aufnahme ausbauen:** Fensteraufnahme, verzögerte Aufnahme, konfigurierbarer Hotkey,
   Aufnahmeeinstellungen (Mauszeiger ein/aus).
2. **Editor ausbauen:** weitere Werkzeuge (Linie, Ellipse, Freihand, Unschärfe/Mosaik,
   Schrittnummern), Größenänderung per Griffen, freie Farbwahl, Schriftwahl,
   nachträgliches Bearbeiten von Text.
3. **Workflow:** Datei öffnen, mehrere Dokumente, „Speichern“ ohne erneuten Dialog,
   Zwischenablage direkt als Bild öffnen, zuletzt verwendete Einstellungen speichern.
4. **Qualität:** Tests in aktiver Desktop-Sitzung (echte Mausgesten, Multi-Monitor/DPI),
   Code-Signierung, ARM64, englische Übersetzung, Barrierefreiheit.

---

## Lizenz

MIT – siehe [`LICENSE`](LICENSE). Zur Laufzeit werden keine Drittanbieter-Bibliotheken
verwendet; Inno Setup wird ausschließlich zum Erstellen des Installers benötigt.
