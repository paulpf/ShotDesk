# Architektur und Designentscheidungen

Dieses Dokument beschreibt den Aufbau von ShotDesk 0.4, die wichtigsten
Entscheidungen und die Stellen, an denen Erweiterungen ansetzen.

## Überblick

```
┌────────────────────────── ShotDesk.App (WPF, net10.0-windows) ──────────────────────────┐
│  App.xaml(.cs)            Theme, Einzelinstanz, Update-Helfermodus, Laden der             │
│                           Einstellungen, Aufräumen alter Update-Ordner, Fehlerhandler     │
│  MainWindow.xaml(.cs)     Fenster, Werkzeugleiste, Aufnahmeablauf, Öffnen/Speichern,      │
│                           Hotkey, Update-Status/Prüfung, Persistenz der Einstellungen     │
│  UpdateWindow.xaml(.cs)   Update-Dialog: Prüfung, Release-Infos, Download, Fehler         │
│  SettingsWindow.xaml(.cs) Dialog für Hotkey und automatische Update-Prüfung               │
│                                                                                           │
│  Capture/                 CaptureOverlayWindow (Bereichs-/Fensterauswahl),                 │
│                           CaptureOverlayView, WindowCaptureOverlayView, CountdownWindow   │
│  Editor/                  EditorView (Vorschau, Gesten, Textfeld, Auswahl, Größengriffe), │
│                           EditorTool                                                      │
│  Rendering/               AnnotationRenderer (Vorschau) + SoftwareCompositor (Export)     │
│  Services/                ScreenCapturer, WindowCaptureService, BitmapOperations,          │
│                           ClipboardService, SettingsStore, NativeMethods,                 │
│                           Update/ (UpdateService, IUpdateService, UpdateHelper,           │
│                           UpdateHelperLauncher, UpdateChecksum, UpdateInstallation,       │
│                           UpdateHelperCommand, UpdateException, Modelle)                  │
└───────────────┬───────────────────────────────────────────────────────────────────────────┘
                │ Projektreferenz
┌───────────────▼───────────── ShotDesk.Core (net10.0, plattformunabhängig) ───────────────┐
│  PointD / RectD / ArgbColor     Werttypen (inkl. Kontrastfarbe für Text auf Farbflächen)  │
│  Annotation (Records)           Arrow-, Line-, Rectangle-, Ellipse-, Number-, Text-       │
│                                 Annotation                                                │
│  ArrowGeometry / LineAnnotationGeometry / NumberBadgeGeometry / GeometryUtil              │
│                                 Pfeilspitze, Linien-/Plakettenmaße, Abstand, Rastung       │
│  AnnotationResize               Größengriffe (Start/Ende, Ecken), Rastung, Bildbegrenzung  │
│  PixelRect                      Auswahl → ganzzahlige Bildpixel                            │
│  AnnotationDocument             Annotationen + Undo/Redo-Historie                          │
│  HotkeyGesture / HotkeyCatalog  Hotkey-Modell, Tasten-Katalog, Anzeige                    │
│  SoftwareVersion                Version parsen (v-Präfix, Suffixe) und vergleichen         │
│  AppSettings / CaptureTarget    Persistentes Einstellungsmodell mit Normalize()           │
└───────────────────────────────────────────────────────────────────────────────────────────┘
```

`ShotDesk.Core` enthält keine WPF-, Dateisystem- oder P/Invoke-Abhängigkeiten. Alle
Geometrie-, Hotkey-, Einstellungs- und Historienlogik ist dadurch ohne Oberfläche testbar.

## Datenfluss

### Aufnahme
1. `MainWindow.StartCaptureAsync` übernimmt eine offene Texteingabe und fragt bei
   ungespeicherten Änderungen nach. Aufnahmemodus (`CaptureTarget`) und Verzögerung
   stammen aus dem aktuellen UI-Zustand.
2. Das Hauptfenster wird ausgeblendet und kurz gewartet, damit der Fenstermanager es
   vom Desktop entfernt hat. Bei einer Verzögerung > 0 zeigt `RunCountdownAsync` ein
   oberstes `CountdownWindow`, das die Restsekunden herunterzählt. Ablauf meldet
   `Completed`, Esc, „Abbrechen“ oder Schließen melden `Cancelled`; das Fenster schließt
   sich in beiden Fällen selbst, bevor der Aufrufer fortfährt. Nach Ablauf wird kurz
   gewartet, damit das Countdown-Fenster nicht mehr auf dem Desktop liegt.
