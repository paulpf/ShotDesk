# Verifikationsbericht – ShotDesk 0.1.0

Stand: 2026-12-28. Alle Angaben beruhen auf tatsächlich ausgeführten Läufen in der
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
`RenderTargetBitmap`-Inhalte und `PrintWindow` liefert leere Fensterinhalte. Die
Prüfung wurde deshalb so aufgebaut, dass alle davon unabhängigen Teile echt getestet
werden und die verbleibende Lücke klar dokumentiert ist.

## Ausgeführte Befehle

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Der Lauf umfasst:
1. `dotnet restore` und `dotnet build -c Release` → **0 Warnungen, 0 Fehler**.
2. Verifikationssuite (`dotnet run --project tests\ShotDesk.Verification -c Release -- --output artifacts\verification`).
3. `dotnet publish` self-contained single file → `artifacts\publish\win-x64\ShotDesk.exe` (62,0 MB).
4. Inno Setup → `artifacts\installer\ShotDesk-Setup-0.1.0.exe` (57,2 MB).

## Ergebnis der Verifikationssuite

```
ShotDesk – Verifikation v0.1
Betriebssystem : Microsoft Windows NT 10.0.28000.0
Runtime        : .NET 10.0.12
Architektur    : X64
Interaktiv     : True
Sitzung        : Getrennt (kein aktiver Eingabe-Desktop)

[BESTANDEN]    RectD: Normalisierung, Union und Schnitt
[BESTANDEN]    ArgbColor: Hex-Formate und Ungültiges
[BESTANDEN]    ArrowGeometry: Spitze, Grenzen, Abstand
[BESTANDEN]    GeometryUtil: Winkel- und Quadratrastung
[BESTANDEN]    PixelRect: Auswahlrundung und Clipping
[BESTANDEN]    AnnotationDocument: Add/Undo/Redo/Replace/Remove/Limit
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

Ergebnis: 12 bestanden, 0 fehlgeschlagen, 1 übersprungen, 13 insgesamt.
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
| Rendering | Komposition ohne Annotationen ist pixelgleich zur Vorlage; Pfeilschaft rot, Rechteckrahmen grün, Textbereich sichtbar verändert mit hellen Pixeln; exakte Text- und Pfeilbegrenzungen |
| BitmapOperations | Pixelgenaues Zuschneiden, Ablehnung ungültiger Bereiche, PNG-Signatur, pixelgenauer Save/Load-Roundtrip, Überschreiben mit anderer Größe, keine zurückbleibenden `.tmp`-Dateien |
| ScreenCapturer (übersprungen) | Echte Aufnahme des virtuellen Desktops – siehe „Nicht ausführbar“ |
| ScreenCapturer (leer) | Leerer Bereich wird mit `ArgumentOutOfRangeException` abgelehnt |
| ScreenCapturer (Normalisierung) | Aus `Bgra32` mit Alpha 0 (wie von WPF für GDI-Bitmaps geliefert; per separater GDI-Probe bestätigt) wird deckendes `Pbgra32` mit unveränderten Farbkanälen; ebenso für `Bgr32` |
| ClipboardService | `CopyImage` legt ein Bild in der echten Windows-Zwischenablage ab; `Clipboard.GetImage` liefert es mit korrekten Maßen und Pixeln (roter Pfeil, grünes Rechteck, sichtbarer Text) |
| Oberfläche | Echtes `MainWindow` mit `App.xaml`-Ressourcen: Leerzustand, Laden eines 1600×900-Bildes, „Einpassen“ (wiederholbar stabil), Zoom-Schaltflächen und -Grenzen, Werkzeugumschaltung, Farb-/Linien-/Schriftwahl, Hinzufügen, Ungespeichert-Hinweis/Titel, Undo/Redo über Schaltflächen, Inline-Texteingabe mit Übernehmen und Esc-Verwerfen, Trefferprüfung, Auswahl, Löschen, Kopieren über die Schaltfläche, Speichern über `SaveComposedImage` mit pixelgenauem PNG-Vergleich, Zurücksetzen beim Laden eines zweiten Screenshots |

### Artefakte des Testlaufs

Im Ordner `artifacts\verification\` (nicht versioniert) entstehen u. a.:
- `log.txt` – vollständiges Protokoll des letzten Laufs
- `komposition-annotiert.png` – Komposition aus Pfeil, Rechteck und Text auf Testhintergrund
- `zwischenablage-ergebnis.png` – Bild, das aus der Zwischenablage zurückgelesen wurde
- `ui-gespeichert.png` – vom echten Hauptfenster gespeichertes PNG

## Installer- und Startprüfung

Zusätzlich zum Build wurden die finalen Artefakte (Stand des letzten Builds nach den
letzten Codeänderungen) praktisch geprüft:

| Prüfung | Vorgehen | Ergebnis |
| --- | --- | --- |
| Portable EXE | `artifacts\publish\win-x64\ShotDesk.exe` gestartet, 4 s gewartet, dann `CloseMainWindow()` | Prozess läuft (62,0 MB) und antwortet, Fenstertitel „ShotDesk – Screenshot-Editor“, Dateiversion 0.1.0.0, Exitcode 0 |
| Silent-Installation in den Standardpfad | `ShotDesk-Setup-0.1.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /LOG=…` (ohne `/DIR`) | Exitcode 0; Protokoll bestätigt `C:\Users\Dev1\AppData\Local\Programs\ShotDesk\ShotDesk.exe` und die Startmenü-Verknüpfung; `ShotDesk.exe` (62,0 MB), `unins000.exe` (4,2 MB), `unins000.dat` vorhanden |
| Installierte App | installierte `ShotDesk.exe` gestartet, 5 s gewartet, dann `CloseMainWindow()` | Prozess läuft und antwortet, Fenstertitel „ShotDesk – Screenshot-Editor“, Version 0.1.0.0, Exitcode 0 |
| Einzelinstanz | zweite Instanz bei laufender erster gestartet | zweite Instanz zeigt den Hinweis „ShotDesk läuft bereits“ (Fenstertitel „ShotDesk“) und endet nach Schließen mit Exitcode 0; die erste Instanz läuft unverändert weiter |
| Deinstallation | `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | Exitcode 0; Standardordner, Startmenü-Verknüpfung und Uninstall-Registrierung (HKCU/HKLM geprüft) entfernt |

