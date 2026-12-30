# ShotDesk 0.4.0

Kostenloser Screenshot-Editor für Windows – der nächste, bewusst klar abgegrenzte Schritt
zu einer langfristigen Snagit-Alternative. ShotDesk 0.4 baut auf dem stabilen Kern aus
Version 0.3 auf und ergänzt die **automatische Update-Funktion**: ShotDesk kann auf GitHub
nach einer neueren Version suchen, zeigt Release-Notizen und Downloadgröße an und
installiert das passende Paket nach Bestätigung.

Der Kern bleibt: **Bildschirm aufnehmen oder Bild öffnen → Bereich oder Fenster auswählen →
im Editor mit Pfeilen, Linien, Rechtecken, Ellipsen, Nummern und Text kommentieren → als PNG
speichern oder in die Zwischenablage kopieren.**

Geschrieben in C# mit WPF auf **.NET 10** – ohne externe NuGet-Abhängigkeiten, ohne Konto
und ohne Telemetrie. Netzwerkzugriff findet ausschließlich für die Update-Prüfung und den
Update-Download statt (abschaltbar, siehe [Updates und Netzwerk](#updates-und-netzwerk)).
Lizenz: MIT.

---

## Funktionen in Version 0.4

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
  speichert Hotkey, Aufnahmemodus, Verzögerung, Mauszeiger-Option, automatische
  Update-Prüfung, zuletzt verwendeten Ordner, Stilfarbe, Linienstärke, Schriftgröße,
  Fenstergröße und Maximiert-Zustand. Aufnahmemodus, Verzögerung und Mauszeiger-Option
  werden sofort beim Ändern gespeichert, Hotkey und Update-Option nach „Übernehmen“ im
  Einstellungsdialog, Stil und Fenstergröße beim Beenden, der letzte Ordner zusätzlich
  direkt nach Öffnen und Speichern. Fehlende Einzelwerte werden mit Standardwerten
  kombiniert; beschädigte, leere oder aus einer neueren Version stammende Dateien führen
  zu Standardwerten mit einem Hinweis in der Statusleiste. Schreibfehler blockieren weder
  das Speichern eines Screenshots noch das Schließen, sondern werden gemeldet.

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

### Updates
- **Automatische Prüfung:** Etwa drei Sekunden nach dem Start fragt ShotDesk bei GitHub
  nach der neuesten Veröffentlichung – nur wenn die Option **Beim Start automatisch nach
  Updates suchen** in den Einstellungen aktiv ist (Standard: an). Fehler (offline,
  Zeitüberschreitung, Rate-Limit) bleiben still; die Anwendung startet und arbeitet in
  jedem Fall weiter. Liegt eine neuere Version vor, erscheint in der Statusleiste
  **Update X.Y.Z verfügbar** hervorgehoben und mit Statusmeldung. Automatisch
  heruntergeladen oder installiert wird nie.
- **Manuelle Prüfung:** Die Schaltfläche **Nach Updates suchen** in der Statusleiste ist
  jederzeit verfügbar, auch bei ausgeschalteter Automatik. Sie öffnet den Update-Dialog
  und zeigt den Prüfstatus, die neue Version mit Release-Notizen und Downloadgröße, einen
  Fehler mit **Erneut versuchen** oder den Hinweis, dass ShotDesk bereits aktuell ist.
  **Später** bzw. **Schließen** beendet den Dialog ohne Änderung; **Release-Seite öffnen**
  startet den Browser.
- **Download und Prüfung:** **Herunterladen und installieren** lädt nach Bestätigung
  (und einer Warnung bei ungespeicherten Änderungen) das zur Installationsart passende
  Paket mit Fortschrittsanzeige; **Abbrechen** bricht ab und löscht die Teildatei. Vor
  dem Start wird die SHA-256-Prüfsumme aus dem GitHub-Release (Asset-Digest, ersatzweise
  die Prüfsummentabelle in den Release-Notizen) geprüft; fehlt sie oder weicht sie ab,
  wird das Update abgebrochen. Downloads sind nur per HTTPS erlaubt und auf 300 MB
  begrenzt.
- **Installation:** ShotDesk kopiert sich in einen temporären Helfer, beendet sich nach
  dem Speichern der Einstellungen ohne erneute Rückfrage und startet den Helfer. Bei
  einer installierten Kopie (erkannt an `unins000.exe` neben der EXE) führt er den
  Installer still aus (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER`) und
  startet danach die aktualisierte Anwendung; bei der portablen EXE ersetzt er die Datei
  (mit Wiederholungen) und startet sie neu. Schlägt etwas fehl, erscheint eine Meldung
  mit Link zur Release-Seite. Alte Update-Arbeitsordner unter `%TEMP%\ShotDesk\Update`
  entfernt der nächste reguläre Start nach 24 Stunden (Best effort).

### Anwendung
- Einzelinstanz-Schutz (wegen des globalen Hotkeys).
- Dunkles, deutschsprachiges UI mit Icon; die Kopfzeile zeigt Version, Öffnen/Speichern
  unter, Aufnahmeoptionen inklusive Mauszeiger und den Einstellungsdialog; die
  Statusleiste enthält die Update-Prüfung.
- Abgefangene UI-Ausnahmen mit verständlicher Meldung statt stillem Absturz.

---

## Installation und Start

Veröffentlichte Versionen stehen auf der [Releases-Seite](https://github.com/paulpf/ShotDesk/releases).
Wer selbst baut, findet die Artefakte anschließend hier:

| Artefakt | Pfad | Hinweis |
| --- | --- | --- |
| Installer | `artifacts\installer\ShotDesk-Setup-0.4.0.exe` | Inno Setup, ca. 57 MB, Installation pro Benutzer **ohne Administratorrechte** |
| Portable EXE | `artifacts\publish\win-x64\ShotDesk.exe` | Self-Contained-Single-File, ca. 62 MB, keine .NET-Installation nötig |

Der Installer legt Startmenü-Verknüpfung, optional eine Desktop-Verknüpfung und einen
Uninstaller an. Standardziel ist `%LOCALAPPDATA%\Programs\ShotDesk`.

**Voraussetzungen:** Windows 10 ab Version 22H2 (Build 19045) oder Windows 11, 64-Bit (x64).
Weitere Laufzeitabhängigkeiten bestehen nicht.

> **Hinweis zur Code-Signierung:** Der Installer und die EXE sind nicht signiert.
> Windows SmartScreen kann deshalb beim ersten Start warnen. Auch das Update ist
> unsigniert und schützt sich über HTTPS und SHA-256-Prüfsummen (siehe
> [Updates und Netzwerk](#updates-und-netzwerk)).

---

## Updates und Netzwerk

ShotDesk enthält seit 0.4.0 eine Update-Funktion. Sie ist die **einzige** Stelle, an der
die Anwendung Netzwerkzugriffe ausführt; Telemetrie oder Benutzerkonten gibt es nicht.

- **Wann wird Kontakt aufgenommen?** Bei aktivierter Option (Standard) einmal ca. 3 s nach
  dem Programmstart; zusätzlich jederzeit, wenn **Nach Updates suchen** angeklickt wird.
  Ohne Bestätigung im Dialog wird weder heruntergeladen noch installiert.
- **Wohin?** Geprüft wird `GET https://api.github.com/repos/paulpf/ShotDesk/releases/latest`
  mit den festen Headern `Accept: application/vnd.github+json`,
  `X-GitHub-Api-Version: 2022-11-28` und `User-Agent: ShotDesk-Updater/<Version>`; ein
  heruntergeladenes Paket kommt von der Download-Adresse des Releases (github.com).
  Weitere Daten werden nicht gesendet.
- **Abschalten:** In **Einstellungen** die Checkbox **Beim Start automatisch nach Updates
  suchen** deaktivieren. Dann findet beim Start kein Netzwerkzugriff statt; die manuelle
  Suche über die Statusleiste bleibt möglich.
- **Integrität:** Downloads sind nur per HTTPS erlaubt und werden gegen die im Release
  veröffentlichte SHA-256-Prüfsumme geprüft (bevorzugt `digest` der GitHub-API, sonst die
  Prüfsummentabelle in den Release-Notizen). Fehlt die Prüfsumme, ist das Update nicht
  möglich. Dateien werden vor dem Start der Installation vollständig geprüft; bei
  Abweichung oder Abbruch wird die Teildatei gelöscht.
- **Grenzen:** Wie die gesamte Anwendung ist auch der Updater **nicht code-signiert**.
  Ohne Signaturzertifikat beruhen Prüfsumme und GitHub-API gleichermaßen auf HTTPS/GitHub;
  das schützt gegen Übertragungsfehler und manipulierte Downloads auf dem Transportweg,
  aber nicht gegen eine vollständig kompromittierte GitHub-Veröffentlichung. Windows
  SmartScreen kann beim Start weiterhin warnen. Es werden immer vollständige Pakete
  geladen (kein Delta-Update), und es gibt keinen automatischen Zwangs-Neustart.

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
  Vorschau prüfen, **Übernehmen** (oder **Standard** für Strg+Alt+S). Im selben Dialog
  lässt sich **Beim Start automatisch nach Updates suchen** ein- oder ausschalten.
  Abbrechen oder Esc schließt den Dialog, ohne etwas zu ändern.
- Die Statusleiste zeigt **Nach Updates suchen** bzw. **Update X.Y.Z verfügbar**; ein
  Klick öffnet den Update-Dialog mit Version, Release-Notizen, Downloadgröße und den
  Schaltflächen **Herunterladen und installieren** / **Später**.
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
| `-Version x.y.z` | Version für Publish und Installer (Standard: `0.4.0`) |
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
  -p:Version=0.4.0 -o .\artifacts\publish\win-x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.4.0 .\installer\ShotDesk.iss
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
    SoftwareVersion.cs           Version parsen (v-Präfix, Suffixe) und vergleichen
    AppSettings.cs               Persistente Einstellungen inkl. Normalisierung
  ShotDesk.App/                  WPF-Anwendung (net10.0-windows)
    App.xaml(.cs)                Dunkles Theme, Start, Update-Helfermodus, Laden der Einstellungen,
                                 Einzelinstanz, Aufräumen alter Update-Ordner, Fehlerbehandlung
    MainWindow.xaml(.cs)         Hauptfenster: Aufnahmeablauf, Werkzeugleiste, Öffnen/Speichern, Zoom,
                                 Hotkey, Update-Status/Prüfung, Persistenz
    UpdateWindow.xaml(.cs)       Update-Dialog: Prüfung, Release-Infos, Download, Fehler
    SettingsWindow.xaml(.cs)     Dialog für Hotkey und automatische Update-Prüfung
    Capture/                     CaptureOverlayWindow (Bereich/Fenster), CaptureOverlayView,
                                 WindowCaptureOverlayView, CountdownWindow
    Editor/                      EditorView (Vorschau, Mausgesten, Textfeld, Auswahl, Größengriffe), EditorTool
    Rendering/                   AnnotationRenderer (Vorschau), SoftwareCompositor (Export)
    Services/                    ScreenCapturer, WindowCaptureService, BitmapOperations,
                                 ClipboardService, SettingsStore, NativeMethods,
                                 Update/ (UpdateService, UpdateHelper, UpdateHelperLauncher,
                                 UpdateChecksum, UpdateInstallation, UpdateHelperCommand, Modelle)
    Assets/app.ico               App-Icon
tests/
  ShotDesk.Verification/         Abhängigkeitsfreier Testläufer (Konsolen-EXE, eigener STA-Thread)
    AssertEx.cs                  Assertions und SkipException
    DesktopSession.cs            Ermittelt getrennte RDP-Sitzungen
    CoreTests.cs                 Kernlogik-Tests (inkl. Geometrie und Größengriffe)
    SettingsTests.cs             Hotkey-, AppSettings- und SettingsStore-Tests
    UpdateTests.cs               Version, Update-Dienst, Prüfsummen, Helfer (Fakes, kein Netz)
    WindowCaptureTests.cs        Fensterliste, Trefferprüfung, Hover-/Klickauswahl
    IntegrationTests.cs          Rendering, PNG, Aufnahme inkl. Mauszeiger, Zwischenablage
    UiTests.cs                   Oberflächennahe Workflows (Hauptfenster, Einstellungen, Countdown, Overlay)
    UpdateUiTests.cs             Update-Button, Update-Dialog und Update-Einstellung (Fake-Dienst)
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
- Update-Funktion: Parsen und Vergleichen von Versionen (`SoftwareVersion`); aktuelle
  Version aus der Assembly; Prüfsummen aus API-Digest und Release-Notizen; GitHub-Antworten
  über einen Fake-`HttpMessageHandler` (Erfolg, aktuell, 403/429/404/500, Netzwerkfehler,
  ungültiges JSON, Tag-Fehler, Timeouts, Abbruch); Download mit Fortschritt, Größen- und
  Hash-Prüfung, HTTPS-Zwang, 300-MB-Limit, Aufräumen der Teildateien; Installations-
  erkennung; Helfer-Argumente, Helfer-Ablauf portabel/installiert mit Attrappen,
  Prozess-Warten, Installer-Aufruf, EXE-Ersatz mit Wiederholungen, Launcher/Aufräumen.
  Die Suite selbst greift nie auf das Netzwerk zu.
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
  Auswahl der passenden Überlagerung für Bereich/Fenster; Update-Oberfläche mit
  Fake-Dienst (automatische und manuelle Prüfung, Fehlerstille, Statusleisten-Button,
  Update-Dialog mit Prüf-, Update-, Aktuell-, Fehler- und Downloadzustand, Bestätigung
  und Abbruch, Update-Checkbox in den Einstellungen).
- Fensteraufnahme: Z-Reihenfolge und Kanten der Trefferprüfung, Zuschneiden auf den
  virtuellen Desktop (auch negative Koordinaten), Shell-Filter, Enumeration nur fremder,
  sichtbarer, nicht minimierter Fenster, Hover-/Klickauswahl und Skalierung der Ansicht.

Der letzte Prüfbericht mit Umgebung, Ergebnissen und der Liste dessen, was in dieser
Umgebung **nicht** ausgeführt werden konnte, steht in [`docs/VERIFIKATION.md`](docs/VERIFIKATION.md).

Kurzfassung des letzten Laufs (Release-Build, 2026-12-30, getrennte RDP-Sitzung):
**53 bestanden, 0 fehlgeschlagen, 1 übersprungen** (echte Desktopaufnahme; 54 insgesamt).
Zusätzlich wurden die portable EXE und der Installer praktisch geprüft (Start, Schließen,
Einstellungsdatei inkl. `AutomaticUpdateCheck`, Einzelinstanz, stilles Installieren und
Deinstallieren). Ein separater Lauf gegen die echte GitHub-API bestätigte Abruf,
Asset-Wahl, Download und SHA-256-Prüfsumme des 0.3.0-Release-Assets; nach Veröffentlichung
von 0.4.0 wurden der Live-Check gegen das 0.4.0-Release sowie der reale Helferprozess
bestätigt (portabler EXE-Selbstersatz und stilles Installer-Upgrade 0.3.0 → 0.4.0, jeweils
mit Neustart; Details in [`docs/VERIFIKATION.md`](docs/VERIFIKATION.md)).

---

## Bekannte Einschränkungen von Version 0.4

ShotDesk 0.4 ist weiterhin ein schlanker, stabiler Kern. Folgendes ist **noch nicht**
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
- **Einstellungen:** außer der automatischen Update-Prüfung keine Einstellungen für
  Standard-Speicherformat, Sprache, Autostart oder Tray-Verhalten. Die Datei wird nur beim
  Start gelesen; externe Änderungen im laufenden Betrieb werden erst nach einem Neustart
  wirksam.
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
- **Updates:** Die Update-Funktion wurde programmatisch mit Fakes sowie über echte
  API-/Download-Läufe geprüft; nach Veröffentlichung von 0.4.0 wurden zusätzlich der
  reale Helferprozess auf den Release-Artefakten ausgeführt (portabler EXE-Selbstersatz
  0.3.0 → 0.4.0 und stilles Installer-Upgrade 0.3.0 → 0.4.0, jeweils mit Neustart und
  sauberer Deinstallation). Der Klick-Durchlauf in der Oberfläche (automatische Prüfung
  mit echtem Hinweis, Update-Dialog, Download aus der App, Bestätigungs- und
  Fehler-`MessageBox`n, Beenden ohne zweite Dirty-Abfrage) konnte in der getrennten
  RDP-Sitzung nicht am Bildschirm abgenommen werden. Unterstützt werden nur stabile
  Releases des Repositorys `paulpf/ShotDesk` – keine Vorabversionen, keine Delta-Updates,
  kein Rollback und keine Proxy-Konfiguration in der Oberfläche (es gilt die
  Systemeinstellung). Der Updater ist nicht signiert (siehe
  [Updates und Netzwerk](#updates-und-netzwerk)).
- **Signierung/Verteilung:** keine Code-Signierung; Updates sind möglich, aber wie die App
  unsigniert und nur über HTTPS und SHA-256-Prüfsumme abgesichert; kein
  Microsoft-Store-Paket.
- **Barrierefreiheit:** grundlegende Automatisierungsnamen sind gesetzt, aber
  Bildschirmleser-Unterstützung und vollständige Tastaturbedienung der Zeichenfläche
  sind nicht systematisch geprüft.

---

## Roadmap (nach 0.4)

1. **Aufnahme verfeinern:** Scroll-Capture, weitere Verzögerungen, frei aufnehmbare
   Hotkey-Geste, Tray-Icon/Schnellaktionen.
2. **Editor ausbauen:** Freihand, Unschärfe/Mosaik, Sprechblasen, Drehen von Annotationen,
   freie Farbwahl, Schriftwahl, nachträgliches Bearbeiten von Text.
3. **Workflow:** mehrere Dokumente/Tabs, Zwischenablage direkt als Bild öffnen,
   zuletzt verwendete Aufnahmeziele, Projektdatei mit editierbaren Annotationen,
   Update-Kanäle (z. B. Vorabversionen) und Delta-Updates.
4. **Qualität:** Tests in aktiver Desktop-Sitzung (echte Mausgesten, Mauszeiger im
   Screenshot, Fenster-Hover, globale Hotkeys, Dateidialoge, Multi-Monitor/DPI,
   End-to-End-Update), Code-Signierung (auch für Updates), ARM64, englische Übersetzung,
   Barrierefreiheit.

---

## Lizenz

MIT – siehe [`LICENSE`](LICENSE). Zur Laufzeit werden keine Drittanbieter-Bibliotheken
verwendet; Netzwerkzugriff erfolgt ausschließlich für die Update-Funktion über GitHub.
Inno Setup wird nur zum Erstellen des Installers benötigt.