3. Anschließend nimmt `ScreenCapturer.CaptureVirtualScreen` den gesamten virtuellen
   Desktop per GDI-`BitBlt` (`SRCCOPY | CAPTUREBLT`) auf und normalisiert das Ergebnis
   zu deckendem `Pbgra32`. Ist die Option **Mauszeiger** aktiv (`includeCursor`), zeichnet
   `ScreenCapturer` den sichtbaren Cursor vor der Normalisierung per `GetCursorInfo` und
   `DrawIconEx` in das Standbild; die Symbolgröße stammt aus `GetIconInfo` und den
   Cursor-Bitmaps. Fehler beim Zeichnen werden abgefangen und brechen die Aufnahme nicht ab.
4. `CaptureOverlayWindow.Create` wählt die Auswahlansicht passend zum Modus:
   - **Bereich:** `CaptureOverlayView` berechnet die Auswahl in Ansichtseinheiten und
     rechnet sie über `PixelRect.FromSelection` in physische Bildpixel um.
   - **Fenster:** `WindowCaptureService.GetCapturableWindows` liefert die sichtbaren
     Top-Level-Fenster in Z-Reihenfolge; `WindowCaptureOverlayView` hebt das Fenster
     unter dem Mauszeiger hervor und liefert beim Klick dessen sichtbares Pixelrechteck
     relativ zum Standbild.
5. Nach der Auswahl schneidet `BitmapOperations.Crop` den Bereich aus dem Standbild zu.
   Das Hauptfenster wird wieder angezeigt; erst danach lädt `LoadScreenshot` das Bild in
   den Editor, damit die sichtbare Viewport-Größe für „Einpassen“ bereits feststeht.

#### Fensterliste und Grenzen
- `WindowCaptureService` enumeriert mit `EnumWindows`. Die Reihenfolge entspricht der
  Z-Reihenfolge (oberstes Fenster zuerst); `HitTest` liefert den ersten Treffer, sodass
  bei Überlappung das sichtbar oberste Fenster gewinnt.
- Ausgeschlossen werden: eigene Prozessfenster (`GetWindowThreadProcessId`),
  unsichtbare (`IsWindowVisible`), minimierte (`IsIconic`), per DWM ausgeblendete
  Fenster (`DWMWA_CLOAKED`, z. B. andere virtuelle Desktops oder ausgesetzte UWP-Apps)
  sowie Shell-Klassen (Desktop, Taskleiste, Startmenü, Task-Ansicht, Infobereich).
- Die sichtbaren Grenzen kommen aus `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)`
  und fallen bei Fehlern oder älteren Systemen auf `GetWindowRect` zurück. Anschließend
  schneidet `ClipToBounds` die Grenzen auf den virtuellen Desktop zu; vollständig
  außerhalb liegende Fenster entfallen.
- `HitTest` behandelt linke/obere Kante inklusiv und rechte/untere Kante exklusiv
  (`X ≤ x < X + Breite`), damit direkt benachbarte Fenster eindeutig bleiben.
- Die Ansicht rechnet DIP-Koordinaten über das Verhältnis von `ActualWidth`/`ActualHeight`
  zu Standbildpixeln und addiert den Ursprung des virtuellen Desktops. Dadurch
  funktionieren negative Monitorursprünge und skalierte Darstellungen, und die Auswahl
  wird unabhängig von der Darstellung immer in Standbildpixeln gemeldet.

### Einstellungen und Hotkey
- `SettingsStore.CreateDefault()` verwendet `%APPDATA%\ShotDesk\settings.json`.
  `App.OnStartup` lädt die Datei, bevor `MainWindow` erzeugt wird, und übergibt
  `AppSettings`, Store und optionale Warnung.
- Das JSON hat ein flaches, versionsbehaftetes DTO (`SchemaVersion = 1`) mit nullbaren
  Feldern. Fehlende Felder werden mit Standardwerten kombiniert; `AppSettings.Normalize`
  erzwingt anschließend für jeden Wert einen gültigen Zustand. Beschädigte, leere oder
  aus einer neueren Version stammende Dateien ergeben Standardwerte plus Warnung, die
  beim Start in der Statusleiste erscheint (sofern nicht bereits ein Hotkey-Konflikt
  gemeldet wird).
- Gespeichert wird atomar: JSON in eine temporäre Datei im Zielordner schreiben,
  `Flush(flushToDisk: true)` und `File.Move(..., overwrite: true)`. Lese- und
  Schreibfehler werden als `SettingsLoadResult`/`SettingsSaveResult` gemeldet statt
  geworfen; die App bleibt in jedem Fall bedienbar.
