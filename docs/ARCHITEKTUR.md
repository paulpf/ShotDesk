# Architektur und Designentscheidungen

Dieses Dokument beschreibt den Aufbau von ShotDesk 0.1, die wichtigsten
Entscheidungen und die Stellen, an denen Erweiterungen ansetzen.

## Überblick

```
┌────────────────────────── ShotDesk.App (WPF, net10.0-windows) ──────────────────────────┐
│  App.xaml(.cs)            Theme, Einzelinstanz, globaler Fehlerhandler                    │
│  MainWindow.xaml(.cs)     Fenster, Werkzeugleiste, Aufnahmeablauf, Speichern, Hotkey      │
│                                                                                           │
│  Capture/                 CaptureOverlayWindow + CaptureOverlayView (Bereichsauswahl)     │
│  Editor/                  EditorView (Vorschau, Gesten, Textfeld, Auswahl)                 │
│  Rendering/               AnnotationRenderer (Vorschau) + SoftwareCompositor (Export)     │
│  Services/                ScreenCapturer, BitmapOperations, ClipboardService, NativeMethods│
└───────────────┬───────────────────────────────────────────────────────────────────────────┘
                │ Projektreferenz
┌───────────────▼───────────── ShotDesk.Core (net10.0, plattformunabhängig) ───────────────┐
│  PointD / RectD / ArgbColor     Werttypen                                                 │
│  Annotation (Records)           ArrowAnnotation, RectangleAnnotation, TextAnnotation      │
│  ArrowGeometry / GeometryUtil   Pfeilspitze, Abstand, Winkel-/Quadratrastung              │
│  PixelRect                      Auswahl → ganzzahlige Bildpixel                            │
│  AnnotationDocument             Annotationen + Undo/Redo-Historie                          │
└───────────────────────────────────────────────────────────────────────────────────────────┘
```

`ShotDesk.Core` enthält keine WPF- und keine Dateisystem-Abhängigkeiten. Alle
Geometrie, Farb- und Historienlogik ist dadurch ohne Oberfläche testbar.

## Datenfluss

### Aufnahme
1. `MainWindow.StartCaptureAsync` übernimmt eine offene Texteingabe und fragt bei
   ungespeicherten Änderungen nach.
2. Das Hauptfenster wird ausgeblendet und kurz gewartet, damit der Fenstermanager es
   vom Desktop entfernt hat. Anschließend nimmt `ScreenCapturer.CaptureVirtualScreen`
   den gesamten virtuellen Desktop per GDI-`BitBlt` auf.
3. `CaptureOverlayWindow` zeigt den eingefrorenen Desktop randlos und oberhalb aller
   Fenster. `CaptureOverlayView` berechnet die Auswahl in Ansichtseinheiten und
   rechnet sie über `PixelRect.FromSelection` in physische Bildpixel um.
4. Nach der Auswahl schneidet `BitmapOperations.Crop` den Bereich zu. Das Hauptfenster
   wird wieder angezeigt; erst danach lädt `LoadScreenshot` das Bild in den Editor,
   damit die sichtbare Viewport-Größe für „Einpassen“ bereits feststeht.

### Bearbeitung und Vorschau
- `EditorView` ist ein code-only `Grid` mit eigener `OnRender`-Darstellung. Es zeichnet
  den Screenshot skaliert und ruft für jede Annotation `AnnotationRenderer.Draw` mit
  dem Zoomfaktor auf. Zoom wird explizit auf Koordinaten, Linien und Schriftgrößen
  angewandt; bei Zoom ≥ 100 % wird `NearestNeighbor` verwendet, darunter hochwertige
  Interpolation.
- Mausgesten erzeugen unveränderliche `Annotation`-Records. Während des Ziehens
  existiert nur ein flüchtiger Entwurf (`_draftAnnotation` bzw. `_dragPreview`); erst
  beim Loslassen wird das Dokument geändert. Dadurch entstehen keine Zwischenschritte
  in der Undo-Historie.
- Texteingaben laufen über ein eingebettetes `TextBox` in einem `Canvas` über der
  Zeichenfläche. `PreviewKeyDown` fängt Enter/Esc ab, bevor das TextBox-Steuerelement
  sie verarbeitet.

### Speichern und Zwischenablage
- `AnnotationRenderer.Compose` delegiert an `SoftwareCompositor.Compose`. Dieser
  rastert Konturen (Pfeil, Rechteck, Schriftumrisse aus `FormattedText.BuildGeometry`)
  direkt in einen Pbgra32-Pixelpuffer: pro Pixelzeile mehrere vertikale Stichproben,
  horizontale Abdeckung analytisch, Blending mit vormultipliziertem Alpha.
- `BitmapOperations.SavePng` schreibt in eine temporäre Datei im Zielordner
  (`.name.guid.tmp`), ruft `Flush(flushToDisk: true)` auf und verschiebt sie atomar mit
  `File.Move(..., overwrite: true)`. Bei Fehlern wird die temporäre Datei entfernt.
- `ClipboardService.CopyImage` versucht `Clipboard.SetImage` bis zu fünfmal mit
  steigender Wartezeit (60/120/180/240 ms) und ruft anschließend `Clipboard.Flush()`.

## Wichtige Entscheidungen

