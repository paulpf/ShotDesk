# Verifikationsbericht – ShotDesk 0.2.0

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
4. Inno Setup → `artifacts\installer\ShotDesk-Setup-0.2.0.exe` (57,2 MB).

## Ergebnis der Verifikationssuite

```
ShotDesk – Verifikation v0.2.0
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
[BESTANDEN]    Hotkey: Modifikatoren, Tasten und Anzeige
[BESTANDEN]    AppSettings: Normalisierung ungültiger Werte
[BESTANDEN]    SettingsStore: JSON-Roundtrip und beschädigte Dateien
[BESTANDEN]    Rendering: Komposition aller Annotationen
[BESTANDEN]    BitmapOperations: Zuschneiden und atomares PNG
[ÜBERSPRUNGEN] ScreenCapturer: echte Desktopaufnahme
               Die aktuelle Windows-Sitzung ist „Getrennt“ und besitzt keinen aktiven Eingabe-Desktop.
               GDI-BitBlt kann dort keine Bildschirmpixel liefern. Dieser Test muss in einer aktiven
               lokalen oder verbundenen RDP-Sitzung ausgeführt werden.
[BESTANDEN]    ScreenCapturer: leere Region wird abgelehnt
[BESTANDEN]    ScreenCapturer: GDI-Aufnahme wird deckend normalisiert
[BESTANDEN]    ClipboardService: Bild in Zwischenablage
[BESTANDEN]    Oberfläche: Hauptfenster-Workflow (Laden, Stil, Text, Undo, Kopieren, Speichern)
[BESTANDEN]    Oberfläche: Einstellungen anwenden, Hotkey wechseln und speichern
[BESTANDEN]    Oberfläche: Countdown zählt herunter, bricht ab und schließt sich
[BESTANDEN]    Fensteraufnahme: Trefferprüfung, Zuschneiden und Shell-Filter
[BESTANDEN]    Fensteraufnahme: Enumeration liefert nur fremde, zugeschnittene Fenster
[BESTANDEN]    Fensteraufnahme: Hover-Rahmen, Klickauswahl und Skalierung
[BESTANDEN]    Oberfläche: Überlagerung wählt Ansicht passend zum Aufnahmemodus
[BESTANDEN]    Oberfläche: Einstellungsdialog validiert Hotkey-Eingaben

Ergebnis: 22 bestanden, 0 fehlgeschlagen, 1 übersprungen, 23 insgesamt.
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
| Hotkey | Standard-Hotkey (`Strg+Alt+S`), Virtual-Keys, Anzeige in fester Reihenfolge, Gültigkeitsregeln (mindestens ein Modifikator, keine unbekannten Bits/Tasten), Katalog mit 53 Tasten ohne doppelte Virtual-Keys, Fehlerfall bei unbekannter Taste |
| AppSettings | Normalisierung von Schema-Version, ungültigem Hotkey/Modus/Verzögerung, leerem Ordner, transparenter Farbe, nicht angebotenen Größen und `NaN`-Maßen; Erhalt gültiger Werte |
| SettingsStore | Fehlende Datei → Standardwerte ohne Warnung; Schreiben und exaktes Zurücklesen (inkl. Hotkey/Modus); keine `.tmp`-Reste; beschädigtes JSON, leere Datei, neuere Schema-Version, ungültige Einzelwerte → Standardwerte plus Warnung; fehlende Felder werden mit Standardwerten kombiniert; Schreibfehler werden als Ergebnis gemeldet und lassen keine temporären Dateien zurück |
| Rendering | Komposition ohne Annotationen ist pixelgleich zur Vorlage; Pfeilschaft rot, Rechteckrahmen grün, Textbereich sichtbar verändert mit hellen Pixeln; exakte Text- und Pfeilbegrenzungen |
| BitmapOperations | Pixelgenaues Zuschneiden, Ablehnung ungültiger Bereiche, PNG-Signatur, pixelgenauer Save/Load-Roundtrip, Überschreiben mit anderer Größe, keine zurückbleibenden `.tmp`-Dateien |
| ScreenCapturer (übersprungen) | Echte Aufnahme des virtuellen Desktops – siehe „Nicht ausführbar“ |
| ScreenCapturer (leer) | Leerer Bereich wird mit `ArgumentOutOfRangeException` abgelehnt |
| ScreenCapturer (Normalisierung) | Aus `Bgra32` mit Alpha 0 (wie von WPF für GDI-Bitmaps geliefert; per separater GDI-Probe bestätigt) wird deckendes `Pbgra32` mit unveränderten Farbkanälen; ebenso für `Bgr32` |
| ClipboardService | `CopyImage` legt ein Bild in die echte Windows-Zwischenablage ab; `Clipboard.GetImage` liefert es mit korrekten Maßen und Pixeln (roter Pfeil, grünes Rechteck, sichtbarer Text) |
| Oberfläche: Hauptfenster-Workflow | Echtes `MainWindow` mit `App.xaml`-Ressourcen: Leerzustand, Laden eines 1600×900-Bildes, „Einpassen“ (wiederholbar stabil), Zoom-Schaltflächen und -Grenzen, Werkzeugumschaltung, Farb-/Linien-/Schriftwahl, Hinzufügen, Ungespeichert-Hinweis/Titel, Undo/Redo über Schaltflächen, Inline-Texteingabe mit Übernehmen und Esc-Verwerfen, Trefferprüfung, Auswahl, Löschen, Kopieren über die Schaltfläche, Speichern über `SaveComposedImage` mit pixelgenauem PNG-Vergleich, Zurücksetzen beim Laden eines zweiten Screenshots |
| Oberfläche: Einstellungen anwenden | Echtes Hauptfenster mit temporärem Settings-Store: Übernahme von Hotkey, Aufnahmemodus, Verzögerung, Stil und Fenstergröße; Ändern von Modus/Verzögerung speichert sofort; ein ungültiger Hotkey (ohne Modifikator) wird abgelehnt, aktiver Hotkey und Registrierung bleiben erhalten; ein gültiger Wechsel auf `Strg+Alt+Umschalt+F11` wird global registriert und gespeichert; Schließen persistiert Hotkey, Modus, Verzögerung, Stil, letzten Ordner und Fenstermaße |
| Oberfläche: Countdown | Echtes `CountdownWindow`: direkte Ticks zählen herunter, „Abbrechen“ liefert `Cancelled`, Ablauf liefert `Completed`; Schließen beendet den Dialog; Abbruch-/Abschlussereignis tritt genau einmal auf |
| Fensteraufnahme: Service | `HitTest` respektiert Z-Reihenfolge (oberstes Fenster gewinnt), linke/obere Kante inklusiv, rechte/untere exklusiv; `ClipToBounds` schneidet auf den virtuellen Desktop (auch negative Ursprünge) und verwirft vollständig außerhalb liegende Fenster; Shell-Klassen (u. a. `Progman`, `WorkerW`, `Shell_TrayWnd`, `Shell_SecondaryTrayWnd`, `MultitaskingViewFrame`, `Windows.UI.Core.CoreWindow`, `XamlExplorerHostIslandWindow`) werden erkannt |
| Fensteraufnahme: Enumeration | Echte `EnumWindows`-Enumeration liefert nur fremde, sichtbare, nicht minimierte, nicht cloaked und auf den virtuellen Desktop zugeschnittene Fenster mit nicht leerem Handle und gültigen Grenzen; eigene Prozessfenster und Shell-Fenster fehlen; Reihenfolge entspricht der Z-Reihenfolge |
| Fensteraufnahme: Overlay-Ansicht | `WindowCaptureOverlayView` mit synthetischem Standbild und Fensterliste: Hover markiert das oberste Fenster unter dem Zeiger, Klick liefert dessen Pixelrechteck relativ zum Standbild (auch bei Überlappung und angeschnittenen Fenstern), negative Ursprünge und 0,5-Skalierung werden korrekt umgerechnet; Konstruktorvalidierung |
| Oberfläche: Überlagerung je Modus | `CaptureOverlayWindow.Create` liefert für `Region` die Bereichsansicht, für `Window` die Fensteransicht, setzt Titel, Inhalt und Cursor und lässt sich vor `Show` wieder schließen |
| Oberfläche: Einstellungsdialog | `SettingsWindow` validiert Eingaben (Hotkey ohne Modifikator, ungültige Taste), zeigt die Vorschau und übernimmt die Auswahl erst nach „Übernehmen“; Abbrechen ändert nichts |

### Artefakte des Testlaufs

Im Ordner `artifacts\verification\` (nicht versioniert) entstehen u. a.:
- `log.txt` – vollständiges Protokoll des letzten Laufs
- `komposition-annotiert.png` – Komposition aus Pfeil, Rechteck und Text auf Testhintergrund
- `zwischenablage-ergebnis.png` – Bild, das aus der Zwischenablage zurückgelesen wurde
- `ui-gespeichert.png` – vom echten Hauptfenster gespeichertes PNG
- `png-roundtrip.png` – per atomarem Speichern geschriebenes und zurückgelesenes PNG
- `settings-test\` – temporäre Einstellungsdateien des SettingsStore-Tests

## Installer- und Startprüfung

Zusätzlich zum Build wurden die finalen Artefakte (Stand des letzten Builds nach den
letzten Codeänderungen) praktisch geprüft:

| Prüfung | Vorgehen | Ergebnis |
| --- | --- | --- |
| Portable EXE (Start/Beenden) | `artifacts\publish\win-x64\ShotDesk.exe` gestartet, bis zum sichtbaren Hauptfenster gewartet, dann `CloseMainWindow()` | Prozess läuft (62,0 MB) und antwortet, Fenstertitel „ShotDesk - Screenshot-Editor“, Dateiversion 0.2.0.0, Exitcode 0 |
| Einstellungsdatei beim Beenden | Nach dem Start/Beenden von `%APPDATA%\ShotDesk\settings.json` und dem Inhalt geprüft | Datei wird beim Beenden angelegt; Inhalt entspricht dem Schema (`SchemaVersion: 1`, `HotkeyModifiers: "Alt, Control"`, `HotkeyKey: "S"`, `CaptureTarget: "Region"`, `CaptureDelaySeconds: 0`, `LastDirectory: null`, `StyleColor: "#FFE53935"`, `StrokeThickness: 4`, `FontSize: 24`, `WindowWidth: 1240`, `WindowHeight: 800`, `WindowMaximized: false`) |
| Defekte Einstellungsdatei | `settings.json` mit `{ kaputtes JSON` überschrieben, App gestartet und beendet | App startet und beendet sich mit Exitcode 0; die Datei wird beim Beenden mit gültigen Standardwerten neu geschrieben |
| Einzelinstanz | zweite Instanz bei laufender erster gestartet | zweite Instanz zeigt den Hinweis „ShotDesk läuft bereits“ (Fenstertitel „ShotDesk“) und endet nach Schließen mit Exitcode 0; die erste Instanz läuft unverändert weiter |
| Silent-Installation in den Standardpfad | `ShotDesk-Setup-0.2.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /LOG=…` (ohne `/DIR`) | Exitcode 0; Protokoll bestätigt `C:\Users\Dev1\AppData\Local\Programs\ShotDesk\ShotDesk.exe` und die Startmenü-Verknüpfung; `ShotDesk.exe` (62,0 MB), `unins000.exe` (4,2 MB), `unins000.dat` vorhanden |
| Installierte App | installierte `ShotDesk.exe` gestartet, bis zum Hauptfenster gewartet, dann `CloseMainWindow()` | Prozess läuft und antwortet, Fenstertitel „ShotDesk - Screenshot-Editor“, Version 0.2.0.0, Exitcode 0 |
| Deinstallation | `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | Exitcode 0; Standardordner, Startmenü-Verknüpfung und Uninstall-Registrierung (HKCU/HKLM geprüft) entfernt |

Der Installer wurde in den Standardpfad installiert und danach wieder deinstalliert;
auf dem System verbleibt keine ShotDesk-Installation aus dem Test. Die temporäre
Einstellungsdatei aus dem Portable-Test wurde anschließend entfernt.

SHA-256 der geprüften Artefakte:

| Artefakt | Größe | SHA-256 |
| --- | --- | --- |
| `ShotDesk.exe` | 62,00 MB | `E635FBE8ADDD017001778B99BC40FF56804A8B9321BA814C306902702DA53EE9` |
| `ShotDesk-Setup-0.2.0.exe` | 57,18 MB | `E399A5C7CCB4DE8D29639CA1C8E2AEDEE56C9BDB330853F964C87988AB5DFBF1` |

## Nicht ausführbar in dieser Umgebung

Folgende Punkte konnten in der getrennten RDP-Sitzung **nicht** ausgeführt werden und
sind daher **nicht als getestet** anzusehen:

1. **Echte Bildschirmaufnahme** über `ScreenCapturer.CaptureVirtualScreen` /
   `CaptureRegion` (GDI-`BitBlt` vom Desktop). Der zugehörige Test wird als
   übersprungen gemeldet. Geprüft wurden nur die Bereichsvalidierung, die
   Pixel-Normalisierung des Ergebnisses und die fehlerfreie Kompilierung; der
   eigentliche `BitBlt`-Aufruf konnte nie mit einem gültigen Desktop ausgeführt werden.
2. **Interaktive Aufnahmegeste (Bereich):** Klick auf „Aufnehmen“, Ausblenden des
   Hauptfensters, Anzeige und Bedienung des Auswahl-Overlays mit der Maus, Zuschneiden
   des Ergebnisses.
3. **Fensterauswahl per Maus:** Hover über echte fremde Anwendungsfenster mit
   sichtbarem Rahmen, Titel und Größen-Badge sowie Klick auf das gewünschte Fenster.
   Geprüft wurden die reale `EnumWindows`-Enumeration, die Treffer- und
   Clipping-Logik sowie die Hover-/Klickauswahl mit synthetischem Standbild und
   synthetischer Fensterliste; die visuelle Darstellung auf einem aktiven Desktop
   wurde nicht abgenommen.
4. **Verzögerte Aufnahme mit realem Timer:** Anzeige des Countdown-Fensters am
   Bildschirm, Ausblenden vor der Aufnahme und Abbruch per Esc/„Abbrechen“/Schließen
   mit echter Maus-/Tastatureingabe. Die Zustandslogik wurde über direkte Ticks und
   Schaltflächenbefehle auf einem STA-Thread geprüft.
5. **Echte Mausgesten im Editor:** Aufziehen von Pfeil und Rechteck mit der Maus,
   Verschieben per Drag, Einblenden und Fokussieren des Inline-Textfelds durch einen
   Klick, Zoom per Strg+Mausrad. Die zugrunde liegenden Berechnungen, die
   Textübernahme, Trefferprüfung und Schaltflächenbefehle wurden programmatisch
   geprüft, nicht aber die WPF-Mausereigniskette.
6. **Windows-Dateidialog** (`SaveFileDialog`) und die daran gekoppelte
   Überschreib-/Abbrechen-Logik. Das eigentliche Speichern, die Persistenz des letzten
   Ordners und die Zustandsänderungen danach wurden über `SaveComposedImage` bzw. den
   Settings-Test geprüft.
7. **Globaler Hotkey** über `WM_HOTKEY`, die Reaktion auf eine belegte Kombination
   durch ein anderes Programm sowie der Wechsel über den Einstellungsdialog mit
   anschließender echter Tastenkombination. Registrierung/Abmeldung liefen beim
   Starten und Schließen des Hauptfensters fehlerfrei durch; die Änderung und das
   Rollback wurden programmatisch geprüft. Eine echte Tastenkombination konnte nicht
   gesendet werden.
8. **Visuelle Abnahme der WPF-Oberfläche am Bildschirm** (inklusive neuer Kopfzeile
   mit Modus-/Verzögerungsauswahl, Einstellungsdialog und Countdown): `PrintWindow`
   und `RenderTargetBitmap` liefern in der getrennten Sitzung erwartungsgemäß leere
   Inhalte. Der Start, der Fenstertitel, die Ereignisverdrahtung und alle Zustände
   wurden daher programmatisch geprüft, nicht durch Augenschein.
9. **Mehrere Monitore mit unterschiedlicher DPI-Skalierung.**

## Checkliste für eine aktive Sitzung

Auf einem Rechner mit aktivem, angemeldetem Desktop (lokal oder verbundene RDP-Sitzung)
sollten folgende Schritte einmal manuell durchgeführt werden:

- [ ] `dotnet run --project tests\ShotDesk.Verification -c Release -- --output artifacts\verification`
      ausführen. Erwartung: **23 bestanden, 0 übersprungen** (der Desktopaufnahme-Test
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
- [ ] Einstellungen öffnen, Hotkey z. B. auf `Strg+Alt+F9` ändern, übernehmen, ein
      anderes Programm starten/fokussieren und den neuen Hotkey drücken. Danach eine
      bereits belegte Kombination testen: Meldung erscheint, der vorherige Hotkey
      funktioniert weiter. Einstellungen und Modus/Verzögerung nach Neustart prüfen.
- [ ] `%APPDATA%\ShotDesk\settings.json` öffnen und nach einer Sitzung mit Änderungen
      (Stil, Fenstergröße, letzter Speicherordner) den Inhalt kontrollieren; die Datei
      anschließend beschädigen und neu starten (Standardwerte plus Hinweis).
- [ ] Pfeil, Rechteck und Text mit der Maus zeichnen; Text mit Enter übernehmen,
      erneut Text tippen und mit Esc verwerfen, Text mit Umschalt+Enter mehrzeilig machen.
- [ ] Auswahlwerkzeug: Annotation anklicken, verschieben, Stil in der Werkzeugleiste
      ändern (Farbe, Linie, Schrift), mit Entf löschen und mit Strg+Z wiederherstellen.
- [ ] Screenshot als PNG speichern und die Datei mit einem Bildbetrachter öffnen;
      Datei mit gleichem Namen speichern und Überschreib-Rückfrage prüfen.
- [ ] „Kopieren“ und in Paint oder einem Chatprogramm einfügen.
- [ ] Fenster mit ungespeicherten Änderungen schließen: Rückfrage erscheint.
- [ ] Optional mit zweitem Monitor unterschiedlicher Skalierung wiederholen.

Rückmeldungen zu Fehlern in diesen Punkten können direkt anhand der Schritte
reproduziert werden; die Protokolle landen bei Bedarf in `artifacts\verification`.
