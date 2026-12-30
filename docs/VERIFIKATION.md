# Verifikationsbericht – ShotDesk 0.4.0

Stand: 2026-12-30. Alle Angaben beruhen auf tatsächlich ausgeführten Läufen in der
unten beschriebenen Umgebung. Was nicht ausgeführt werden konnte, ist ausdrücklich
als solches gekennzeichnet. Die Abschnitte „Nach Veröffentlichung von 0.4.0“ wurden
nach dem Release ergänzt.

## Prüfumgebung

| Merkmal | Wert |
| --- | --- |
| Betriebssystem | Microsoft Windows NT 10.0.28000.0 (64-Bit) |
| Sitzung | RDP-Sitzung, Status **„Getrennt“** – kein aktiver Eingabe-Desktop |
| .NET SDK | 10.0.401 |
| .NET Runtime | 10.0.12 |
| Architektur | X64 |
| PowerShell | Windows PowerShell 5.1 |
| Inno Setup | 6.7.3 (über winget installiert) |

Die Sitzung war zum Prüfzeitpunkt getrennt (`WTSConnectState = 4`). In diesem Zustand
verweigert Windows die Bildschirmaufnahme: `BitBlt` vom Screen-Device-Context liefert
`FALSE`, und auch das unabhängige `System.Drawing.Graphics.CopyFromScreen` scheitert
mit „Das Handle ist ungültig“. Ebenso rendert WPF in einer getrennten Sitzung keine
`RenderTargetBitmap`-Inhalte und `PrintWindow` liefert leere Fensterinhalte. Auch echte
Mausgesten, Hover über fremden Anwendungsfenstern, der Windows-Dateidialog und globale
Tastenkombinationen lassen sich ohne aktiven Eingabe-Desktop nicht auslösen. Die
Prüfung wurde deshalb so aufgebaut, dass alle davon unabhängigen Teile echt getestet
werden und die verbleibende Lücke klar dokumentiert ist.

## Ausgeführte Befehle

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -RequireInstaller
```

Der Lauf umfasst:
1. `dotnet restore` und `dotnet build -c Release` → **0 Warnungen, 0 Fehler**.
2. Verifikationssuite (`dotnet run --project tests\ShotDesk.Verification -c Release -- --output artifacts\verification`).
3. `dotnet publish` self-contained single file → `artifacts\publish\win-x64\ShotDesk.exe` (62,0 MB).
4. Inno Setup → `artifacts\installer\ShotDesk-Setup-0.4.0.exe` (57,2 MB).

Der komplette Lauf dauerte 27,6 Sekunden. Das Suite-Protokoll steht vollständig in
`artifacts\verification\log.txt` (und im Build-Protokoll `artifacts\build-0.4.0.log`).
Zusätzlich wurde ein separater Prüflauf gegen die echte GitHub-API durchgeführt (siehe
unten).

## Ergebnis der Verifikationssuite

```
ShotDesk – Verifikation v0.4.0
Betriebssystem : Microsoft Windows NT 10.0.28000.0
Runtime        : .NET 10.0.12
Architektur    : X64
Interaktiv     : True
Sitzung        : Getrennt (kein aktiver Eingabe-Desktop)
Ausgabeordner  : D:\Github\screenshot-tool\artifacts\verification

[BESTANDEN]    RectD: Normalisierung, Union und Schnitt (2 ms)
[BESTANDEN]    ArgbColor: Hex-Formate und Ungültiges (2 ms)
[BESTANDEN]    ArrowGeometry: Spitze, Grenzen, Abstand (2 ms)
[BESTANDEN]    GeometryUtil: Winkel- und Quadratrastung (0 ms)
[BESTANDEN]    PixelRect: Auswahlrundung und Clipping (3 ms)
[BESTANDEN]    AnnotationDocument: Add/Undo/Redo/Replace/Remove/Limit (5 ms)
[BESTANDEN]    AnnotationResize: Größengriffe, Rastung und Bildbegrenzung (4 ms)
[BESTANDEN]    Linie, Ellipse, Nummer: Grenzen, Verschieben und Kontrastfarbe (8 ms)
[BESTANDEN]    SoftwareVersion: Parsen, Suffixe und Vergleich (2 ms)
[BESTANDEN]    Hotkey: Modifikatoren, Tasten und Anzeige (4 ms)
[BESTANDEN]    AppSettings: Normalisierung ungültiger Werte (4 ms)
[BESTANDEN]    SettingsStore: JSON-Roundtrip und beschädigte Dateien (64 ms)
[BESTANDEN]    Update: Prüfsummen aus Digest und Release-Notizen (0 ms)
[BESTANDEN]    Update: Aktuelle Version aus der Assembly (0 ms)
[BESTANDEN]    Update: Release-Abruf, Versionsvergleich und Asset-Wahl (16 ms)
[BESTANDEN]    Update: Fehler und Abbruch bei der Prüfung (222 ms)
[BESTANDEN]    Update: Download mit Prüfsumme, Fortschritt und Überschreiben (21 ms)
[BESTANDEN]    Update: Unsichere Downloads werden abgelehnt und aufgeräumt (122 ms)
[BESTANDEN]    Update: Installationsart wird anhand unins000.exe erkannt (2 ms)
[BESTANDEN]    Update: Helfer-Argumente werden gebaut und geparst (3 ms)
[BESTANDEN]    Update: Helfer führt portable und installierte Abläufe aus (9 ms)
[BESTANDEN]    Update: Helfer wartet auf Prozesse und begrenzt Laufzeiten (456 ms)
[BESTANDEN]    Update: Portabler EXE-Ersatz mit Wiederholungen (220 ms)
[BESTANDEN]    Update: Helfer-Launcher legt ab, räumt auf und startet (7 ms)
[BESTANDEN]    Rendering: Komposition aller Annotationen (101 ms)
[BESTANDEN]    BitmapOperations: Zuschneiden und atomares PNG (30 ms)
[BESTANDEN]    BitmapOperations: PNG und JPEG laden (13 ms)
[ÜBERSPRUNGEN] ScreenCapturer: echte Desktopaufnahme
               Die aktuelle Windows-Sitzung ist „Getrennt“ und besitzt keinen aktiven Eingabe-Desktop. GDI-BitBlt kann dort keine Bildschirmpixel liefern. Dieser Test muss in einer aktiven lokalen oder verbundenen RDP-Sitzung ausgeführt werden.
