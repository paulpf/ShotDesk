# Verifikationsbericht – ShotDesk 0.3.0

Stand: 2026-12-29. Alle Angaben beruhen auf tatsächlich ausgeführten Läufen in der
unten beschriebenen Umgebung. Was nicht ausgeführt werden konnte, ist ausdrücklich
als solches gekennzeichnet.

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
4. Inno Setup → `artifacts\installer\ShotDesk-Setup-0.3.0.exe` (57,2 MB).

## Ergebnis der Verifikationssuite

```
ShotDesk – Verifikation v0.3.0
Betriebssystem : Microsoft Windows NT 10.0.28000.0
Runtime        : .NET 10.0.12
Architektur    : X64
Interaktiv     : True
Sitzung        : Getrennt (kein aktiver Eingabe-Desktop)
Ausgabeordner  : D:\Github\screenshot-tool\artifacts\verification

[BESTANDEN]    RectD: Normalisierung, Union und Schnitt
[BESTANDEN]    ArgbColor: Hex-Formate und Ungültiges
[BESTANDEN]    ArrowGeometry: Spitze, Grenzen, Abstand
[BESTANDEN]    GeometryUtil: Winkel- und Quadratrastung
[BESTANDEN]    PixelRect: Auswahlrundung und Clipping
[BESTANDEN]    AnnotationDocument: Add/Undo/Redo/Replace/Remove/Limit
[BESTANDEN]    AnnotationResize: Größengriffe, Rastung und Bildbegrenzung
[BESTANDEN]    Linie, Ellipse, Nummer: Grenzen, Verschieben und Kontrastfarbe
[BESTANDEN]    Hotkey: Modifikatoren, Tasten und Anzeige
[BESTANDEN]    AppSettings: Normalisierung ungültiger Werte
[BESTANDEN]    SettingsStore: JSON-Roundtrip und beschädigte Dateien
[BESTANDEN]    Rendering: Komposition aller Annotationen
[BESTANDEN]    BitmapOperations: Zuschneiden und atomares PNG
[BESTANDEN]    BitmapOperations: PNG und JPEG laden
[ÜBERSPRUNGEN] ScreenCapturer: echte Desktopaufnahme
               Die aktuelle Windows-Sitzung ist „Getrennt“ und besitzt keinen aktiven Eingabe-Desktop.
               GDI-BitBlt kann dort keine Bildschirmpixel liefern. Dieser Test muss in einer aktiven
               lokalen oder verbundenen RDP-Sitzung ausgeführt werden.
[BESTANDEN]    ScreenCapturer: leere Region wird abgelehnt
[BESTANDEN]    ScreenCapturer: GDI-Aufnahme wird deckend normalisiert
[BESTANDEN]    ScreenCapturer: Mauszeiger wird ins Bild gezeichnet
[BESTANDEN]    ClipboardService: Bild in Zwischenablage
[BESTANDEN]    Oberfläche: Hauptfenster-Workflow (Laden, Stil, Text, Undo, Kopieren, Speichern)
[BESTANDEN]    Oberfläche: Bild öffnen und direkt in bekannte PNG speichern
[BESTANDEN]    Oberfläche: Kopfzeile passt bei Mindestfenstergröße
[BESTANDEN]    Oberfläche: Editor erkennt Größengriffe der Auswahl
[BESTANDEN]    Oberfläche: Neue Werkzeuge entwerfen und Nummern setzen
[BESTANDEN]    Oberfläche: Stiländerungen wirken auf Linie, Ellipse und Nummer
[BESTANDEN]    Oberfläche: Einstellungen anwenden, Hotkey wechseln und speichern
[BESTANDEN]    Oberfläche: Countdown zählt herunter, bricht ab und schließt sich
[BESTANDEN]    Fensteraufnahme: Trefferprüfung, Zuschneiden und Shell-Filter
[BESTANDEN]    Fensteraufnahme: Enumeration liefert nur fremde, zugeschnittene Fenster
[BESTANDEN]    Fensteraufnahme: Hover-Rahmen, Klickauswahl und Skalierung
[BESTANDEN]    Oberfläche: Überlagerung wählt Ansicht passend zum Aufnahmemodus
[BESTANDEN]    Oberfläche: Einstellungsdialog validiert Hotkey-Eingaben

Ergebnis: 31 bestanden, 0 fehlgeschlagen, 1 übersprungen, 32 insgesamt.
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
| Hotkey | Standard-Hotkey (`Strg+Alt+S`), Virtual-Keys, Anzeige in fester Reihenfolge, Gültigkeitsregeln (mindestens ein Modifikator, keine unbekannten Bits/Tasten), Katalog mit 53 Tasten ohne doppelte Virtual-Keys, Fehlerfall bei unbekannter Taste |
| AppSettings | Normalisierung von Schema-Version, ungültigem Hotkey/Modus/Verzögerung, leerem Ordner, transparenter Farbe, nicht angebotenen Größen und `NaN`-Maßen; Standard der Mauszeiger-Option (`false`), Erhalt gültiger Werte |
| SettingsStore | Fehlende Datei → Standardwerte ohne Warnung; Schreiben und exaktes Zurücklesen (inkl. Hotkey/Modus/`IncludeCursor`); keine `.tmp`-Reste; beschädigtes JSON, leere Datei, neuere Schema-Version, ungültige Einzelwerte → Standardwerte plus Warnung; fehlende Felder (u. a. `IncludeCursor`) werden mit Standardwerten kombiniert; Schreibfehler werden als Ergebnis gemeldet und lassen keine temporären Dateien zurück |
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
| Oberfläche: Kopfzeile | Bei Mindestfenstergröße bleiben Modus-, Verzögerungs-, Mauszeiger-Auswahl und alle Kopfzeilen-Elemente vollständig innerhalb der verfügbaren Breite |
| Oberfläche: Größengriffe | `EditorView` erkennt die Griffpositionen einer ausgewählten Annotation innerhalb der Treffertoleranz und ignoriert Punkte außerhalb |
| Oberfläche: Neue Werkzeuge | Entwürfe für Linie (inkl. 45°-Rastung mit Umschalt) und Ellipse (inkl. Kreis mit Umschalt) aus Ziehstart und Zeiger, Mindestgrößenprüfung, fortlaufende Nummernvergabe ab 1, Weiterzählen nach Löschen (höchste vorhandene Nummer + 1), Auswahl der zuletzt gesetzten Plakette, Trefferprüfung für Linie, Ellipse und Nummer |
| Oberfläche: Stil für neue Typen | Linie-/Ellipse-/Nummer-Schaltflächen schalten das jeweilige Werkzeug; Auswahl einer Linie, Ellipse oder Nummer übernimmt deren Stil in die Werkzeugleiste; Farb-, Stärke- und Schriftgrößenwechsel wirken sofort auf die Auswahl und erhalten Identität, Nummer und nicht betroffene Eigenschaften |
| Oberfläche: Einstellungen anwenden | Echtes Hauptfenster mit temporärem Settings-Store: Übernahme von Hotkey, Aufnahmemodus, Verzögerung, Mauszeiger-Option, Stil und Fenstergröße; Ändern von Modus, Verzögerung und Mauszeiger-Option speichert sofort; ein ungültiger Hotkey (ohne Modifikator) wird abgelehnt, aktiver Hotkey und Registrierung bleiben erhalten; ein gültiger Wechsel auf `Strg+Alt+Umschalt+F11` wird global registriert und gespeichert; Schließen persistiert Hotkey, Modus, Verzögerung, Mauszeiger-Option, Stil, letzten Ordner und Fenstermaße |
| Oberfläche: Countdown | Echtes `CountdownWindow`: direkte Ticks zählen herunter, „Abbrechen“ liefert `Cancelled`, Ablauf liefert `Completed`; Schließen beendet den Dialog; Abbruch-/Abschlussereignis tritt genau einmal auf |
| Fensteraufnahme: Service | `HitTest` respektiert Z-Reihenfolge (oberstes Fenster gewinnt), linke/obere Kante inklusiv, rechte/untere exklusiv; `ClipToBounds` schneidet auf den virtuellen Desktop (auch negative Ursprünge) und verwirft vollständig außerhalb liegende Fenster; Shell-Klassen (u. a. `Progman`, `WorkerW`, `Shell_TrayWnd`, `Shell_SecondaryTrayWnd`, `MultitaskingViewFrame`, `Windows.UI.Core.CoreWindow`, `XamlExplorerHostIslandWindow`) werden erkannt |
| Fensteraufnahme: Enumeration | Echte `EnumWindows`-Enumeration liefert nur fremde, sichtbare, nicht minimierte, nicht cloaked und auf den virtuellen Desktop zugeschnittene Fenster mit nicht leerem Handle und gültigen Grenzen; eigene Prozessfenster und Shell-Fenster fehlen; Reihenfolge entspricht der Z-Reihenfolge |
| Fensteraufnahme: Overlay-Ansicht | `WindowCaptureOverlayView` mit synthetischem Standbild und Fensterliste: Hover markiert das oberste Fenster unter dem Zeiger, Klick liefert dessen Pixelrechteck relativ zum Standbild (auch bei Überlappung und angeschnittenen Fenstern), negative Ursprünge und 0,5-Skalierung werden korrekt umgerechnet; Konstruktorvalidierung |
| Oberfläche: Überlagerung je Modus | `CaptureOverlayWindow.Create` liefert für `Region` die Bereichsansicht, für `Window` die Fensteransicht, setzt Titel, Inhalt und Cursor und lässt sich vor `Show` wieder schließen |
| Oberfläche: Einstellungsdialog | `SettingsWindow` validiert Eingaben (Hotkey ohne Modifikator, ungültige Taste), zeigt die Vorschau und übernimmt die Auswahl erst nach „Übernehmen“; Abbrechen ändert nichts |

### Artefakte des Testlaufs

Im Ordner `artifacts\verification\` (nicht versioniert) entstehen u. a.:
- `log.txt` – vollständiges Protokoll des letzten Laufs
- `komposition-annotiert.png` – Komposition aus Pfeil, Linie, Rechteck, Ellipse, Nummer und Text auf Testhintergrund
- `zwischenablage-ergebnis.png` – Bild, das aus der Zwischenablage zurückgelesen wurde
- `ui-gespeichert.png` – vom echten Hauptfenster gespeichertes PNG
- `png-roundtrip.png` – per atomarem Speichern geschriebenes und zurückgelesenes PNG
- `ui-file-test\` – PNG/JPEG-Dateien und Einstellungen des Öffnen-/Speichern-Tests
- `settings-test\`, `ui-settings-test\` – temporäre Einstellungsdateien der Settings-Tests

## Installer- und Startprüfung

Zusätzlich zum Build wurden die finalen Artefakte (Stand des letzten Builds nach den
letzten Codeänderungen) praktisch geprüft:

| Prüfung | Vorgehen | Ergebnis |
| --- | --- | --- |
| Portable EXE (Start/Beenden) | `artifacts\publish\win-x64\ShotDesk.exe` gestartet, bis zum sichtbaren Hauptfenster gewartet, dann `CloseMainWindow()` | Prozess läuft und antwortet, Fenstertitel „ShotDesk - Screenshot-Editor“, Dateiversion 0.3.0.0, Produktversion `0.3.0+59b50ec…`, Exitcode 0 |
| Einstellungsdatei beim Beenden | Nach dem Start/Beenden `%APPDATA%\ShotDesk\settings.json` und den Inhalt geprüft | Datei wird beim Beenden angelegt; Inhalt entspricht dem Schema (`SchemaVersion: 1`, `HotkeyModifiers: "Alt, Control"`, `HotkeyKey: "S"`, `CaptureTarget: "Region"`, `CaptureDelaySeconds: 0`, `IncludeCursor: false`, `LastDirectory: null`, `StyleColor: "#FFE53935"`, `StrokeThickness: 4`, `FontSize: 24`, `WindowWidth: 1240`, `WindowHeight: 800`, `WindowMaximized: false`) |
| Defekte Einstellungsdatei | `settings.json` mit `{ kaputtes JSON` überschrieben, App gestartet und beendet | App startet und beendet sich mit Exitcode 0; die Datei wird beim Beenden mit gültigen Standardwerten neu geschrieben |
| Einzelinstanz | zweite Instanz bei laufender erster gestartet | zweite Instanz zeigt den Hinweis „ShotDesk läuft bereits“ (Fenstertitel „ShotDesk“) und endet nach Schließen mit Exitcode 0; die erste Instanz läuft unverändert weiter und endet sauber |
| Silent-Installation in den Standardpfad | `ShotDesk-Setup-0.3.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /LOG=…` (ohne `/DIR`) | Exitcode 0; Protokoll bestätigt `C:\Users\Dev1\AppData\Local\Programs\ShotDesk\ShotDesk.exe` und die Startmenü-Verknüpfung; `ShotDesk.exe` (62,0 MB), `unins000.exe` (4,2 MB), `unins000.dat` vorhanden |
| Installierte App | installierte `ShotDesk.exe` gestartet, bis zum Hauptfenster gewartet, dann `CloseMainWindow()` | Prozess läuft und antwortet, Fenstertitel „ShotDesk - Screenshot-Editor“, Version 0.3.0.0, Exitcode 0 |
| Deinstallation | `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | Exitcode 0; Standardordner, Startmenü-Verknüpfung und Uninstall-Registrierung entfernt |

Der Installer wurde in den Standardpfad installiert und danach wieder deinstalliert;
auf dem System verbleibt keine ShotDesk-Installation aus dem Test. Die temporäre
Einstellungsdatei und das Installationsprotokoll aus den Tests wurden anschließend
entfernt.

SHA-256 der geprüften Artefakte:

| Artefakt | Größe | SHA-256 |
| --- | --- | --- |
| `ShotDesk.exe` | 62,01 MB | `298D43C199821C07C1EB97F71078D93986C2FE8D75ED417C3B41C199DBAFA4D3` |
| `ShotDesk-Setup-0.3.0.exe` | 57,19 MB | `35F50C02B89EC4C44A63FD8891AC846B91296F1C19F0F865253356B17F4AB356` |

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
9. **Visuelle Abnahme der WPF-Oberfläche am Bildschirm** (inklusive neuer
   Werkzeugleiste mit Linie/Ellipse/Nummer, Größengriffen und Mauszeiger-Option):
   `PrintWindow` und `RenderTargetBitmap` liefern in der getrennten Sitzung
   erwartungsgemäß leere Inhalte. Der Start, der Fenstertitel, die Ereignisverdrahtung
   und alle Zustände wurden daher programmatisch geprüft, nicht durch Augenschein.
10. **Mehrere Monitore mit unterschiedlicher DPI-Skalierung.**

## Checkliste für eine aktive Sitzung

Auf einem Rechner mit aktivem, angemeldetem Desktop (lokal oder verbundene RDP-Sitzung)
sollten folgende Schritte einmal manuell durchgeführt werden:

- [ ] `dotnet run --project tests\ShotDesk.Verification -c Release -- --output artifacts\verification`
      ausführen. Erwartung: **32 bestanden, 0 übersprungen** (der Desktopaufnahme-Test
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
- [ ] `%APPDATA%\ShotDesk\settings.json` öffnen und nach einer Sitzung mit Änderungen
      (Stil, Fenstergröße, letzter Speicherordner) den Inhalt kontrollieren; die Datei
      anschließend beschädigen und neu starten (Standardwerte plus Hinweis).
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