- Persistenzzeitpunkte: Aufnahmemodus, Verzögerung und Mauszeiger-Option sofort beim
  Ändern; Hotkey nach erfolgreicher globaler Registrierung bzw. nach „Übernehmen“ im
  Einstellungsdialog; automatische Update-Prüfung ebenfalls beim „Übernehmen“; letzter
  Ordner direkt nach erfolgreichem Öffnen und Speichern; Stil, letzter Ordner,
  Fenstergröße und Maximiert-Zustand beim Schließen. Schreibfehler landen in der
  Statusleiste und blockieren das Schließen nicht.
- `SettingsDto` ist nullbar, damit fehlende Felder (z. B. `IncludeCursor` aus einer
  0.2-Datei oder `AutomaticUpdateCheck` aus einer 0.3-Datei) mit Standardwerten ergänzt
  werden, ohne die übrigen Werte zu verlieren. `AutomaticUpdateCheck` ist standardmäßig
  `true` und lässt sich im `SettingsWindow` (Karte „UPDATES“) abschalten; die manuelle
  Update-Prüfung bleibt davon unabhängig möglich.
- `MainWindow` registriert den Hotkey in `SourceInitialized` per `RegisterHotKey` mit
  `MOD_NOREPEAT`. Schlägt das fehl (z. B. Fehler 1409 „bereits belegt“), bleibt der
  lokale WPF-Fallback über `PreviewKeyDown` aktiv; er vergleicht die aktuell
  konfigurierte Kombination und funktioniert auch während einer Texteingabe.
- `TryChangeHotkey` meldet den bisherigen globalen Hotkey ab, registriert den neuen und
  stellt bei Fehlschlag den alten wieder her. `_hotkey` wird nur bei Erfolg geändert,
  damit Anzeige, lokaler Fallback und Einstellungsdatei konsistent bleiben.
- `SettingsWindow` validiert die Eingabe selbstständig (mindestens ein Modifikator,
  unterstützte Taste) und gibt die Auswahl erst nach „Übernehmen“ zurück. Die
  eigentliche Registrierung und Fehlerbehandlung bleiben im Hauptfenster.

### Updates und Helferprozess
- **Quelle und Versionen:** `UpdateService.CheckForUpdatesAsync` ruft
  `GET https://api.github.com/repos/paulpf/ShotDesk/releases/latest` mit den festen
  Headern `Accept: application/vnd.github+json`, `X-GitHub-Api-Version: 2022-11-28` und
  `User-Agent: ShotDesk-Updater/<Version>` ab. Die aktuelle Version liefert
  `UpdateService.GetCurrentVersion()` aus der `AssemblyInformationalVersion` (Metadaten
  hinter `+` werden ignoriert, Rückfall auf die Assembly-Version). `SoftwareVersion`
  (in `ShotDesk.Core`) parst `0.4.0`, `v0.4.0`, `0.4.0+meta`, `0.4.0-rc.1` und vergleicht
  ausschließlich Major/Minor/Patch. Ein Update liegt nur vor, wenn das Release neuer ist;
  `UpdateCheckResult.Release` ist sonst `null`.
- **Antwort-Parsing und Prüfsumme:** `UpdateService` liest die JSON-Antwort mit
  `JsonDocument` (nur `tag_name`, `name`, `body`, `html_url` sowie je Asset `name`,
  `size`, `digest`, `browser_download_url`). Fehlende optionale Felder werden tolerant
  ergänzt (Titel = Tag, Notizen leer, Release-Link = Release-Übersicht). Die
  SHA-256-Prüfsumme kommt bevorzugt aus `assets[].digest` (`sha256:<hex>`), ersatzweise
  aus einer Release-Notes-Zeile mit Asset-Namen und 64-Hex-Token
  (`UpdateChecksum.ExtractFromReleaseNotes`, Format der bisherigen Prüfsummentabelle).
  Fehlt eine gültige Prüfsumme, lehnt der Download das Asset mit `UpdateException` ab
  (fail-closed). HTTP-Fehler, Rate-Limit (403/429), ungültiges JSON, fehlende oder
  unparsebare Tags, Netzwerkfehler und Zeitüberschreitungen werden in deutsche
  `UpdateException`-Meldungen übersetzt; ein Abbruch durch den Aufrufer bleibt
  `OperationCanceledException`.
