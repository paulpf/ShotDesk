# ShotDesk 0.3.0

Kostenloser Screenshot-Editor für Windows – der nächste, bewusst klar abgegrenzte Schritt
zu einer langfristigen Snagit-Alternative. ShotDesk 0.3 baut auf dem stabilen Kern aus
Version 0.2 auf und ergänzt **Bilder öffnen und direkt speichern, eine optionale
Mauszeiger-Aufnahme, Größengriffe für ausgewählte Annotationen sowie die Werkzeuge Linie,
Ellipse und Nummerierung**.

Der Kern bleibt: **Bildschirm aufnehmen oder Bild öffnen → Bereich oder Fenster auswählen →
im Editor mit Pfeilen, Linien, Rechtecken, Ellipsen, Nummern und Text kommentieren → als PNG
speichern oder in die Zwischenablage kopieren.**

Geschrieben in C# mit WPF auf **.NET 10** – ohne externe NuGet-Abhängigkeiten, ohne
Konto, ohne Telemetrie und ohne Netzwerkzugriff zur Laufzeit. Lizenz: MIT.

---

## Funktionen in Version 0.3

### Aufnahme
- Bildschirmaufnahme des gesamten virtuellen Desktops (alle Monitore) per GDI-`BitBlt`.
  Das Ergebnis wird immer als deckendes `Pbgra32` normalisiert.
- **Bereichsaufnahme:** randloses, oberstes Überlagerungsfenster mit abgedunkeltem
  Desktop, live angezeigter Auswahlgröße in Pixeln; **Esc** oder **Rechtsklick** bricht ab.
  Sehr kleine Auswahlflächen (< 2 × 2 px) werden verworfen, statt einen leeren
  Screenshot zu öffnen.
- **Fensteraufnahme:** Der Modus „Fenster“ hebt im eingefrorenen Desktop das Fenster
  unter dem Mauszeiger mit Rahmen, Titel und Pixelmaßen hervor; ein Linksklick schneidet
  es zu. Die Fensterliste kommt aus `EnumWindows` in Z-Reihenfolge (oberstes zuerst) und
  nutzt die erweiterten DWM-Rahmengrenzen mit `GetWindowRect` als Rückfallebene.
  Eigene Fenster, unsichtbare, minimierte, „cloaked“ (z. B. andere virtuelle Desktops)
  und Shell-Fenster (Desktop, Taskleiste, Startmenü, Task-Ansicht usw.) werden
  ausgelassen; teilweise sichtbare Fenster werden auf den virtuellen Desktop
  zugeschnitten. **Esc** oder **Rechtsklick** bricht ab.
- **Mauszeiger (optional):** Die Checkbox **Mauszeiger** in der Kopfzeile ist standardmäßig
  aus und wird sofort beim Ändern gespeichert. Ist sie aktiv, zeichnet `ScreenCapturer` den
  sichtbaren Mauszeiger per `GetCursorInfo` und `DrawIconEx` an seiner Position in die
  Aufnahmefläche. Die Größe stammt aus den Cursor-Bitmaps (DPI-korrekt; monochrome Cursor
  werden berücksichtigt). Fehler beim Zeichnen brechen die Aufnahme nicht ab. Der Zeiger
  ist Teil des eingefrorenen Snapshots und erscheint daher auch in der Auswahlüberlagerung.
- **Verzögerte Aufnahme:** 0, 3, 5 oder 10 Sekunden. Nach dem Ausblenden des
  Hauptfensters erscheint mittig ein oberstes Countdown-Fenster mit Restsekunden;
  **Esc**, „Abbrechen“ oder das Schließen des Fensters bricht die Aufnahme ab. Nach
  Ablauf schließt sich das Countdown-Fenster, bevor der Desktop gelesen wird – es ist
  daher nie Teil des Screenshots. Modus und Verzögerung lassen sich direkt in der
  Kopfzeile umschalten.