[BESTANDEN]    ScreenCapturer: leere Region wird abgelehnt (0 ms)
[BESTANDEN]    ScreenCapturer: GDI-Aufnahme wird deckend normalisiert (0 ms)
[BESTANDEN]    ScreenCapturer: Mauszeiger wird ins Bild gezeichnet (3 ms)
[BESTANDEN]    ClipboardService: Bild in Zwischenablage (61 ms)
[BESTANDEN]    Oberfläche: Hauptfenster-Workflow (Laden, Stil, Text, Undo, Kopieren, Speichern) (934 ms)
[BESTANDEN]    Oberfläche: Bild öffnen und direkt in bekannte PNG speichern (322 ms)
[BESTANDEN]    Oberfläche: Kopfzeile passt bei Mindestfenstergröße (174 ms)
[BESTANDEN]    Oberfläche: Editor erkennt Größengriffe der Auswahl (3 ms)
[BESTANDEN]    Oberfläche: Neue Werkzeuge entwerfen und Nummern setzen (5 ms)
[BESTANDEN]    Oberfläche: Stiländerungen wirken auf Linie, Ellipse und Nummer (253 ms)
[BESTANDEN]    Oberfläche: Einstellungen anwenden, Hotkey wechseln und speichern (224 ms)
[BESTANDEN]    Oberfläche: Countdown zählt herunter, bricht ab und schließt sich (268 ms)
[BESTANDEN]    Fensteraufnahme: Trefferprüfung, Zuschneiden und Shell-Filter (2 ms)
[BESTANDEN]    Fensteraufnahme: Enumeration liefert nur fremde, zugeschnittene Fenster (4 ms)
[BESTANDEN]    Fensteraufnahme: Hover-Rahmen, Klickauswahl und Skalierung (23 ms)
[BESTANDEN]    Oberfläche: Überlagerung wählt Ansicht passend zum Aufnahmemodus (4 ms)
[BESTANDEN]    Oberfläche: Einstellungsdialog validiert Hotkey-Eingaben (171 ms)
[BESTANDEN]    Update-Oberfläche: Automatische Prüfung zeigt verfügbares Update (234 ms)
[BESTANDEN]    Update-Oberfläche: Automatische Prüfung bleibt bei Fehler und Deaktivierung still (506 ms)
[BESTANDEN]    Update-Oberfläche: Manuelle Prüfung öffnet Dialog und nutzt Ergebnis erneut (402 ms)
[BESTANDEN]    Update-Oberfläche: Standardkonstruktoren erzeugen keinen Update-Dienst (494 ms)
[BESTANDEN]    Update-Oberfläche: Update-Einstellung wird aus dem Dialog gespeichert (485 ms)
[BESTANDEN]    Update-Oberfläche: Dialog zeigt Prüfung, Update und aktuellen Stand (219 ms)
[BESTANDEN]    Update-Oberfläche: Dialog meldet Prüffehler und erlaubt neuen Versuch (112 ms)
[BESTANDEN]    Update-Oberfläche: Dialog lädt herunter und startet den Helfer (138 ms)
[BESTANDEN]    Update-Oberfläche: Abgelehnte Bestätigung verhindert Download (98 ms)