- **Download:** `DownloadAsync` akzeptiert nur HTTPS-URLs, prüft Dateiname und
  Prüfsumme, begrenzt auf 300 MB (`MaxDownloadBytes`), lädt mit
  `HttpCompletionOption.ResponseHeadersRead` in eine `.partial`-Datei, berechnet den
  SHA-256-Hash während des Streamings (`IncrementalHash`), prüft deklarierte Größe,
  tatsächliche Bytes und Hash und verschiebt erst dann atomar an den Zielnamen. Jede
  Abweichung, jeder Fehler und jeder Abbruch löscht die Teildatei; Fortschritt läuft über
  `IProgress<UpdateDownloadProgress>`. `CreateDefault()` verwendet einen
  `SocketsHttpHandler` (Verbindungs-Timeout 10 s, automatische Dekomprimierung) und setzt
  `HttpClient.Timeout` auf unendlich; die eigentlichen Zeitlimits gelten pro Aufruf
  (Prüfung 15 s, Download 10 min).
- **Installationsart und Asset-Wahl:** `UpdateInstallation.Detect` prüft, ob neben der
  laufenden EXE `unins000.exe` liegt (`Installed`, sonst `Portable`).
  `UpdateRelease.GetAsset` wählt `ShotDesk-Setup-<Version>.exe` bzw. `ShotDesk.exe`.