- **Konfigurierbarer Hotkey:** Standard ist **Strg+Alt+S** (bewusst nicht
  Strg+Shift+S, um „Speichern unter“ anderer Programme nicht zu kapern). In den
  Einstellungen lässt sich jede Kombination aus mindestens einer Modifikatortaste
  (Strg, Alt, Umschalt) und einer der unterstützten Tasten wählen: A–Z, 0–9, F1–F12,
  Druck, Pause, Einfg, Pos1, Ende. Ist eine Kombination belegt, wird der bisherige
  Hotkey wiederhergestellt und eine Meldung angezeigt. Der lokale Tastatur-Fallback
  nutzt stets die aktuell konfigurierte Kombination und funktioniert auch während einer
  Texteingabe.
- **Einstellungen:** `%APPDATA%\ShotDesk\settings.json` (JSON, `SchemaVersion` 1)
  speichert Hotkey, Aufnahmemodus, Verzögerung, Mauszeiger-Option, zuletzt verwendeten
  Ordner, Stilfarbe, Linienstärke, Schriftgröße, Fenstergröße und Maximiert-Zustand.
  Aufnahmemodus, Verzögerung und Mauszeiger-Option werden sofort beim Ändern gespeichert,
  der Hotkey nach erfolgreicher Registrierung, Stil und Fenstergröße beim Beenden, der
  letzte Ordner zusätzlich direkt nach Öffnen und Speichern. Fehlende Einzelwerte werden
  mit Standardwerten kombiniert; beschädigte, leere oder aus einer neueren Version
  stammende Dateien führen zu Standardwerten mit einem Hinweis in der Statusleiste.
  Schreibfehler blockieren weder das Speichern eines Screenshots noch das Schließen,
  sondern werden gemeldet.

### Editor
- **Pfeil**, **Linie**, **Rechteck**, **Ellipse**, **Nummer** und **Text** als
  Annotationen; **Auswahl** zum Anklicken, Verschieben und Ändern der Größe.
- **Umschalt** beim Ziehen rastet Pfeile und Linien auf 45°-Schritte und erzwingt bei
  Rechtecken und Ellipsen Quadrat bzw. Kreis.
- **Größengriffe:** Eine ausgewählte Annotation zeigt im Auswahlwerkzeug ziehbare Griffe.
  Pfeile und Linien besitzen Griffe an Start und Ende, Rechtecke und Ellipsen an den vier
  Ecken. Der gegenüberliegende Punkt bleibt fixiert, die Annotation bleibt innerhalb des
  Bildes; **Umschalt** rastet auch beim Ziehen eines Griffs (45°-Schritte bzw. Quadrat).
  Zu kleine Ergebnisse werden verworfen. Text und Nummern-Plaketten besitzen keine
  Größengriffe.
- **Nummer:** Ein Klick setzt eine runde, farbige Plakette mit der nächsten Nummer
  (höchste vorhandene Nummer + 1, beginnend bei 1). Die Ziffer wird automatisch in Weiß
  oder Dunkel dargestellt, je nach Helligkeit der Plakettenfarbe; die Schriftgrößen-Auswahl
  bestimmt die Größe der Plakette (Mindestdurchmesser 20 px).
- **Text**: Klick auf die Zeichenfläche öffnet ein Inline-Eingabefeld an der Position.
  **Enter** übernimmt, **Umschalt+Enter** erzeugt einen Zeilenumbruch, **Esc** verwirft.
  Ein Klick auf eine Schaltfläche oder auf die Zeichenfläche außerhalb des Eingabefelds
  übernimmt den Text ebenfalls automatisch.
- **Stil**: 8 Farben, Linienstärken 2/3/4/6/8 px, Schriftgrößen 16/20/24/32/40/48 px.
  Die Einstellung gilt für neue Annotationen; wird eine vorhandene Annotation
  ausgewählt, übernimmt die Werkzeugleiste deren Stil und Änderungen wirken sofort
  auf die Auswahl (Farbe und Linienstärke für Pfeil, Linie, Rechteck und Ellipse; Farbe
  und Schriftgröße für Text und Nummer). Die zuletzt gewählte Stufe wird gespeichert.