Ergebnis: 53 bestanden, 0 fehlgeschlagen, 1 übersprungen, 54 insgesamt.
```

### Was die einzelnen Tests tatsächlich prüfen

| Test | Geprüfter Inhalt |
| --- | --- |
| RectD | Normalisierung, Enthaltensprüfung, Inflate, negative Größen, Union, Schnitt |
| ArgbColor | `#RGB`, `#ARGB`, `#RRGGBB`, `#AARRGGBB`, `ToHex`/`ToRgbHex`, Ablehnung ungültiger Werte |
| ArrowGeometry | Spitzenlänge/-breite für lange und sehr kurze Pfeile, Null-Länge, Begrenzung, Abstand zur Strecke inkl. Endpunkte und entarteter Strecke |
| GeometryUtil | 0°-, 45°-, 90°-Rastung, Quadratrastung, Nullgröße |
| PixelRect | Rundung der Auswahl, Begrenzung auf Bildgrenzen, Mindestgröße, Ablehnung ungültiger Maße |
| AnnotationDocument | Add, doppelte Ids, Remove, Replace (inkl. No-Op), Reset, Undo/Redo-Verzweigung, Historie auf 100 Schritte begrenzt |
| AnnotationResize | Pfeil: Griffe `Start`/`End`, Rastung auf 45°, Bildbegrenzung, unpassende Griffe; Linie: Griffe an Start und Ende, Verschieben je Endpunkt, 45°-Rastung, Begrenzung; Rechteck: vier Eck-Griffe, fixierte gegenüberliegende Ecke, Quadrat mit Umschalt; Ellipse: vier Eck-Griffe, fixierte Ecke, Kreis mit Umschalt, keine Strecken-Griffe; Nummer und Text: keine Griffe, `Resize` liefert `null`; Null-Argument wird abgelehnt |
| Linie, Ellipse, Nummer | `VisualBounds` von diagonaler und waagerechter Linie (inkl. halber Strichstärke), Linien- und Ellipsen-`Translate` mit Identitätserhalt; Ellipsenbegrenzung; Plakettendurchmesser (`MinimumDiameter` 20, Faktoren 1,5/1,85/2,2 für 1/2/3 Stellen), zentrierte `GetBounds`; Verschieben der Nummer; Ablehnung von Nummer < 1 und Schriftgröße ≤ 0; `GetContrastTextColor` (Weiß auf Rot/Schwarz, Dunkel auf Weiß/Gelb) |
| SoftwareVersion | Parsen von `0.4.0`, `v0.4.0`, `  V0.4.0  `, `0.4.0+59b50ec`, `0.4.0-rc.1`, `0.4.0-rc.1+build.7`, mehrstelligen Teilen; Ablehnung 17 ungültiger Eingaben (leer, zu viele Teile, Buchstaben, negative Teile, Überlauf usw.); `ToString`; numerischer Vergleich (`0.10.0 > 0.4.0`), `<=`/`>=`/`CompareTo`, Vorrang von Major/Minor/Patch |
| Hotkey | Standard-Hotkey (`Strg+Alt+S`), Virtual-Keys, Anzeige in fester Reihenfolge, Gültigkeitsregeln (mindestens ein Modifikator, keine unbekannten Bits/Tasten), Katalog mit 53 Tasten ohne doppelte Virtual-Keys, Fehlerfall bei unbekannter Taste |
| AppSettings | Normalisierung von Schema-Version, ungültigem Hotkey/Modus/Verzögerung, leerem Ordner, transparenter Farbe, nicht angebotenen Größen und `NaN`-Maßen; Standard der Mauszeiger-Option (`false`) und der automatischen Update-Prüfung (`true`), Erhalt gültiger Werte |
| SettingsStore | Fehlende Datei → Standardwerte ohne Warnung; Schreiben und exaktes Zurücklesen (inkl. Hotkey/Modus/`IncludeCursor`/`AutomaticUpdateCheck` in beiden Zuständen); keine `.tmp`-Reste; beschädigtes JSON, leere Datei, neuere Schema-Version, ungültige Einzelwerte → Standardwerte plus Warnung; fehlende Felder (u. a. `IncludeCursor`, `AutomaticUpdateCheck` in alten Dateien) werden mit Standardwerten kombiniert; Schreibfehler werden als Ergebnis gemeldet und lassen keine temporären Dateien zurück |
| Update: Prüfsummen | `IsValidSha256` (64 Hex-Zeichen, Groß-/Kleinschreibung, Ablehnung von 63/65 Zeichen, Nicht-Hex und `null`); `ExtractFromDigest` (`sha256:`-Präfix, Leerraum, Normalisierung auf Kleinschreibung, Ablehnung anderer Verfahren/kurzer Werte); `ExtractFromReleaseNotes` (Tabellenzeilen für Installer und Portable, Asset-Suche ohne Groß-/Kleinschreibung, Ablehnung von 63/65 Zeichen, fremden Zeilen und fehlenden Eingaben) |
| Update: Aktuelle Version | `UpdateService.GetCurrentVersion()` liefert die Informationsversion der App-Assembly ohne Build-Metadaten und ist plausibel (≥ 0.1.0) |
| Update: Release-Abruf | Fake-`HttpMessageHandler`: API-URL `https://api.github.com/repos/paulpf/ShotDesk/releases/latest`, Header Accept/User-Agent/API-Version, JSON-Felder (Tag, Titel, Notizen, Release-Link, Asset-Größen/URLs); Asset-Wahl `ShotDesk-Setup-<Version>.exe` bzw. `ShotDesk.exe`; API-Digest wird bevorzugt, Portable-Prüfsumme aus den Release-Notizen ergänzt; Asset-Suche ohne Groß-/Kleinschreibung; gleiche/ältere Version → kein Update und `Release == null`; minimale API-Antwort ohne Titel/Notizen/`html_url`/Assets wird tolerant ergänzt |
| Update: Fehler und Abbruch | 403 (Rate-Limit-Hinweis auf „später“), 429, 404, 500, ungültiges JSON, JSON-Array/kein Objekt, fehlender Tag, nicht-textlicher Tag, ungültiger Tag `nightly`, Netzwerkfehler (Übersetzung in `UpdateException` mit erhaltener innerer Ausnahme), Zeitüberschreitung, Abbruch durch den Aufrufer → `OperationCanceledException` |
| Update: Download | Fake-Handler: Download-URL und User-Agent, Anlage des Zielordners, bytegenaue Datei, Ergebnis (Pfad, Größe, SHA-256), Fortschrittsmeldungen bis zur vollen Größe (Anteil 1,0), keine `.partial`-Reste, genau eine Datei im Zielordner; erneuter Download überschreibt die vorhandene Datei |
| Update: Unsichere Downloads | Fehlende/ungültige Prüfsumme, HTTP-URL, Asset über 300 MB und `../` im Dateinamen werden ohne Netzwerkzugriff und ohne Anlage des Zielordners abgelehnt; 404, Serverfehler 500, Netzwerkfehler, zu kleine/zu große Datei, falsche Prüfsumme, Stream-Limit trotz kleiner Deklaration, Lese-Zeitüberschreitung, Abbruch während des Downloads und bereits abgebrochener Token lassen keine Dateien oder Teildateien zurück |
| Update: Installationsart | Ohne `unins000.exe` neben der EXE → `Portable`, mit `unins000.exe` → `Installed`; Pfad der EXE und Installationsordner; relativer Pfad wird aufgelöst; ohne Argument wird die laufende Prozessdatei verwendet; Pfad mit Nullzeichen → `UpdateException` |
| Update: Helfer-Argumente | `Create` und `ToArguments` liefern `--apply-update installed/portable <Download> <Ziel-EXE> <PID>` (fünf Argumente); `IsApplyUpdateSwitch` erkennt den Schalter unabhängig von Groß-/Kleinschreibung; `TryParse` liefert denselben Auftrag (Rundreise); Ablehnung von PID 0/negativ/nicht-numerisch, unbekanntem Modus, relativen Pfaden, fehlenden/überzähligen Argumenten, fremdem/fehlendem Schalter sowie ungültigen `Create`-Parametern |
| Update: Helfer-Abläufe | `UpdateHelper.ApplyAsync` mit Attrappen: portabel (warten → EXE ersetzen → starten, kein Installer, kein direkter Ersatz durch den Helfer bei installiert), installiert (warten → Installer mit heruntergeladener Datei → starten), Installer-Exitcode 5 (Meldung mit Code, kein Start), laufende Instanz (Abbruch mit Meldung, keine weiteren Schritte), fehlende Update-Datei (Meldung, kein Start), Startfehler der Ziel-EXE (`UpdateException` mit innerer `Win32Exception`) |
| Update: Helfer wartet | `WaitForProcessExitAsync`: laufender eigener Prozess → `false` nach Zeitlimit, nicht vorhandene PID und PID 0 → sofort `true`, Abbruch → `OperationCanceledException`; ein echt gestarteter, kurzlebiger `cmd`-Prozess wird als beendet erkannt; `RunProcessAndWaitAsync`: Exitcode 7, Zeitüberschreitung beendet `ping`, fehlende Programmdatei → `UpdateException`; `InstallerArguments` ist exakt `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER` |
| Update: Portabler EXE-Ersatz | `ReplaceExecutable`: Ziel wird ersetzt, Quelle bleibt unverändert, keine Hilfsdateien; fehlende Quelle, leerer Zielpfad, 0 Versuche und Abbruch werden abgelehnt; gesperrte Zieldatei → `UpdateException` nach allen Versuchen ohne Beschädigung; Freigabe während der Wiederholungen → Erfolg |
| Update: Helfer-Launcher | Arbeitsordner `<Temp>\ShotDesk\Update\<Version>-<guid>` (eindeutig je Lauf), Download-Unterordner `download`, Helfer-Kopie identisch unter `helper\ShotDesk.exe`; Startinformationen (direkter Start, Arbeitsverzeichnis = Helferordner, `UseShellExecute=false`, Argumente einzeln); fehlende laufende EXE/fehlender Helfer → `UpdateException`; Aufräumen entfernt nur alte Arbeitsordner, frische bleiben; fehlender Basisordner und negatives Mindestalter werden behandelt |
| Rendering | Komposition ohne Annotationen ist pixelgleich zur Vorlage; Pfeilschaft rot, Linie blau mit sichtbarer runder Startkappe, Rechteckrahmen grün, Ellipsenrahmen violett mit ungefüllter Mitte, gelbe Nummern-Plakette mit sichtbarer Ziffer, Textbereich sichtbar verändert; exakte Begrenzungen für Pfeil, Rechteck, Linie, Ellipse und Nummer |
| BitmapOperations | Pixelgenaues Zuschneiden, Ablehnung ungültiger Bereiche, PNG-Signatur, pixelgenauer Save/Load-Roundtrip, Überschreiben mit anderer Größe, keine zurückbleibenden `.tmp`-Dateien |
| BitmapOperations: Laden | `LoadImage` liest geschriebenes PNG und JPEG als deckendes, eingefrorenes `Pbgra32` (Maße und Pixel geprüft); die Datei ist danach nicht gesperrt (Löschen möglich); fehlende, beschädigte und leere Pfade werfen passende Fehler |
| ScreenCapturer (übersprungen) | Echte Aufnahme des virtuellen Desktops – siehe „Nicht ausführbar“ |
| ScreenCapturer (leer) | Leerer Bereich wird mit `ArgumentOutOfRangeException` abgelehnt |
| ScreenCapturer (Normalisierung) | Aus `Bgra32` mit Alpha 0 (wie von WPF für GDI-Bitmaps geliefert; per separater GDI-Probe bestätigt) wird deckendes `Pbgra32` mit unveränderten Farbkanälen; ebenso für `Bgr32` |
| ScreenCapturer (Mauszeiger) | Ein echtes Cursor-Symbol wird per `GetCursorInfo`/`DrawIconEx` in einen GDI-Speicherkontext auf weißer Fläche gezeichnet; im Ergebnis sind dunkle Cursor-Pixel nachweisbar, außerhalb bleibt die Fläche unverändert |
| ClipboardService | `CopyImage` legt ein Bild in die echte Windows-Zwischenablage ab; `Clipboard.GetImage` liefert es mit korrekten Maßen und Pixeln (roter Pfeil, grünes Rechteck, sichtbarer Text) |
| Oberfläche: Hauptfenster-Workflow | Echtes `MainWindow` mit `App.xaml`-Ressourcen: Leerzustand, Laden eines 1600×900-Bildes, „Einpassen“ (wiederholbar stabil), Zoom-Schaltflächen und -Grenzen, Werkzeugumschaltung, Farb-/Linien-/Schriftwahl, Hinzufügen, Ungespeichert-Hinweis/Titel, Undo/Redo über Schaltflächen, Inline-Texteingabe mit Übernehmen und Esc-Verwerfen, Trefferprüfung, Auswahl, Löschen, Kopieren über die Schaltfläche, Speichern über `SaveComposedImage` mit pixelgenauem PNG-Vergleich, Zurücksetzen beim Laden eines zweiten Screenshots |
| Oberfläche: Bild öffnen und speichern | Echtes Hauptfenster mit temporärem Ordner: Leerzustand, Öffnen einer PNG-Datei (Titel, Status, kein Ungespeichert-Hinweis, Standardname, Tooltip), Persistenz des Ordners als letzter Ordner; Änderung und direktes Speichern über `TrySaveInPlace()` sowie Klick auf „Speichern“ schreiben ohne Dialog in dieselbe Datei (PNG enthält Rechteck bzw. Pfeil); Öffnen einer JPEG-Datei: Hinweis auf PNG-Speicherung, Standardname `foto.png`, `TrySaveInPlace()` liefert `false`, JPEG bleibt bytegleich, Tooltip weist auf PNG hin |
| Oberfläche: Kopfzeile | Bei Mindestfenstergröße bleiben Modus-, Verzögerungs-, Mauszeiger-Auswahl, alle Kopfzeilen-Elemente und der neue `UpdateButton` vollständig innerhalb der verfügbaren Breite |
| Oberfläche: Größengriffe | `EditorView` erkennt die Griffpositionen einer ausgewählten Annotation innerhalb der Treffertoleranz und ignoriert Punkte außerhalb |
| Oberfläche: Neue Werkzeuge | Entwürfe für Linie (inkl. 45°-Rastung mit Umschalt) und Ellipse (inkl. Kreis mit Umschalt) aus Ziehstart und Zeiger, Mindestgrößenprüfung, fortlaufende Nummernvergabe ab 1, Weiterzählen nach Löschen (höchste vorhandene Nummer + 1), Auswahl der zuletzt gesetzten Plakette, Trefferprüfung für Linie, Ellipse und Nummer |
| Oberfläche: Stil für neue Typen | Linie-/Ellipse-/Nummer-Schaltflächen schalten das jeweilige Werkzeug; Auswahl einer Linie, Ellipse oder Nummer übernimmt deren Stil in die Werkzeugleiste; Farb-, Stärke- und Schriftgrößenwechsel wirken sofort auf die Auswahl und erhalten Identität, Nummer und nicht betroffene Eigenschaften |
| Oberfläche: Einstellungen anwenden | Echtes Hauptfenster mit temporärem Settings-Store: Übernahme von Hotkey, Aufnahmemodus, Verzögerung, Mauszeiger-Option, Stil und Fenstergröße; Ändern von Modus, Verzögerung und Mauszeiger-Option speichert sofort; ein ungültiger Hotkey (ohne Modifikator) wird abgelehnt, aktiver Hotkey und Registrierung bleiben erhalten; ein gültiger Wechsel auf `Strg+Alt+Umschalt+F11` wird global registriert und gespeichert; Schließen persistiert Hotkey, Modus, Verzögerung, Mauszeiger-Option, Stil, letzten Ordner und Fenstermaße |
| Oberfläche: Countdown | Echtes `CountdownWindow`: direkte Ticks zählen herunter, „Abbrechen“ liefert `Cancelled`, Ablauf liefert `Completed`; Schließen beendet den Dialog; Abbruch-/Abschlussereignis tritt genau einmal auf |
| Fensteraufnahme: Service | `HitTest` respektiert Z-Reihenfolge (oberstes Fenster gewinnt), linke/obere Kante inklusiv, rechte/untere exklusiv; `ClipToBounds` schneidet auf den virtuellen Desktop (auch negative Ursprünge) und verwirft vollständig außerhalb liegende Fenster; Shell-Klassen (u. a. `Progman`, `WorkerW`, `Shell_TrayWnd`, `Shell_SecondaryTrayWnd`, `MultitaskingViewFrame`, `Windows.UI.Core.CoreWindow`, `XamlExplorerHostIslandWindow`) werden erkannt |
| Fensteraufnahme: Enumeration | Echte `EnumWindows`-Enumeration liefert nur fremde, sichtbare, nicht minimierte, nicht cloaked und auf den virtuellen Desktop zugeschnittene Fenster mit nicht leerem Handle und gültigen Grenzen; eigene Prozessfenster und Shell-Fenster fehlen; Reihenfolge entspricht der Z-Reihenfolge |
| Fensteraufnahme: Overlay-Ansicht | `WindowCaptureOverlayView` mit synthetischem Standbild und Fensterliste: Hover markiert das oberste Fenster unter dem Zeiger, Klick liefert dessen Pixelrechteck relativ zum Standbild (auch bei Überlappung und angeschnittenen Fenstern), negative Ursprünge und 0,5-Skalierung werden korrekt umgerechnet; Konstruktorvalidierung |
| Oberfläche: Überlagerung je Modus | `CaptureOverlayWindow.Create` liefert für `Region` die Bereichsansicht, für `Window` die Fensteransicht, setzt Titel, Inhalt und Cursor und lässt sich vor `Show` wieder schließen |
| Oberfläche: Einstellungsdialog | `SettingsWindow` validiert Eingaben (Hotkey ohne Modifikator, ungültige Taste), zeigt die Vorschau und übernimmt die Auswahl erst nach „Übernehmen“; Abbrechen ändert nichts; Update-Checkbox ist mit dem übergebenen Wert vorbelegt, ihre AutomationId ist gesetzt und die Eigenschaft `AutomaticUpdateCheck` spiegelt die Checkbox |
| Update-Oberfläche: Automatische Prüfung | Echtes `MainWindow` mit Fake-Dienst (kein Netzwerk): verzögerte Prüfung startet; währenddessen zeigt der Button „Suche nach Updates…“, ist deaktiviert und der Prüfzustand ist gesetzt; nach verfügbarem Update erscheint „Update X.Y.Z verfügbar“ aktiv im `AccentButton`-Stil mit Tooltip, die Statusleiste meldet „Update X.Y.Z ist verfügbar.“, es startet kein Download, das Fenster bleibt offen und das Ergebnis wird gemerkt |
| Update-Oberfläche: still bei Fehler und Deaktivierung | Fake-Check wirft `UpdateException` → Statusmeldung unverändert, Button wieder normal/aktiv, kein Dialog; mit `AutomaticUpdateCheck=false` erfolgt in der Wartezeit kein Prüfaufruf, der manuelle Button bleibt normal verfügbar |
| Update-Oberfläche: Manuelle Prüfung | Klick auf den Statusleisten-Button öffnet den modalen `UpdateWindow` (im Test per `DispatcherTimer` bedient): genau eine Prüfung, Titel/Version/Release-Notizen/Größe, „Herunterladen und installieren“ und „Später“ sowie „Release-Seite öffnen“ sichtbar, Update-Button während des Dialogs deaktiviert; nach Schließen ist der Button hervorgehoben und aktiv, ein zweiter Klick nutzt das bekannte Ergebnis ohne erneute Prüfung (`CheckCalls == 1`) |
| Update-Oberfläche: Standardkonstruktoren | `new MainWindow()` und `new MainWindow(AppSettings.Default, null, …)` legen ohne Injektion keinen Update-Dienst an (`_updateService` ist `null`), starten keine Prüfung und lassen den Button normal; der Konstruktor wird von Tests ohne Netzwerk verwendet |
| Update-Oberfläche: Update-Einstellung | Echter modaler `SettingsWindow`-Durchlauf mit `SettingsStore` im Temp-Ordner: Checkbox initial an → ausschalten → „Übernehmen“ speichert `AutomaticUpdateCheck=false` (Store und `_settings`), Hotkey bleibt unverändert, Status meldet „Automatische Update-Prüfung deaktiviert.“; erneut öffnen (Checkbox aus vorbelegt) → einschalten → speichern → `true` und Status „Automatische Update-Prüfung aktiviert.“ |
| Update-Oberfläche: Dialogzustände | `UpdateWindow` mit blockierendem Fake-Check: `Checking` zeigt Titel „Suche nach Updates…“, sichtbaren Fortschrittsbereich mit unbestimmtem Balken, ausgeblendetes Release-Panel/Primary und „Abbrechen“; nach Ergebnis `UpdateAvailable` mit Titel, Versionswechsel, Notizen, Installergröße der erkannten Installationsart, sichtbarem Release-Panel, „Herunterladen und installieren“, „Später“ und „Release-Seite öffnen“; zweites Fenster mit aktuellem Stand (`UpToDate`) zeigt „ShotDesk ist aktuell“ samt Version, blendet Primary/Release-Panel aus, Close „Schließen“, kein Download |
| Update-Oberfläche: Prüffehler | Erster Check wirft `UpdateException("Keine Verbindung zu GitHub.")` → Zustand `Error`, Titel „Update nicht möglich“, unveränderte Meldung, „Erneut versuchen“ sichtbar/aktiv, Primary/Release-Panel ausgeblendet, Close „Schließen“; Klick auf „Erneut versuchen“ → zweiter Check erfolgreich → `UpdateAvailable` (`CheckCalls == 2`, Retry ausgeblendet, Close „Später“) |
| Update-Oberfläche: Download und Helfer | `UpdateWindow` mit Fake-Download, der eine Datei schreibt, 50 % meldet, auf ein Gate wartet und dann 100 % meldet: Klick auf Primary → Bestätigung genau einmal, Zustand `Downloading`, Titel „Update 0.4.0 wird heruntergeladen…“, Fortschrittsbalken nicht unbestimmt bei Wert 0,5, Text „50 % · … von …“, Primary ausgeblendet, Close „Abbrechen“, Downloadordner `<work>\download`; nach Freigabe `InstallationStarted`, Vor-Installations-Callback genau einmal, Arbeitsordner für 0.4.0, Helfer-Kopie unter `<work>\helper\ShotDesk.exe` existiert, Kommando enthält `Portable`, Downloadpfad, Ziel-EXE und aktuelle Prozess-ID, genau ein Download, Fenster geschlossen |
| Update-Oberfläche: Bestätigung abgelehnt | `confirmInstallation` liefert `false` → kein Download (`DownloadCalls == 0`), Zustand bleibt `UpdateAvailable`, Fenster bleibt offen und sichtbar, Primary bleibt sichtbar |