Der Installer wurde in den Standardpfad installiert und danach wieder deinstalliert;
auf dem System verbleibt keine ShotDesk-Installation aus dem Test. (Zusätzlich war
der Installer zuvor schon einmal in einen temporären Ordner installiert und
deinstalliert worden.)

## Nicht ausführbar in dieser Umgebung

Folgende Punkte konnten in der getrennten RDP-Sitzung **nicht** ausgeführt werden und
sind daher **nicht als getestet** anzusehen:

1. **Echte Bildschirmaufnahme** über `ScreenCapturer.CaptureVirtualScreen` /
   `CaptureRegion` (GDI-`BitBlt` vom Desktop). Der zugehörige Test wird als
   übersprungen gemeldet. Geprüft wurden nur die Bereichsvalidierung, die
   Pixel-Normalisierung des Ergebnisses und die fehlerfreie Kompilierung; der
   eigentliche `BitBlt`-Aufruf konnte nie mit einem gültigen Desktop ausgeführt werden.
2. **Interaktive Aufnahmegeste:** Klick auf „Aufnehmen“, Ausblenden des Hauptfensters,
   Anzeige und Bedienung des Auswahl-Overlays mit der Maus, Zuschneiden des Ergebnisses.
3. **Echte Mausgesten im Editor:** Aufziehen von Pfeil und Rechteck mit der Maus,
   Verschieben per Drag, Einblenden und Fokussieren des Inline-Textfelds durch einen
   Klick, Zoom per Strg+Mausrad. Die zugrunde liegenden Berechnungen, die
   Textübernahme, Trefferprüfung und Schaltflächenbefehle wurden programmatisch
   geprüft, nicht aber die WPF-Mausereigniskette.
4. **Windows-Dateidialog** (`SaveFileDialog`) und die daran gekoppelte
   Überschreib-/Abbrechen-Logik. Das eigentliche Speichern und die Zustandsänderungen
   danach wurden über `SaveComposedImage` geprüft.
5. **Globaler Hotkey** `Strg+Alt+S` über `WM_HOTKEY` und die Reaktion auf eine belegte
   Tastenkombination. Registrierung/Abmeldung liefen beim Starten und Schließen des
   Hauptfensters fehlerfrei durch; eine echte Tastenkombination konnte nicht gesendet
   werden.
6. **Visuelle Abnahme der WPF-Oberfläche am Bildschirm:** `PrintWindow` und
   `RenderTargetBitmap` liefern in der getrennten Sitzung erwartungsgemäß leere
   Inhalte. Der Start, der Fenstertitel, die Ereignisverdrahtung und alle Zustände
   wurden daher programmatisch geprüft, nicht durch Augenschein.
7. **Mehrere Monitore mit unterschiedlicher DPI-Skalierung.**

## Checkliste für eine aktive Sitzung

Auf einem Rechner mit aktivem, angemeldetem Desktop (lokal oder verbundene RDP-Sitzung)
sollten folgende Schritte einmal manuell durchgeführt werden:

- [ ] `dotnet run --project tests\ShotDesk.Verification -c Release -- --output artifacts\verification`
      ausführen. Erwartung: **13 bestanden, 0 übersprungen** (der Desktopaufnahme-Test
      läuft dann echt und prüft Maße, Format, Bildinhalt und speichert `desktop-aufnahme.png`).
- [ ] ShotDesk starten, `Strg+Alt+S` drücken: Hauptfenster verschwindet, abgedunkelter
      Desktop erscheint, Auswahlkasten mit Größenanzeige folgt der Maus.
- [ ] Rechtsklick und Esc im Overlay: Rückkehr zum Hauptfenster, vorheriger Screenshot
      bleibt unverändert.
- [ ] Bereich aufziehen: Screenshot erscheint zugeschnitten im Editor, Zoom passt sich
      ein (≤ 100 %).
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