- **Rückgängig / Wiederholen** mit Historie von bis zu 100 Schritten.
- **Löschen** der ausgewählten Annotation per Schaltfläche oder **Entf**.
- **Zoom** von 10 % bis 800 %: Presets über die Schaltflächen, „Einpassen“ (nie über
  100 %), Strg+Mausrad sowie Tastenkürzel.
- **Ungespeichert-Hinweis** in der Werkzeugleiste und im Fenstertitel; beim Schließen,
  Öffnen und vor einer neuen Aufnahme wird nachgefragt, bevor Änderungen verloren gehen.

### Ausgabe
- **Öffnen** (`Strg+O`): Lädt PNG, JPEG, BMP, GIF, TIFF und weitere vom WIC-Decoder
  unterstützte Bildformate über `BitmapOperations.LoadImage` als deckendes, eingefrorenes
  `Pbgra32`. Die Datei wird sofort wieder geschlossen. Ein offenes Dokument wird nach
  Rückfrage bei ungespeicherten Änderungen ersetzt; Annotationen und Historie starten
  leer. Im Leerzustand steht zusätzlich die Schaltfläche **Bild öffnen…** bereit.
- **Speichern** (`Strg+S`): Ist bereits eine PNG-Zieldatei bekannt (aufgenommen und
  gespeichert oder eine PNG-Datei geöffnet), wird direkt ohne Dialog in diese Datei
  geschrieben. Andernfalls öffnet sich der Speicherdialog. Wurde eine Nicht-PNG-Datei
  (z. B. JPEG) geöffnet, bleibt das Original unverändert und das Speichern legt eine PNG-
  Datei mit passendem Standardnamen (`.png`) an.
- **Speichern unter…** (`Strg+Umschalt+S`): öffnet immer den Speicherdialog. Standardname
  ist der bisherige Dateiname mit Endung `.png` oder `Screenshot_<Datum>_<Uhrzeit>.png`.
  Geschrieben wird atomar über eine temporäre Datei im Zielordner; ein Fehler kann keine
  beschädigte Zieldatei hinterlassen. Vorhandene Dateien werden nach Rückfrage
  überschrieben.
- **In die Zwischenablage kopieren** mit Wiederholungsversuchen, falls ein anderes
  Programm die Zwischenablage kurzzeitig sperrt, und `Clipboard.Flush()`, damit das
  Bild auch nach dem Beenden von ShotDesk verfügbar bleibt.
- Export und Zwischenablage laufen über einen eigenen **Software-Rasterizer**
  (`SoftwareCompositor`), der weder GPU noch aktive WPF-Rendering-Pipeline benötigt.
  Das Ergebnis ist pixelgenau und entspricht der Vorschau (gleiche Schriftmetriken
  über `FormattedText.BuildGeometry`).

### Anwendung
- Einzelinstanz-Schutz (wegen des globalen Hotkeys).
- Dunkles, deutschsprachiges UI mit Icon; die Kopfzeile zeigt Version, Öffnen/Speichern
  unter, Aufnahmeoptionen inklusive Mauszeiger und den Einstellungsdialog.
- Abgefangene UI-Ausnahmen mit verständlicher Meldung statt stillem Absturz.

---

## Installation und Start