### Artefakte des Testlaufs

Im Ordner `artifacts\verification\` (nicht versioniert) entstehen u. a.:
- `log.txt` – vollständiges Protokoll des letzten Laufs
- `komposition-annotiert.png` – Komposition aus Pfeil, Linie, Rechteck, Ellipse, Nummer und Text auf Testhintergrund
- `zwischenablage-ergebnis.png` – Bild, das aus der Zwischenablage zurückgelesen wurde
- `ui-gespeichert.png` – vom echten Hauptfenster gespeichertes PNG
- `png-roundtrip.png` – per atomarem Speichern geschriebenes und zurückgelesenes PNG
- `ui-file-test\` – PNG/JPEG-Dateien und Einstellungen des Öffnen-/Speichern-Tests
- `ui-update-settings-test\` – Einstellungsdatei des Update-Einstellungs-Tests
- `settings-test\`, `ui-settings-test\`, `update-tests\` – temporäre Testdaten der Settings- und Update-Tests (Helfer-, Download- und Ersetzungstests räumen ihre Unterordner am Ende auf; der Download-/Dialog-Test entfernt seinen `ui-update-download-test`-Ordner)

## Prüfung gegen die echte GitHub-API und das 0.3.0-Release

Die Verifikationssuite verwendet bewusst keine echten Netzwerkzugriffe. Zusätzlich wurde
in einem temporären, nicht versionierten Konsolenprojekt (Referenz auf die gebaute
`ShotDesk.dll` und `ShotDesk.Core.dll`) `UpdateService.CreateDefault()` gegen die echte
GitHub-API und das veröffentlichte 0.3.0-Release geprüft:

- `GetCurrentVersion()` → `0.4.0`.
- `CheckForUpdatesAsync(0.4.0)` → neueste Version `0.3.0`, `IsUpdateAvailable = false`,
  `Release = null` (die gebaute Version ist neuer als das aktuellste Release).
- `CheckForUpdatesAsync(0.2.0)` (simulierte ältere Version) → neueste Version `0.3.0`,
  `IsUpdateAvailable = true`, Release `v0.3.0` mit 2 Assets.
- Gewähltes portables Asset: `ShotDesk.exe`, 65.025.314 Bytes, Prüfsumme
  `298d43c199821c07c1eb97f71078d93986c2fe8d75ed417c3b41c199dbafa4d3` (aus dem
  API-Digest).
- `DownloadAsync` in einen temporären Ordner: Fortschrittsmeldungen bei 16.536,
  16.264.064, 32.521.442, 48.771.328 und 65.025.314 Bytes; Dauer 3,9 s; Ergebnis
  `SizeBytes = 65.025.314`, `Sha256 = 298d43c1…`; die nachträglich über die Datei neu
  berechnete SHA-256 stimmte mit der erwarteten und der bekannten 0.3.0-Prüfsumme überein;
  keine `.partial`-Datei; die heruntergeladene Datei wurde anschließend gelöscht.

Damit sind API-Abruf, JSON-Parsing, Digest-Auswertung, HTTPS-Download, Fortschritt und
Integritätsprüfung einmal real gegen GitHub bestätigt. **Nicht** bestätigt ist damit der
interaktive Update-Ablauf in der Oberfläche (Dialog, Helferprozess, Installer-Upgrade,
portabler Selbstersatz, Neustart) – siehe die folgenden Abschnitte.

## Nach Veröffentlichung von 0.4.0: Live-Check und realer Update-Helferlauf

Das Release `v0.4.0` wurde am 2026-12-30 veröffentlicht
(<https://github.com/paulpf/ShotDesk/releases/tag/v0.4.0>). Die beiden Assets hatten
dieselben Größen und SHA-256-Prüfsummen wie die lokal gebauten und oben geprüften
Artefakte (GitHub-API-`digest`: `sha256:4735b557…` für den Installer und
`sha256:9c1e352f…` für die portable EXE). Anschließend wurden zwei weitere Läufe in
derselben getrennten Sitzung ausgeführt (Skripte und Protokolle unter
`C:\Users\Dev1\AppData\Local\Temp\opencode\`, nicht versioniert).

### Live-Check des Update-Dienstes gegen das 0.4.0-Release

`update-live-check` (Log `update-live-check-0.4.0.log`, Exitcode 0):

- `GetCurrentVersion()` → `0.4.0`.
- `CheckForUpdatesAsync(0.4.0)` → neueste Version `0.4.0`, `IsUpdateAvailable = false`,
  `Release = null`.
- `CheckForUpdatesAsync(0.2.0)` (simulierte ältere Version) → neueste Version `0.4.0`,
  `IsUpdateAvailable = true`, Release `v0.4.0` mit 2 Assets.
- Gewähltes portables Asset: `ShotDesk.exe`, 65.053.664 Bytes, Prüfsumme
  `9c1e352fa845b065dd127036d005aa8427fb2347bebf65c8245bb8c5ad639bc8` (API-Digest).
- `DownloadAsync` in einen temporären Ordner: Fortschrittsmeldungen bis 65.053.664
  Bytes, Dauer 8,4 s, Ergebnis-SHA-256 `9c1e352f…`, identisch mit API-Digest und lokaler
  Datei; keine `.partial`-Datei; Downloadordner anschließend gelöscht.

### Realer Helferprozess und Upgrade 0.3.0 → 0.4.0

`shotdesk-0.4.0-update-e2e.ps1` (Log `shotdesk-0.4.0-update-e2e.log`, Exitcode 0,
`E2E_OK`) führte die veröffentlichte 0.4.0-EXE als Helfer mit `--apply-update` aus. Die
0.3.0-Artefakte wurden dafür von GitHub geladen und über ihre SHA-256 geprüft. Als
„alte“ laufende Anwendung diente jeweils ein kurzlebiger `ping`-Prozess, dessen PID der
Helfer erhielt.

| Prüfung | Vorgehen | Ergebnis |
| --- | --- | --- |
| Portable EXE-Selbstersatz | Kopie der veröffentlichten 0.3.0-EXE als Ziel, Kopie der 0.4.0-EXE als Helfer, Aufruf `--apply-update portable <Download> <Ziel-EXE> <PID>` | Helfer endete nach 4,3 s (Warten auf die alte PID) mit Exitcode 0; Ziel-EXE danach 0.4.0.0 mit SHA-256 `9C1E352F…`; die gestartete App erschien mit Titel „ShotDesk - Screenshot-Editor“ und ließ sich sauber schließen |
| Installiertes Upgrade | 0.3.0-Installer still installiert (Dateiversion 0.3.0.0), dann Kopie der 0.4.0-EXE als Helfer mit `--apply-update installed <ShotDesk-Setup-0.4.0.exe> <installierte EXE> <PID>` | Helfer endete nach 6,2 s mit Exitcode 0; installierte EXE danach 0.4.0.0 (Produktversion `0.4.0+41a18f5…`, SHA-256 `9C1E352F…`); gestartete App mit Titel „ShotDesk - Screenshot-Editor“ ließ sich sauber schließen |
| Deinstallation | `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | Exitcode 0; keine Rückstände (`Remaining=none`) |