| Thema | Entscheidung | Begründung |
| --- | --- | --- |
| UI-Framework | WPF auf `net10.0-windows`, keine NuGet-Pakete | Keine externen Abhängigkeiten, tiefe Kontrolle über Zeichnen und DPI |
| Bildschirmaufnahme | GDI-`BitBlt` (`SRCCOPY \| CAPTUREBLT`) über P/Invoke | Kein `System.Drawing`/WinForms nötig; zuverlässig auf allen Windows-Desktop-Sitzungen |
| Ergebnisformat der Aufnahme | Immer deckendes `Pbgra32` | GDI-Bitmaps liefern über WPF `Bgra32` mit Alpha 0; ohne Normalisierung würden Exporte transparent/dunkel |
| DPI | `PerMonitorV2` im Manifest; Overlay setzt physische Grenzen per `SetWindowPos` und korrigiert nach `DpiChanged` | Auswahl und Screenshot müssen in physischen Pixeln exakt übereinstimmen |
| Rendering | WPF-Vorschau + unabhängiger Software-Rasterizer für Export | Export funktioniert auch ohne GPU/aktive WPF-Pipeline; keine leeren Bilder in RDP-/VM-Sitzungen |
| RenderModus | `RenderOptions.ProcessRenderMode = SoftwareOnly` | Priorität Stabilität; für ein Screenshot-Werkzeug ausreichend performance |
| Annotationen | Unveränderliche Records mit `Guid Id` | Einfache Undo-/Redo-Snapshots, sichere Weitergabe, `with`-Ausdrücke für Stiländerungen |
| Historie | Snapshot-basiert, Limit 100 | Einfach und fehlerarm; Dokumentgrößen sind klein |
| Reset | `AnnotationDocument.Reset()` löst kein `Changed` aus | Beim Laden eines neuen Screenshots steuert das Hauptfenster den Zustand selbst |
| Hotkey | `Strg+Alt+S`, `RegisterHotKey` mit `MOD_NOREPEAT` | Kollidiert nicht mit „Speichern unter“ (Strg+Shift+S); Fallback über lokale Tastenkürzel und Schaltfläche |
| Statusfarben | Grün `#34D399` für normal, Gelb `#FBBF24` für Warnung | Textliche Statusmeldung bleibt maßgeblich (nicht nur Farbe) |
| Testframework | Eigenes Konsolenprojekt ohne NuGet | Keine zusätzlichen Abhängigkeiten; volle Kontrolle über STA-Thread, Ausgabe und Exitcode |

## Erweiterungspunkte

### Neue Annotation (z. B. Linie oder Ellipse)
1. Record in `src\ShotDesk.Core\Annotations.cs` anlegen (erbt von `Annotation`,
   implementiert `Translate`).
2. `ArrowGeometry`/neue Geometrie-Helfer in `Geometry.cs` ergänzen und in
   `CoreTests` prüfen.
3. `AnnotationRenderer.Draw` um die Vorschauzeichnung erweitern.
4. `SoftwareCompositor.RasterizeAnnotation` um die Pixelumsetzung erweitern und mit
   Pixelprüfungen in `IntegrationTests` absichern.
5. In `EditorView` Zeichengeste (`BuildDraftAnnotation`, `IsLargeEnough`),
   Trefferprüfung (`HitTest`) und ggf. Sonderfälle ergänzen.
6. In `MainWindow` Werkzeug-Schaltfläche und ggf. Stil-Handler ergänzen; in
   `SyncStyleFromSelection`/`ApplyStyleToSelection` berücksichtigen.

### Neue Farbe / Linienstärke / Schriftgröße
- Nur XAML in `MainWindow.xaml` erweitern: ein weiteres `RadioButton` mit passender
  `GroupName` und `Tag` (Farbe als `#AARRGGBB`, Zahl mit Punkt als Dezimaltrenner).
  Die Handler parsen die Tags generisch.

### Einstellungen speichern
- `Services\SettingsService.cs` mit JSON unter `%APPDATA%\ShotDesk\settings.json`
  ergänzen und in `MainWindow` beim Laden/Schließen verwenden. Sinnvolle erste Werte:
  letzter Ordner, Fenstergröße, zuletzt gewählter Stil, optional Hotkey.

## Bewusste Grenzen des Aufbaus

- `MainWindow.xaml.cs` bündelt den Aufnahme- und Dateidialog-Ablauf. Für weitere
  Dialoge (z. B. Einstellungen) empfiehlt sich die Auslagerung in eigene
  ViewModel-/Service-Klassen, bevor die Datei weiter wächst.
- `EditorView` verbindet Darstellung und Interaktion. Das hält die Mauslogik kurz und
  direkt, erschwert aber das Testen von Gesten ohne echten Desktop. Ein Auszug der
  Interaktionslogik in einen zustandsbasierten Controller wäre der nächste
  Refactoring-Schritt, wenn weitere Werkzeuge hinzukommen.
- Der `SoftwareCompositor` ist auf Korrektheit und Unabhängigkeit optimiert, nicht auf
  maximale Geschwindigkeit bei sehr großen Bildern. Die Abdeckungspuffer sind auf den
  Begrenzungsrahmen der jeweiligen Annotation beschränkt.