Veröffentlichte Versionen stehen auf der [Releases-Seite](https://github.com/paulpf/ShotDesk/releases).
Wer selbst baut, findet die Artefakte anschließend hier:

| Artefakt | Pfad | Hinweis |
| --- | --- | --- |
| Installer | `artifacts\installer\ShotDesk-Setup-0.3.0.exe` | Inno Setup, ca. 57 MB, Installation pro Benutzer **ohne Administratorrechte** |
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
| `Strg+Alt+S` (Standard, konfigurierbar) | Aufnahme im gewählten Modus starten (global; im Fenster auch als lokaler Fallback) |
| `Strg+O` | Bilddatei öffnen |
| `Strg+S` | Als PNG speichern (direkt in die bekannte PNG-Datei, sonst mit Dialog) |
| `Strg+Umschalt+S` | Als neue PNG-Datei speichern (immer mit Dialog) |
| `Strg+C` | Screenshot in die Zwischenablage kopieren |
| `Strg+Z` | Rückgängig |
| `Strg+Y` oder `Strg+Umschalt+Z` | Wiederholen |
| `Entf` | Ausgewählte Annotation löschen |
| `Esc` | Zeichnen abbrechen, Auswahl aufheben (im Textfeld: Eingabe verwerfen; im Overlay/Countdown: Aufnahme abbrechen) |
| `Strg++` / `Strg+−` | Vergrößern / Verkleinern |
| `Strg+0` | Bild einpassen |
| `Strg+1` | Zoom 100 % |
| `Strg+Mausrad` | Zoomen |
| `Umschalt` beim Ziehen | Pfeil/Linie auf 45°-Schritte rasten, Rechteck/Ellipse als Quadrat/Kreis, auch beim Ziehen von Größengriffen |

Solange das Text-Eingabefeld offen ist, gehören die Bearbeitungskürzel (Strg+Z, Strg+C,
Entf usw.) dem Textfeld selbst; **Enter** übernimmt den Text, **Esc** verwirft ihn.
Der Aufnahme-Hotkey (standardmäßig **Strg+Alt+S**) funktioniert auch während einer
Texteingabe und übernimmt den eingegebenen Text zuvor.

Maus und Aufnahme:
- **Auswahlwerkzeug:** Klick auf eine Annotation wählt sie aus; Ziehen verschiebt sie
  innerhalb der Bildgrenzen. Die Griffe der Auswahl ändern die Größe (siehe Editor).
  Klick auf leere Fläche hebt die Auswahl auf.
- **Pfeil / Linie / Rechteck / Ellipse:** Mit gedrückter linker Maustaste aufziehen.
  Rechte Maustaste bricht eine laufende Geste ab.
- **Nummer:** Auf die gewünschte Position klicken; jede weitere Plakette erhält die
  nächste Nummer.
- **Text:** Auf die gewünschte Position klicken und tippen. Klick auf eine andere Stelle
  der Zeichenfläche übernimmt den Text und beginnt an der neuen Position eine weitere
  Texteingabe (im Textwerkzeug).
- **Bereichs-Overlay:** Linke Maustaste aufziehen und loslassen; Rechtsklick oder Esc
  bricht die Aufnahme ab, ohne den aktuellen Screenshot zu verändern.
- **Fenster-Overlay:** Maus über das gewünschte Fenster bewegen (Rahmen und Beschriftung
  folgen dem obersten Fenster unter dem Zeiger), Linksklick wählt es aus; Rechtsklick
  oder Esc bricht ab.
- **Countdown:** „Abbrechen“, Esc oder Schließen des Hinweisfensters bricht die
  verzögerte Aufnahme ab; danach kehrt ShotDesk mit dem bisherigen Screenshot zurück.

Einstellungen:
- In der Kopfzeile den Modus **Bereich** oder **Fenster**, die **Verzögerung**
  (Sofort, 3 s, 5 s, 10 s) und optional den **Mauszeiger** wählen.
- Über **Öffnen…** oder **Bild öffnen…** ein vorhandenes Bild laden; **Speichern**
  schreibt direkt in die bekannte PNG-Datei, **Speichern unter…** öffnet immer den Dialog.
- Über **Einstellungen** den Hotkey ändern: Modifikatoren ankreuzen, Taste wählen,
  Vorschau prüfen, **Übernehmen** (oder **Standard** für Strg+Alt+S). Abbrechen oder Esc
  schließt den Dialog, ohne etwas zu ändern.
- Die Einstellungsdatei wird automatisch gepflegt und muss normalerweise nicht von Hand
  bearbeitet werden. Sie liegt unter `%APPDATA%\ShotDesk\settings.json`.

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
| `-Version x.y.z` | Version für Publish und Installer (Standard: `0.3.0`) |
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
  -p:Version=0.3.0 -o .\artifacts\publish\win-x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.3.0 .\installer\ShotDesk.iss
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
    Primitives.cs                PointD, RectD, ArgbColor (inkl. Kontrastfarbe)
    Annotations.cs               Unveränderliche Records: Pfeil, Linie, Rechteck, Ellipse, Nummer, Text
    Geometry.cs                  Pfeilspitze, Linien-/Plakettengeometrie, Abstand, Winkel-/Quadratrastung
    AnnotationResize.cs          Größengriffe, Rastung und Bildbegrenzung beim Skalieren
    PixelRect.cs                 Umrechnung einer Auswahl in ganzzahlige, begrenzte Bildpixel
    AnnotationDocument.cs        Annotationen + Undo/Redo-Historie (max. 100 Schritte)
    Hotkey.cs                    Hotkey-Modell, Tasten-Katalog, Validierung und Anzeige
    AppSettings.cs               Persistente Einstellungen inkl. Normalisierung
  ShotDesk.App/                  WPF-Anwendung (net10.0-windows)
    App.xaml(.cs)                Dunkles Theme, Start, Laden der Einstellungen, Einzelinstanz, Fehlerbehandlung
    MainWindow.xaml(.cs)         Hauptfenster: Aufnahmeablauf, Werkzeugleiste, Öffnen/Speichern, Zoom, Hotkey, Persistenz
    SettingsWindow.xaml(.cs)     Dialog zur Hotkey-Auswahl mit Validierung und Vorschau
    Capture/                     CaptureOverlayWindow (Bereich/Fenster), CaptureOverlayView,
                                 WindowCaptureOverlayView, CountdownWindow
    Editor/                      EditorView (Vorschau, Mausgesten, Textfeld, Auswahl, Größengriffe), EditorTool
    Rendering/                   AnnotationRenderer (Vorschau), SoftwareCompositor (Export)
    Services/                    ScreenCapturer, WindowCaptureService, BitmapOperations,
                                 ClipboardService, SettingsStore, NativeMethods
    Assets/app.ico               App-Icon
tests/
  ShotDesk.Verification/         Abhängigkeitsfreier Testläufer (Konsolen-EXE, eigener STA-Thread)
    AssertEx.cs                  Assertions und SkipException
    DesktopSession.cs            Ermittelt getrennte RDP-Sitzungen
    CoreTests.cs                 Kernlogik-Tests (inkl. Geometrie und Größengriffe)
    SettingsTests.cs             Hotkey-, AppSettings- und SettingsStore-Tests
    WindowCaptureTests.cs        Fensterliste, Trefferprüfung, Hover-/Klickauswahl
    IntegrationTests.cs          Rendering, PNG, Aufnahme inkl. Mauszeiger, Zwischenablage
    UiTests.cs                   Oberflächennahe Workflows (Hauptfenster, Einstellungen, Countdown, Overlay)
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
- Geometrie, Farb-Parsing, Auswahlrundung, Pfeil-/Linien-/Plakettenberechnung,
  Größengriffe für Pfeil, Linie, Rechteck und Ellipse (inkl. Rastung, Bildbegrenzung,
  nicht skalierbare Typen), Undo/Redo inkl. Historienlimit.
- Hotkey-Validierung, Tasten-Katalog und Anzeigenamen; Normalisierung ungültiger
  Einstellungen (inkl. `IncludeCursor`); JSON-Roundtrip, fehlende Felder,
  beschädigte/leere/zukünftige Dateien und atomare Schreibweise der Einstellungsdatei.
- Pixelgenaue Komposition von Pfeil, Linie, Rechteck, Ellipse, Nummerierung und Text
  (einschließlich Schriftumrissen, Kontrastschrift und ungefüllter Ellipsenmitte).
- Zuschneiden, atomares PNG-Speichern, Überschreiben, PNG-Roundtrip, Laden gängiger
  Bildformate (PNG, JPEG) mit Normalisierung auf `Pbgra32`.
- Normalisierung der GDI-Aufnahme zu deckendem Pbgra32; Zeichnen eines echten Cursor-
  Symbols in einen GDI-Speicherkontext (dunkle Cursor-Pixel auf weißer Fläche,
  außerhalb unverändert).
- Zwischenablage-Roundtrip mit echtem `Clipboard`.
- Oberflächennahe Workflows mit echtem Hauptfenster und `App.xaml`-Ressourcen:
  Laden, Zoom, Werkzeug-/Stilwahl für alle Annotationstypen, Textwerkzeug,
  Auswahl/Trefferprüfung, Größengriff-Erkennung, Entwürfe für Linie/Ellipse und
  fortlaufende Nummern Platzieren, Löschen, Undo/Redo, Kopieren, direktes Speichern
  in bekannte PNG-Dateien, Öffnen von PNG/JPEG, Speichern unter, Reset; Anwenden und
  Persistieren von Einstellungen (inkl. Mauszeiger-Option), Hotkey-Wechsel inklusive
  Rollback bei ungültiger Eingabe; Einstellungsdialog; Countdown-Ablauf und Abbruch;
  Auswahl der passenden Überlagerung für Bereich/Fenster.
- Fensteraufnahme: Z-Reihenfolge und Kanten der Trefferprüfung, Zuschneiden auf den
  virtuellen Desktop (auch negative Koordinaten), Shell-Filter, Enumeration nur fremder,
  sichtbarer, nicht minimierter Fenster, Hover-/Klickauswahl und Skalierung der Ansicht.

Der letzte Prüfbericht mit Umgebung, Ergebnissen und der Liste dessen, was in dieser
Umgebung **nicht** ausgeführt werden konnte, steht in [`docs/VERIFIKATION.md`](docs/VERIFIKATION.md).

Kurzfassung des letzten Laufs (Release-Build, 2026-12-29, getrennte RDP-Sitzung):
**31 bestanden, 0 fehlgeschlagen, 1 übersprungen** (echte Desktopaufnahme).
Zusätzlich wurden die portable EXE und der Installer praktisch geprüft (Start, Schließen,
Einstellungsdatei inkl. `IncludeCursor`, Einzelinstanz, stilles Installieren/Deinstallieren).

---

## Bekannte Einschränkungen von Version 0.3

ShotDesk 0.3 ist weiterhin ein schlanker, stabiler Kern. Folgendes ist **noch nicht**
enthalten bzw. bekannt:

- **Aufnahme:** kein Scroll-Capture, kein Freihand-Aufnahmemodus und keine frei aufnehmbare
  Geste für den Hotkey. Die Mauszeiger-Option wurde in der getrennten RDP-Sitzung nur
  durch das Zeichnen eines Cursor-Symbols in einen GDI-Speicherkontext sowie durch
  Einstellungs- und UI-Tests geprüft; die tatsächliche Position, DPI-Skalierung und
  Alpha-Darstellung im echten Desktop-Snapshot konnte nicht praktisch abgenommen werden.
- **Fensteraufnahme:** Sie schneidet das Fenster aus dem eingefrorenen Desktop aus.
  Andere Fenster, die das Ziel beim Auslösen überdecken, sind deshalb Teil des
  Ergebnisses; verdeckte Inhalte werden nicht freigestellt. Die Fensterauswahl wurde
  programmatisch mit synthetischen Listen und einer echten Enumeration geprüft, aber in
  dieser Umgebung nicht visuell mit echten fremden Anwendungsfenstern abgenommen.
- **Verzögerte Aufnahme:** nur 0/3/5/10 Sekunden; der Countdown ist nicht verschiebbar
  und wird nicht in der Taskleiste angezeigt. Die Countdown-Logik wurde über direkte
  Ticks getestet; das reale Ablaufen des Dispatcher-Timers am Bildschirm konnte in der
  getrennten Sitzung nicht beobachtet werden.
- **Hotkey:** nur die aufgelisteten Tasten und Modifikatoren (keine Windows-Taste,
  keine Buchstaben außer A–Z, keine Ziffernblock-/Navigationstasten außer den genannten);
  die globale Registrierung wird beim Start geprüft, eine echte Tastenkombination konnte
  in der getrennten Sitzung aber nicht gesendet werden. Der lokale Fallback deckt nur
  das fokussierte ShotDesk-Fenster ab.
- **Einstellungen:** keine Einstellungen für Standard-Speicherformat, Sprache, Autostart
  oder Tray-Verhalten. Die Datei wird nur beim Start gelesen; externe Änderungen im
  laufenden Betrieb werden erst nach einem Neustart wirksam.
- **Werkzeuge:** kein Freihandstift, keine Unschärfe/Mosaik, keine Sprechblasen und keine
  Pfeil-/Linienkrümmung. Nummern-Plaketten sind immer rund; Text und Nummern lassen sich
  nicht per Griff skalieren (Text über die Schriftgrößen-Auswahl neu setzen, Nummern über
  Auswahl und Schriftgröße).
- **Bearbeitung:** Annotationen lassen sich verschieben, per Griff skalieren (Pfeil,
  Linie, Rechteck, Ellipse) und löschen, aber nicht drehen. Es gibt keine
  Textnachbearbeitung nach dem Übernehmen; Pfeilspitzen und Linienstärken wachsen nicht
  mit der Größe. Ausgewählte Annotationen lassen sich nicht per Tastatur verschieben.
- **Stile:** feste Farbpalette und feste Größen-Presets; keine freie Farbwahl (Hex/Picker),
  keine eigene Schriftart oder Fettschreibung.
- **Dateien:** keine mehreren Dokumente/Tabs, keine Projektdatei mit editierbaren
  Annotationen und kein Speichern in andere Formate als PNG. Gespeichert wird ausschließlich
  das zusammengesetzte PNG.
- **Dateidialoge und Öffnen:** `SaveFileDialog`/`OpenFileDialog` wurden in der getrennten
  Sitzung nicht interaktiv bedient; Speichern/Öffnen durch den Dialog ist nicht praktisch
  abgenommen. Der volle Funktionsumfang hängt von den auf dem System installierten
  WIC-Decodern ab (der Dateifilter nennt PNG, JPEG, BMP, GIF, TIFF).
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

## Roadmap (nach 0.3)

1. **Aufnahme verfeinern:** Scroll-Capture, weitere Verzögerungen, frei aufnehmbare
   Hotkey-Geste, Tray-Icon/Schnellaktionen.
2. **Editor ausbauen:** Freihand, Unschärfe/Mosaik, Sprechblasen, Drehen von Annotationen,
   freie Farbwahl, Schriftwahl, nachträgliches Bearbeiten von Text.
3. **Workflow:** mehrere Dokumente/Tabs, Zwischenablage direkt als Bild öffnen,
   zuletzt verwendete Aufnahmeziele, Projektdatei mit editierbaren Annotationen.
4. **Qualität:** Tests in aktiver Desktop-Sitzung (echte Mausgesten, Mauszeiger im
   Screenshot, Fenster-Hover, globale Hotkeys, Dateidialoge, Multi-Monitor/DPI),
   Code-Signierung, ARM64, englische Übersetzung, Barrierefreiheit.

---

## Lizenz

MIT – siehe [`LICENSE`](LICENSE). Zur Laufzeit werden keine Drittanbieter-Bibliotheken
verwendet; Inno Setup wird ausschließlich zum Erstellen des Installers benötigt.