Damit sind der reale Helferprozess, das Warten auf das Ende der alten PID, der stille
Inno-Setup-Lauf als Upgrade von 0.3.0 auf 0.4.0, der portable EXE-Selbstersatz und der
Neustart der aktualisierten App auf den veröffentlichten Artefakten bestätigt. **Nicht**
bestätigt bleibt die Verkettung in der Oberfläche selbst: Klick auf „Herunterladen und
installieren“, Bestätigungs- und Dirty-`MessageBox`, Beenden ohne zweite Dirty-Abfrage,
Start des Helfers durch `UpdateWindow`/`MainWindow` sowie das Aufräumen alter
Arbeitsordner beim echten App-Start. Diese Teile sind durch UI-Tests mit Attrappen bzw.
Code-Prüfung abgedeckt (das Aufräumen selbst zusätzlich durch `UpdateTests`); ein
vollständiger Klick-Durchlauf in einer aktiven Sitzung steht weiter aus.

## Installer- und Startprüfung

Zusätzlich zum Build wurden die finalen Artefakte (Stand des letzten Builds nach den
letzten Codeänderungen) praktisch geprüft:

| Prüfung | Vorgehen | Ergebnis |
| --- | --- | --- |
| Portable EXE (Start/Beenden) | `artifacts\publish\win-x64\ShotDesk.exe` gestartet, bis zum sichtbaren Hauptfenster gewartet, dann `CloseMainWindow()` | Prozess läuft und antwortet, Fenstertitel „ShotDesk - Screenshot-Editor“, Dateiversion 0.4.0.0, Produktversion `0.4.0+41a18f584c70cf23a7efdc10f1d82662fa0e637c`, Exitcode 0 |
| Einstellungsdatei beim Beenden | Nach dem Start/Beenden `%APPDATA%\ShotDesk\settings.json` gelesen | Datei wird beim Beenden angelegt; geprüft: `SchemaVersion: 1`, `AutomaticUpdateCheck: true`, `WindowWidth: 1240`, `WindowHeight: 800` |
| Defekte Einstellungsdatei | `settings.json` mit `{ kaputtes JSON` überschrieben, App gestartet und beendet | App startet und beendet sich mit Exitcode 0; die Datei wird beim Beenden mit gültigen Standardwerten (`SchemaVersion: 1`, `AutomaticUpdateCheck: true`) neu geschrieben |
| Einzelinstanz | zweite Instanz bei laufender erster gestartet | zweite Instanz zeigt den Hinweis „ShotDesk läuft bereits“ (Fenstertitel „ShotDesk“) und endet nach Schließen mit Exitcode 0; die erste Instanz läuft unverändert weiter und endet sauber |
| Silent-Installation in den Standardpfad | `ShotDesk-Setup-0.4.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /LOG=…` (ohne `/DIR`) | Exitcode 0; Protokoll bestätigt `C:\Users\Dev1\AppData\Local\Programs\ShotDesk\ShotDesk.exe`, `unins000.exe` und die Startmenü-Verknüpfung; Uninstall-Registrierung vorhanden |
| Installierte App | installierte `ShotDesk.exe` gestartet, bis zum Hauptfenster gewartet, dann `CloseMainWindow()` | Prozess läuft und antwortet, Fenstertitel „ShotDesk - Screenshot-Editor“, Dateiversion 0.4.0.0, Produktversion `0.4.0+41a18f584c70cf23a7efdc10f1d82662fa0e637c`, Exitcode 0 |
| Deinstallation | `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | Exitcode 0; Standardordner, Startmenü-Verknüpfung und Uninstall-Registrierung entfernt (Rückstandskontrolle: keine Reste) |

Der Installer wurde in den Standardpfad installiert und danach wieder deinstalliert;
auf dem System verbleibt keine ShotDesk-Installation aus dem Test. Die temporäre
Einstellungsdatei und das Installationsprotokoll aus den Tests wurden anschließend
entfernt. Die Update-Prüfung der gestarteten App während der Smoke-Tests wurde nicht
gezielt beobachtet (die Fenster wurden jeweils zügig wieder geschlossen); die
automatische Prüfung mit injiziertem Dienst ist durch die UI-Tests abgedeckt.

SHA-256 der geprüften Artefakte:

| Artefakt | Größe | SHA-256 |
| --- | --- | --- |
| `ShotDesk.exe` | 62,04 MB (65.053.664 Bytes) | `9C1E352FA845B065DD127036D005AA8427FB2347BEBF65C8245BB8C5AD639BC8` |
| `ShotDesk-Setup-0.4.0.exe` | 57,22 MB (59.998.716 Bytes) | `4735B55701C268F5769FB2C325F29216C2BD6130D12323582A3D039600E00471` |

## Nicht ausführbar in dieser Umgebung

Folgende Punkte konnten in der getrennten RDP-Sitzung **nicht** ausgeführt werden und
sind daher **nicht als getestet** anzusehen:

1. **Echte Bildschirmaufnahme** über `ScreenCapturer.CaptureVirtualScreen` /
   `CaptureRegion` (GDI-`BitBlt` vom Desktop). Der zugehörige Test wird als
   übersprungen gemeldet. Geprüft wurden nur die Bereichsvalidierung, die
   Pixel-Normalisierung des Ergebnisses, das Zeichnen eines Cursor-Symbols in einen
   GDI-Speicherkontext und die fehlerfreie Kompilierung; der eigentliche
   `BitBlt`-Aufruf konnte nie mit einem gültigen Desktop ausgeführt werden.
2. **Mauszeiger im echten Desktop-Snapshot:** Position, DPI-Skalierung und
   Alpha-Darstellung des per `DrawIconEx` gezeichneten Cursors im tatsächlichen
   Bildschirmfoto sowie das Verhalten bei fehlenden Rechten oder Sonder-Cursorn.
   Geprüft wurde das Zeichnen eines echten Cursor-Symbols in einen GDI-Speicherkontext
   und die Options-Persistenz.
3. **Interaktive Aufnahmegeste (Bereich):** Klick auf „Aufnehmen“, Ausblenden des
   Hauptfensters, Anzeige und Bedienung des Auswahl-Overlays mit der Maus, Zuschneiden
   des Ergebnisses.
4. **Fensterauswahl per Maus:** Hover über echte fremde Anwendungsfenster mit
   sichtbarem Rahmen, Titel und Größen-Badge sowie Klick auf das gewünschte Fenster.
   Geprüft wurden die reale `EnumWindows`-Enumeration, die Treffer- und
   Clipping-Logik sowie die Hover-/Klickauswahl mit synthetischem Standbild und
   synthetischer Fensterliste; die visuelle Darstellung auf einem aktiven Desktop
   wurde nicht abgenommen.
5. **Verzögerte Aufnahme mit realem Timer:** Anzeige des Countdown-Fensters am
   Bildschirm, Ausblenden vor der Aufnahme und Abbruch per Esc/„Abbrechen“/Schließen
   mit echter Maus-/Tastatureingabe. Die Zustandslogik wurde über direkte Ticks und
   Schaltflächenbefehle auf einem STA-Thread geprüft.
6. **Echte Mausgesten im Editor:** Aufziehen von Pfeil, Linie, Rechteck und Ellipse,
   Setzen von Nummern per Klick, Verschieben per Drag, Ziehen der Größengriffe,
   Einblenden und Fokussieren des Inline-Textfelds durch einen Klick, Zoom per
   Strg+Mausrad. Die zugrunde liegenden Berechnungen, die Entwürfe, die
   Größengriff-Erkennung, die Textübernahme, Trefferprüfung und Schaltflächenbefehle
   wurden programmatisch geprüft, nicht aber die WPF-Mausereigniskette.
7. **Windows-Dateidialoge** (`SaveFileDialog`, `OpenFileDialog`) und die daran
   gekoppelte Überschreib-/Abbrechen-Logik. Das eigentliche Öffnen, direkte Speichern
   in bekannte PNG-Dateien, Speichern von Nicht-PNG-Quellen als PNG, die Persistenz
   des letzten Ordners und die Zustandsänderungen danach wurden über
   `OpenImageFromFile`/`SaveCurrentImage` und die Settings-Tests geprüft.
8. **Globaler Hotkey** über `WM_HOTKEY`, die Reaktion auf eine belegte Kombination
   durch ein anderes Programm sowie der Wechsel über den Einstellungsdialog mit
   anschließender echter Tastenkombination. Registrierung/Abmeldung liefen beim
   Starten und Schließen des Hauptfensters fehlerfrei durch; die Änderung und das
   Rollback wurden programmatisch geprüft. Eine echte Tastenkombination konnte nicht
   gesendet werden.
9. **Visuelle Abnahme der WPF-Oberfläche am Bildschirm** (inklusive Update-Button in
   der Statusleiste und Update-Dialog): `PrintWindow` und `RenderTargetBitmap` liefern
   in der getrennten Sitzung erwartungsgemäß leere Inhalte. Der Start, der Fenstertitel,
   die Ereignisverdrahtung und alle Zustände wurden daher programmatisch geprüft, nicht
   durch Augenschein.
10. **Mehrere Monitore mit unterschiedlicher DPI-Skalierung.**
11. **Interaktive Update-Bedienung:** der echte Klick auf „Nach Updates suchen“, die
    sichtbare Hervorhebung des Update-Buttons, das Erscheinungsbild des
    `UpdateWindow`, das Öffnen der Release-Seite im Standardbrowser, Fehler- und
    Retry-Anzeigen sowie die echten `MessageBox`-Dialoge (Dirty-Warnung vor der
    Installation, Fehlermeldungen des Helfers). Die Zustandslogik und die
    Dialoginhalte wurden mit Fake-Dienst und `DispatcherTimer` geprüft, die
    MessageBox-Pfade nur im Code nachvollzogen.
12. **Update-Ablauf in der Oberfläche:** Herunterladen über die Oberfläche, Bestätigungs-
    und Dirty-`MessageBox`, Beenden ohne zweite Dirty-Abfrage, Start des Helfers durch
    `UpdateWindow`/`MainWindow` sowie das Aufräumen alter Arbeitsordner beim echten
    App-Start (die Cleanup-Funktion selbst ist in `UpdateTests` geprüft). Der reale
    Helferprozess (Warten auf die alte PID, stiller Inno-Setup-Lauf als Upgrade 0.3.0 →
    0.4.0, portabler EXE-Selbstersatz, Neustart der aktualisierten App) wurde nach
    Veröffentlichung von 0.4.0 programmatisch auf den Release-Artefakten ausgeführt und
    bestätigt (siehe Abschnitt „Nach Veröffentlichung von 0.4.0“); die Dialog-Verdrahtung
    bis zum Helferstart ist mit Attrappen getestet.
13. **Automatische Prüfung im echten App-Start mit realem Netzwerk:** Der reale
    API-/Download-Lauf wurde über ein separates Prüfprogramm gegen `UpdateService`
    durchgeführt (siehe oben); das Verhalten der gestarteten App nach drei Sekunden
    (Statusmeldung, hervorgehobener Button) wurde nicht am Bildschirm beobachtet. Die
    Erfolgs- und Fehlerpfade sind mit injiziertem Fake-Dienst getestet.
14. **Abbrechen und Wiederholen eines echten Netzwerk-Downloads** in der Oberfläche
    sowie das Verhalten von Proxy-/Firewall-Umgebungen. Abbruch, Timeout und
    Fehlerpfade sind gegen Fake-`HttpMessageHandler` geprüft.

## Checkliste für eine aktive Sitzung

Auf einem Rechner mit aktivem, angemeldetem Desktop (lokal oder verbundene RDP-Sitzung)
sollten folgende Schritte einmal manuell durchgeführt werden:

- [ ] `dotnet run --project tests\ShotDesk.Verification -c Release -- --output artifacts\verification`
      ausführen. Erwartung: **54 bestanden, 0 übersprungen** (der Desktopaufnahme-Test
      läuft dann echt und prüft Maße, Format, Bildinhalt und speichert `desktop-aufnahme.png`).
- [ ] ShotDesk starten, `Strg+Alt+S` drücken: Hauptfenster verschwindet, abgedunkelter
      Desktop erscheint, Auswahlkasten mit Größenanzeige folgt der Maus.
- [ ] Rechtsklick und Esc im Overlay: Rückkehr zum Hauptfenster, vorheriger Screenshot
      bleibt unverändert.
- [ ] Bereich aufziehen: Screenshot erscheint zugeschnitten im Editor, Zoom passt sich
      ein (≤ 100 %).
- [ ] In der Kopfzeile Modus **Fenster** wählen und aufnehmen: Hover über mehrere
      Fenster (auch überlappende und angeschnittene) zeigt Rahmen, Titel und Größe des
      jeweils obersten Fensters; Linksklick schneidet es zu, Rechtsklick/Esc bricht ab.
- [ ] In der Kopfzeile Verzögerung **3 s** wählen und aufnehmen: Hauptfenster
      verschwindet, Countdown erscheint mittig und zählt herunter; nach Ablauf ist der
      Countdown nicht im Screenshot. Erneut starten und mit Esc, „Abbrechen“ sowie
      Schließen abbrechen.
- [ ] Checkbox **Mauszeiger** aktivieren, aufnehmen und im Screenshot prüfen, dass der
      Zeiger an der erwarteten Stelle mit passender Größe sichtbar ist; Option
      deaktivieren und erneut prüfen, dass er fehlt. Danach Neustart: Die Option bleibt
      erhalten.
- [ ] Einstellungen öffnen, Hotkey z. B. auf `Strg+Alt+F9` ändern, übernehmen, ein
      anderes Programm starten/fokussieren und den neuen Hotkey drücken. Danach eine
      bereits belegte Kombination testen: Meldung erscheint, der vorherige Hotkey
      funktioniert weiter. Einstellungen und Modus/Verzögerung nach Neustart prüfen.
- [ ] **Updates (Automatik):** Mit Standardeinstellungen (Automatische Prüfung an) und
      Internetzugang starten. Nach ca. 3 s erscheint entweder keine Änderung (aktuelle
      Version ist neueste) oder in der Statusleiste der hervorgehobene Button **Update
      X.Y.Z verfügbar** samt Statusmeldung. Ohne Netzwerk starten: keine Fehlermeldung,
      Button bleibt **Nach Updates suchen**.
- [ ] **Updates (Abschalten):** In den Einstellungen **Beim Start automatisch nach
      Updates suchen** deaktivieren, übernehmen, neu starten: Beim Start erfolgt keine
      automatische Prüfung; der Button **Nach Updates suchen** bleibt manuell nutzbar.
- [ ] **Updates (Dialog):** Auf **Nach Updates suchen** klicken: Der Dialog zeigt
      „Suche nach Updates…“, danach den aktuellen Stand oder ein verfügbares Update mit
      Version, Release-Notizen und Größe. **Später** und **Schließen** beenden den
      Dialog; **Release-Seite öffnen** öffnet die GitHub-Releaseseite im Browser. Bei
      getrennter Netzwerkverbindung erscheint eine Fehlermeldung mit **Erneut
      versuchen**; nach Verbindungswiederherstellung führt der neue Versuch zum Erfolg.
- [ ] **Updates (Installation, installierte Kopie):** Mit einer älteren Installation
      (z. B. 0.3.0 aus dem Installer) und veröffentlichtem 0.4.0-Release in der App
      **Herunterladen und installieren** wählen. Bestätigung und ggf. Dirty-Warnung
      (bei ungespeicherten Änderungen; Standard Nein) prüfen, Download mit Fortschritt
      beobachten, einmal **Abbrechen** testen (Teildatei verschwindet) und erneut
      starten. Nach erfolgreichem Download beendet sich ShotDesk, der Helfer
      installiert still, und die aktualisierte App startet mit neuer Version; im
      Task-Manager ist kein dauerhafter Helferprozess sichtbar.
- [ ] **Updates (Installation, portable Kopie):** Denselben Ablauf mit der portablen
      `ShotDesk.exe` in einem schreibbaren Ordner wiederholen: Die Datei wird ersetzt
      und neu gestartet; der Installer wird nicht verwendet. Mit schreibgeschütztem
      Zielordner die klare Fehlermeldung des Helfers prüfen.
- [ ] **Updates (Aufräumen):** Nach einem Update prüfen, dass unter
      `%TEMP%\ShotDesk\Update` die Arbeitsordner der letzten 24 Stunden verbleiben und
      beim nächsten regulären Start nach Ablauf von 24 Stunden entfernt werden
      (Best effort).
- [ ] `%APPDATA%\ShotDesk\settings.json` öffnen und nach einer Sitzung mit Änderungen
      (Stil, Fenstergröße, letzter Speicherordner, `AutomaticUpdateCheck`) den Inhalt
      kontrollieren; die Datei anschließend beschädigen und neu starten
      (Standardwerte plus Hinweis).
- [ ] Pfeil, Linie, Rechteck, Ellipse, Nummer und Text mit der Maus zeichnen; bei
      Linie/Ellipse Umschalt gedrückt halten (45° bzw. Kreis). Nummer mehrfach klicken
      und prüfen, dass die Nummern fortlaufend steigen und die Ziffernfarbe je nach
      Plakettenfarbe hell bzw. dunkel ist. Text mit Enter übernehmen, erneut Text
      tippen und mit Esc verwerfen, Text mit Umschalt+Enter mehrzeilig machen.
- [ ] Auswahlwerkzeug: Annotation anklicken, verschieben, Stil in der Werkzeugleiste
      ändern (Farbe, Linie, Schrift), mit Entf löschen und mit Strg+Z wiederherstellen.
- [ ] Pfeil, Linie, Rechteck und Ellipse auswählen und die Größengriffe ziehen; mit
      Umschalt die Rastung prüfen, über den Bildrand hinausziehen und prüfen, dass die
      Annotation im Bild bleibt. Sehr kleine Ergebnisse werden verworfen.
- [ ] Screenshot als PNG speichern; danach ändern und **Speichern** (`Strg+S`) drücken:
      Die Datei wird ohne Dialog aktualisiert. Mit **Speichern unter…** eine neue Datei
      anlegen und die Überschreib-Rückfrage prüfen.
- [ ] **Öffnen…** (`Strg+O`) mit einem PNG und einem JPEG testen: Beide erscheinen im
      Editor; nach Änderungen speichert `Strg+S` beim PNG direkt in die Datei, beim JPEG
      öffnet sich der Dialog mit `.png`-Endung und das JPEG bleibt unverändert.
- [ ] „Kopieren“ und in Paint oder einem Chatprogramm einfügen.
- [ ] Fenster mit ungespeicherten Änderungen schließen: Rückfrage erscheint.
- [ ] Optional mit zweitem Monitor unterschiedlicher Skalierung wiederholen.

Rückmeldungen zu Fehlern in diesen Punkten können direkt anhand der Schritte
reproduziert werden; die Protokolle landen bei Bedarf in `artifacts\verification`.