- **Helferprozess:** Die laufende EXE kann sich nicht selbst ersetzen. `UpdateWindow`
  speichert vor der Installation über einen Callback die Einstellungen, lädt herunter,
  lässt `UpdateHelperLauncher` einen Arbeitsordner `%TEMP%\ShotDesk\Update\<Version>-<guid>`
  mit Download- (`download\`) und Helferordner (`helper\ShotDesk.exe`, Kopie der laufenden
  EXE) anlegen und startet den Helfer mit
  `--apply-update <installed|portable> <Download> <Ziel-EXE> <PID>`. Danach schließt sich
  ShotDesk ohne erneute Dirty-Abfrage (`_skipDirtyPromptOnClose`).
- **Helfer-Ablauf:** `App.OnStartup` erkennt `--apply-update` **vor** dem
  Einzelinstanz-Mutex und ohne Hauptfenster; `UpdateHelper.Run` wartet bis zu 60 s auf das
  Ende der alten PID. Bei `Installed` startet er den Installer ohne Shell mit
  `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER` (Timeout 10 min, Exitcode 0
  nötig), bei `Portable` ersetzt er die Ziel-EXE per `File.Copy(..., overwrite: true)` mit
  bis zu 20 Versuchen (250 ms Abstand). Danach startet er die Ziel-EXE mit
  `UseShellExecute`. Fehler zeigen eine deutsche `MessageBox` mit Link auf die
  Release-Seite; der Exitcode ist dann 1. Ungültige Argumente werden ebenso gemeldet.
  Der Helfer kann sich nicht selbst löschen; `CleanupOldWorkDirectories` entfernt
  Arbeitsordner, die älter als 24 Stunden sind, beim nächsten regulären Start (Best
  effort, Fehler werden bewusst ignoriert).
- **Oberfläche und Startprüfung:** `IUpdateService` abstrahiert Prüfung und Download für
  `MainWindow` und `UpdateWindow` (Produktion: `UpdateService.CreateDefault()`, Tests:
  Attrappe). `MainWindow` startet die automatische Prüfung etwa 3 s nach `Loaded` nur,
  wenn ein Dienst injiziert ist und `AppSettings.AutomaticUpdateCheck` true ist; Fehler
  bleiben still. Der Klick auf `UpdateButton` in der Statusleiste legt bei Bedarf lazy
  einen `UpdateService` an, öffnet `UpdateWindow` und übergibt ein bereits bekanntes
  verfügbares Ergebnis ohne erneute Prüfung. Der Dialog kennt die Zustände `Checking`,
  `UpToDate`, `UpdateAvailable`, `Downloading`, `Preparing`, `Error` und
  `InstallationStarted` und zeigt Version, Release-Notizen, Asset-Größe (passend zur
  erkannten Installationsart), Fortschritt und Fehlermeldungen. Vor dem Download fragt
  `MainWindow` bei ungespeicherten Änderungen nach (Standard: Nein); das Schließen des
  Hauptfensters während eines gestarteten Helfers löst keine zweite Dirty-Abfrage aus.
  Der interne Konstruktor von `UpdateWindow` erlaubt Tests mit austauschbaren Schritten
  (Bestätigung, Vor-Installations-Callback, Installationserkennung, Arbeitsordner,
  Helferstart).
- **Threading:** Fortschrittsmeldungen aus dem Download laufen über
  `DispatcherProgress<T>` (Marshalling auf den Fenster-Dispatcher), unabhängig davon, ob
  der Aufruf auf dem UI-Thread oder aus einem Hintergrundkontext kommt.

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
- **Umschalt** beim Ziehen wird über `GeometryUtil` ausgewertet: Pfeile und Linien
  rasten auf 45°-Schritte (`ConstrainAngle`), Rechtecke und Ellipsen werden zu Quadrat
  bzw. Kreis (`ConstrainSquare`).
- **Nummerierung:** `PlaceNumber` sucht die höchste vorhandene `Number` und fügt eine
  neue `NumberAnnotation` mit deren Wert + 1 (mindestens 1) an der Klickposition ein.
  Der Kontrasttext (Weiß/Dunkel) ergibt sich aus `ArgbColor.GetContrastTextColor`
  anhand der Helligkeit der Plakettenfarbe; die Plakettengröße liefert
  `NumberBadgeGeometry.GetDiameter(FontSize, Stellenzahl)`.
- **Größengriffe:** `AnnotationResize` (in `ShotDesk.Core`) bestimmt Griffe,-positionen
  und die geänderte Annotation plattformunabhängig. Pfeile und Linien besitzen die
  Griffe `Start`/`End`, Rechtecke und Ellipsen die vier Eck-Griffe; der gegenüberliegende
  Punkt bleibt fixiert, der Zeiger wird auf die Bildgrenzen begrenzt, Umschalt rastet
  wie beim Zeichnen. `EditorView` beendet die Interaktion bei zu kleinen Ergebnissen
  (`IsLargeEnough`) und zeichnet die Griffe nur im Auswahlwerkzeug.
- Trefferprüfung (von oben nach unten): Pfeile und Linien über den Abstand zur Strecke
  (`ArrowGeometry` bzw. `LineAnnotationGeometry`, Pfeile zusätzlich über die Spitze),
  Rechtecke, Ellipsen, Nummern und Text über ihre (um die Toleranz erweiterte)
  Begrenzung aus `AnnotationRenderer.GetExactBounds`.
- Texteingaben laufen über ein eingebettetes `TextBox` in einem `Canvas` über der
  Zeichenfläche. `PreviewKeyDown` fängt Enter/Esc ab, bevor das TextBox-Steuerelement
  sie verarbeitet.

### Speichern, Öffnen und Zwischenablage
- `AnnotationRenderer.Compose` delegiert an `SoftwareCompositor.Compose`. Dieser
  rastert Konturen (Pfeil, Linie, Rechteck, Ellipse, Nummern-Plakette mit Ziffer,
  Schriftumrisse aus `FormattedText.BuildGeometry`) direkt in einen Pbgra32-Pixelpuffer:
  pro Pixelzeile mehrere vertikale Stichproben, horizontale Abdeckung analytisch,
  Blending mit vormultipliziertem Alpha. Linien werden als Vereinigung zweier runder
  Kappen und eines Rechtecks, Ellipsen über Außen-/Innenkontur (`BuildEllipseContour`)
  rastert; Text und Ziffern teilen sich `RasterizeFormattedText`.
- `BitmapOperations.SavePng` schreibt in eine temporäre Datei im Zielordner
  (`.name.guid.tmp`), ruft `Flush(flushToDisk: true)` auf und verschiebt sie atomar mit
  `File.Move(..., overwrite: true)`. Bei Fehlern wird die temporäre Datei entfernt.
- `BitmapOperations.LoadImage` lädt PNG, JPEG, BMP, GIF, TIFF und weitere von WIC
  unterstützte Formate als deckendes, eingefrorenes `Pbgra32`. Der `FileStream` wird
  sofort wieder geschlossen (`OnLoad`), damit die Datei nicht gesperrt bleibt.
- Datei-Workflow im Hauptfenster: `_currentFilePath` merkt sich die zuletzt geöffnete
  oder gespeicherte Datei. „Speichern“ (`SaveCurrentImage(forceSaveAs: false)`) ruft
  zuerst `TrySaveInPlace()`: Ist der Pfad eine `.png`, wird direkt ohne Dialog
  geschrieben; bei anderen Ausgangsdateien (z. B. JPEG) bleibt das Original unangetastet
  und es öffnet sich der Speicherdialog mit PNG-Endung. „Speichern unter…“ öffnet den
  Dialog immer. Nach erfolgreichem Speichern wird der letzte Ordner gespeichert.
- `ClipboardService.CopyImage` versucht `Clipboard.SetImage` bis zu fünfmal mit
  steigender Wartezeit (60/120/180/240 ms) und ruft anschließend `Clipboard.Flush()`.

## Wichtige Entscheidungen

| Thema | Entscheidung | Begründung |
| --- | --- | --- |
| UI-Framework | WPF auf `net10.0-windows`, keine NuGet-Pakete | Keine externen Abhängigkeiten, tiefe Kontrolle über Zeichnen und DPI |
| Bildschirmaufnahme | GDI-`BitBlt` (`SRCCOPY \| CAPTUREBLT`) über P/Invoke | Kein `System.Drawing`/WinForms nötig; zuverlässig auf allen Windows-Desktop-Sitzungen |
| Ergebnisformat der Aufnahme | Immer deckendes `Pbgra32` | GDI-Bitmaps liefern über WPF `Bgra32` mit Alpha 0; ohne Normalisierung würden Exporte transparent/dunkel |
| Fensteraufnahme | Eingefrorener Desktop + DWM-Rahmengrenzen + Klickauswahl | Einheitliches Overlay-Erlebnis mit Bereichsaufnahme; exakte Übereinstimmung mit dem, was der Benutzer beim Auswählen sieht |
| Fensterfilter | Eigene/unsichtbare/minimierte/cloaked/Shell-Fenster auslassen | Verhindert leere, verdeckte oder nutzlose Auswahlziele; `IsWindowVisible` allein genügt für cloaked Fenster nicht |
| Verzögerte Aufnahme | Eigenes oberstes `CountdownWindow`, das sich vor der Aufnahme schließt | Kein Countdown im Screenshot; Abbruch per Esc/Button/Alt+F4 über einen gemeinsamen Pfad |
| Aufnahmemodus | Enum `CaptureTarget` (`Region`, `Window`) | Vermeidet Namenskonflikt mit WPF `CaptureMode`; Modus ist Teil der Einstellungen |
| Mauszeiger | Optional per `GetCursorInfo`/`DrawIconEx` ins Standbild; Fehler nicht fatal; Standard aus | Einmalige Aufnahme im Standbild, konsistent in Overlay und Ergebnis; fehlende Rechte oder Sonder-Cursor brechen die Aufnahme nicht ab |
| Bild öffnen | `BitmapOperations.LoadImage` über WIC, eingefrorenes deckendes `Pbgra32`, Datei sofort schließen | Keine Dateisperre, einheitliches Format für Editor und Export; unterstützte Formate hängen nur von den WIC-Decodern ab |
| Speichern | Bekanntes PNG-Ziel ohne Dialog (`TrySaveInPlace`), sonst Dialog; Nicht-PNG-Quellen bleiben unverändert | Häufigster Ablauf („nachbearbeiten und speichern“) ohne Reibung; das Original einer JPEG-Datei wird nicht stillschweigend überschrieben |
| Größengriffe | `AnnotationResize` in `ShotDesk.Core`; nur Pfeil/Linie (Start/Ende) und Rechteck/Ellipse (Ecken) | Eine Quelle für Griffe, Rastung und Begrenzung – Vorschau und Übernahme können nicht auseinanderlaufen; plattformunabhängig testbar |
| Neue Formen | Eigene unveränderliche Records `LineAnnotation`, `EllipseAnnotation`, `NumberAnnotation` | Kein gemeinsames „Shape“-Modell mit Sonderfällen im Renderer; jeder Typ trägt genau seine Stilfelder und ist per `with` änderbar |
| Nummerierung | Höchste vorhandene Nummer + 1; Kontrastschrift über `GetContrastTextColor`; Mindestdurchmesser 20 px | Eindeutige, stabile Reihenfolge auch nach Löschen; Lesbarkeit auf hellen und dunklen Plaketten |
| DPI | `PerMonitorV2` im Manifest; Overlay setzt physische Grenzen per `SetWindowPos` und korrigiert nach `DpiChanged` | Auswahl und Screenshot müssen in physischen Pixeln exakt übereinstimmen |
| Rendering | WPF-Vorschau + unabhängiger Software-Rasterizer für Export | Export funktioniert auch ohne GPU/aktive WPF-Pipeline; keine leeren Bilder in RDP-/VM-Sitzungen |
| RenderModus | `RenderOptions.ProcessRenderMode = SoftwareOnly` | Priorität Stabilität; für ein Screenshot-Werkzeug ausreichend Performance |
| Annotationen | Unveränderliche Records mit `Guid Id` | Einfache Undo-/Redo-Snapshots, sichere Weitergabe, `with`-Ausdrücke für Stiländerungen |
| Historie | Snapshot-basiert, Limit 100 | Einfach und fehlerarm; Dokumentgrößen sind klein |
| Reset | `AnnotationDocument.Reset()` löst kein `Changed` aus | Beim Laden eines neuen Screenshots steuert das Hauptfenster den Zustand selbst |
| Hotkey | Standard `Strg+Alt+S`, `RegisterHotKey` mit `MOD_NOREPEAT`, konfigurierbar mit Rollback | Kollidiert nicht mit „Speichern unter“ (Strg+Shift+S); belegte Kombinationen zerstören den funktionierenden Zustand nicht |
| Einstellungen | Versioniertes JSON, nullbares DTO, `Normalize()`, atomares Schreiben, Ergebnisse statt Ausnahmen | Beschädigte oder zukünftige Dateien dürfen die App nie unbrauchbar machen; Fehler bleiben sichtbar |
| Update-Quelle | GitHub Releases API (`paulpf/ShotDesk`, `releases/latest`, nur stabile Releases) | Kein eigener Server, keine zusätzliche Infrastruktur; Repository, Header und Grenzwerte sind in `UpdateService` gekapselt |
| Update-Prüfsumme | SHA-256 aus API-Digest, Fallback Release-Notes-Tabelle; fehlende Prüfsumme = Abbruch | Fail-closed; funktioniert auch für Releases ohne `digest`-Feld, solange die Notizen die Prüfsummentabelle enthalten |
| Update-Download | HTTPS-Zwang, 300-MB-Limit, `.partial`-Datei, Streaming-Hash, Aufräumen bei Fehler/Abbruch | Keine beschädigten oder halben Dateien; Download-URLs werden nie ungeprüft übernommen |
| Update-Installation | Helferkopie im Temp-Ordner, `App.OnStartup`-Abzweig vor dem Mutex, stiller Installer bzw. EXE-Ersatz mit Wiederholungen | Die laufende EXE bleibt ersetzbar, ohne Einzelinstanz-Konflikt und ohne Administratorrechte |
| Update-Automatik | Standardmäßig an, ca. 3 s nach Start, Fehler still, nie automatischer Download | Aktualität ohne Aufdringlichkeit; in den Einstellungen abschaltbar, manuelle Suche bleibt möglich |
| Update-UI | Kompakter Button in der Statusleiste, eigener Dialog mit Zuständen, `IUpdateService` trennt Netzwerk von UI | Kopfzeile bleibt bei 1040 px Mindestbreite frei; Dialog und Abläufe sind ohne Netzwerk testbar |
| Update-Sicherheit | Keine Code-Signierung; Integrität über HTTPS und SHA-256; Grenzen dokumentiert | Kein Zertifikat vorhanden – ehrliche Zwischenlösung statt Scheinsicherheit |
| Statusfarben | Grün `#34D399` für normal, Gelb `#FBBF24` für Warnung | Textliche Statusmeldung bleibt maßgeblich (nicht nur Farbe) |
| Testframework | Eigenes Konsolenprojekt ohne NuGet | Keine zusätzlichen Abhängigkeiten; volle Kontrolle über STA-Thread, Ausgabe und Exitcode |

## Erweiterungspunkte

### Neue Annotation (z. B. Freihand oder Unschärfe)
1. Record in `src\ShotDesk.Core\Annotations.cs` anlegen (erbt von `Annotation`,
   implementiert `Translate`).
2. Geometrie-Helfer in `Geometry.cs` ergänzen und in `CoreTests` prüfen.
3. `AnnotationRenderer.Draw` und `GetExactBounds` um die Vorschauzeichnung erweitern.
4. `SoftwareCompositor.RasterizeAnnotation` um die Pixelumsetzung erweitern und mit
   Pixelprüfungen in `IntegrationTests` absichern.
5. In `EditorView` Zeichengeste (`BuildDraftAnnotation`, `IsLargeEnough`),
   Trefferprüfung (`HitTest`) und ggf. Sonderfälle ergänzen.
6. Falls die Form skalierbar sein soll: `AnnotationResize.GetHandles`,
   `TryGetHandlePosition` und `Resize` erweitern.
7. In `MainWindow` Werkzeug-Schaltfläche und ggf. Stil-Handler ergänzen; in
   `SyncStyleFromSelection`/`ApplyStyleToSelection` berücksichtigen.

### Neue Farbe / Linienstärke / Schriftgröße
- Nur XAML in `MainWindow.xaml` erweitern: ein weiteres `RadioButton` mit passender
  `GroupName` und `Tag` (Farbe als `#AARRGGBB`, Zahl mit Punkt als Dezimaltrenner).
  Die Handler parsen die Tags generisch. Für dauerhaft gespeicherte neue Stufen müssen
  zusätzlich `AppSettings.AllowedStrokeThicknesses`/`AllowedFontSizes` bzw. die
  Farbnormalisierung erweitert werden.

### Neue Einstellung ergänzen
1. Eigenschaft mit Standardwert in `AppSettings` ergänzen und in `Normalize()` prüfen.
2. Feld im nullbaren `SettingsDto` von `SettingsStore`, Mapping in `FromDto`/`ToDto`.
3. Falls die Einstellung im UI änderbar sein soll: Steuerelement in `MainWindow.xaml`
   ergänzen, beim Start in `ApplyInitialUiFromSettings` vorbelegen, beim Ändern
   `PersistSettingsOrWarn()` aufrufen und in `CaptureSettingsSnapshot()` übernehmen.
4. `SettingsTests` um Roundtrip-, Default- und Normalisierungsfälle erweitern.

### Neue Aufnahmequelle oder Hotkey-Taste
- Tasten: `HotkeyKey` und `HotkeyCatalog.BuildEntries()` ergänzen; `DisplayName` und
  `SettingsWindow` folgen automatisch über den Katalog. Auf reservierte Kombinationen
  (z. B. reine Windows-Taste) verzichten.
- Aufnahmemodus: `CaptureTarget` erweitern, in `CaptureOverlayWindow.Create` eine
  passende Ansicht bereitstellen und die UI-Umschalter in `MainWindow.xaml` ergänzen.
  Die Persistenz profitiert automatisch von `Enum.TryParse` und `Normalize()`.

### Update-Kanal oder Update-Verhalten erweitern
- **Andere Quelle oder Vorabkanäle:** Repository-URL, Header, Zeitlimits und
  Größenlimit stecken in `UpdateService` (`DefaultRepository`, `CreateDefault`,
  Konstruktorparameter). Eine neue Prüfmethode kann über `IUpdateService` angebunden
  werden, ohne `MainWindow` oder `UpdateWindow` zu ändern; die Darstellung der
  Release-Notizen bleibt unverändert.
- **Zusätzliche Installationsart:** `UpdateInstallationKind`, `UpdateRelease.GetAsset`,
  `UpdateHelper.ApplyAsync` und `UpdateHelperCommand` (Modus, Parser, `ToArguments`)
  gemeinsam erweitern und in `UpdateTests` mit Attrappen absichern.
- **Weitere Dialogzustände:** `UpdateDialogState` und `UpdateWindow.ApplyState` sind die
  zentralen Stellen; der interne Test-Konstruktor erlaubt das Austauschen von
  Bestätigung, Installationserkennung, Arbeitsordner und Helferstart.

## Bewusste Grenzen des Aufbaus

- `MainWindow.xaml.cs` bündelt Aufnahme-, Einstellungs-, Hotkey- und Dateidialog-Ablauf.
  Für deutlich mehr Optionen empfiehlt sich die Auslagerung in eigene ViewModel-/
  Service-Klassen, bevor die Datei weiter wächst.
- `EditorView` verbindet Darstellung und Interaktion. Das hält die Mauslogik kurz und
  direkt, erschwert aber das Testen von Gesten ohne echten Desktop. Ein Auszug der
  Interaktionslogik in einen zustandsbasierten Controller wäre der nächste
  Refactoring-Schritt, wenn weitere Werkzeuge hinzukommen.
- Die Fensteraufnahme arbeitet auf dem eingefrorenen Desktop und nicht mit
  `PrintWindow`/DWM-Thumbnails. Das ist konsistent mit der Hover-Vorschau, stellt aber
  überdeckte Fensterinhalte nicht frei.
- Der `SoftwareCompositor` ist auf Korrektheit und Unabhängigkeit optimiert, nicht auf
  maximale Geschwindigkeit bei sehr großen Bildern. Die Abdeckungspuffer sind auf den
  Begrenzungsrahmen der jeweiligen Annotation beschränkt.
- Der globale Hotkey ist an das laufende Hauptfenster gebunden; beim Beenden wird er
  abgemeldet. Ein Betrieb ohne sichtbares Hauptfenster (Tray) ist nicht vorgesehen.
- Die Update-Funktion lädt immer das vollständige Paket und kennt weder Delta-Updates noch
  Rollback. Ohne Code-Signierung hängt die Integrität an HTTPS und der
  GitHub-Veröffentlichung; der Helfer bleibt nach einem Update im Temp-Ordner liegen, bis
  der nächste Start ihn (älter als 24 Stunden) entfernt.
- Die Update-Installation verändert die laufende Installation: Bei der portablen Kopie
  muss der Zielordner schreibbar sein, bei der installierten Kopie werden die
  Inno-Setup-Argumente und Exitcodes vorausgesetzt. Schlägt der Helfer fehl, beendet er
  sich mit einer Meldung; einen automatischen Wiederholungsversuch gibt es nicht.
