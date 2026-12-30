using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ShotDesk.App.Capture;
using ShotDesk.App.Editor;
using ShotDesk.App.Rendering;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.App;

/// <summary>
/// Hauptfenster der Anwendung. Es koordiniert Aufnahme, Editor, Werkzeugleiste,
/// Speichern, Zwischenablage, Zoom und den globalen Hotkey.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly double[] ZoomPresets =
    [
        0.10, 0.25, 0.33, 0.50, 0.67, 0.75, 0.90,
        1.00, 1.25, 1.50, 1.75, 2.00, 2.50, 3.00, 4.00, 5.00, 6.00, 8.00,
    ];

    private const string ImageFileDialogFilter =
        "Bilder (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|" +
        "PNG-Bild (*.png)|*.png|Alle Dateien (*.*)|*.*";

    private static readonly Brush OkStatusBrush = CreateFrozenBrush(52, 211, 153);
    private static readonly Brush WarningStatusBrush = CreateFrozenBrush(251, 191, 36);

    private static readonly TimeSpan DefaultAutomaticUpdateCheckDelay = TimeSpan.FromSeconds(3);

    private readonly AnnotationDocument _document = new();
    private readonly EditorView _editor;
    private readonly SettingsStore? _settingsStore;
    private readonly string? _settingsWarning;

    private IUpdateService? _updateService;
    private UpdateCheckResult? _lastCheckResult;
    private CancellationTokenSource? _updateCheckCts;
    private bool _isCheckingUpdates;
    private bool _isUpdateDialogOpen;
    private bool _skipDirtyPromptOnClose;
    private bool _isClosed;

    private AppSettings _settings;
    private BitmapSource? _screenshot;
    private string? _currentFilePath;
    private string? _lastDirectory;

    private bool _isDirty;
    private bool _uiReady;
    private bool _isCapturing;
    private bool _isFileDialogOpen;
    private bool _isSyncingControls;
    private bool _isClosing;

    private HotkeyGesture _hotkey;
    private CaptureTarget _captureMode;
    private int _captureDelaySeconds;
    private bool _includeCursor;

    private ArgbColor _currentColor;
    private double _currentStrokeThickness;
    private double _currentFontSize;

    private IntPtr _windowHandle;
    private HwndSource? _hwndSource;
    private bool _hotkeyRegistered;

    /// <summary>Verzögerung der automatischen Update-Prüfung nach dem Laden; für Tests anpassbar.</summary>
    internal TimeSpan AutomaticUpdateCheckDelay { get; set; } = DefaultAutomaticUpdateCheckDelay;

    /// <summary>Konstruktor ohne Einstellungsdatei (z. B. für Tests); nutzt reine Standardwerte.</summary>
    public MainWindow()
        : this(AppSettings.Default, settingsStore: null, settingsWarning: null)
    {
    }

    internal MainWindow(
        AppSettings settings,
        SettingsStore? settingsStore,
        string? settingsWarning = null,
        IUpdateService? updateService = null)
    {
        _settings = (settings ?? AppSettings.Default).Normalize();
        _settingsStore = settingsStore;
        _settingsWarning = settingsWarning;
        _updateService = updateService;

        _hotkey = _settings.Hotkey;
        _captureMode = _settings.CaptureTarget;
        _captureDelaySeconds = _settings.CaptureDelaySeconds;
        _includeCursor = _settings.IncludeCursor;
        _currentColor = _settings.StyleColor;
        _currentStrokeThickness = _settings.StrokeThickness;
        _currentFontSize = _settings.FontSize;
        _lastDirectory = ExistingDirectoryOrNull(_settings.LastDirectory);

        InitializeComponent();
        ApplyWindowGeometry(_settings);
        ApplyInitialUiFromSettings();

        _editor = new EditorView(_document);
        EditorHost.Child = _editor;
        _editor.SelectionChanged += OnEditorSelectionChanged;
        _editor.ZoomChanged += OnEditorZoomChanged;
        _document.Changed += OnDocumentChanged;

        SourceInitialized += OnWindowSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private void ApplyWindowGeometry(AppSettings settings)
    {
        // Gespeicherte Maße werden auf den verfügbaren Arbeitsbereich begrenzt, damit
        // das Fenster nach einem Monitorwechsel nicht außerhalb des Bildschirms landet.
        Rect workArea = SystemParameters.WorkArea;
        double maxWidth = Math.Max(MinWidth, workArea.Width > 0 ? workArea.Width : settings.WindowWidth);
        double maxHeight = Math.Max(MinHeight, workArea.Height > 0 ? workArea.Height : settings.WindowHeight);
        Width = Math.Clamp(settings.WindowWidth, MinWidth, maxWidth);
        Height = Math.Clamp(settings.WindowHeight, MinHeight, maxHeight);

        if (settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void ApplyInitialUiFromSettings()
    {
        CaptureDelayBox.ItemsSource = new[] { "Sofort", "3 s", "5 s", "10 s" };

        _isSyncingControls = true;
        try
        {
            CaptureRegionButton.IsChecked = _captureMode == CaptureTarget.Region;
            CaptureWindowButton.IsChecked = _captureMode == CaptureTarget.Window;
            CaptureDelayBox.SelectedIndex = Array.IndexOf(AppSettings.AllowedCaptureDelays, _captureDelaySeconds);
            IncludeCursorCheckBox.IsChecked = _includeCursor;
            _ = TryCheckRadioByTag(ToolPanel, _currentColor.ToHex());
            _ = TryCheckRadioByTag(ToolPanel, _currentStrokeThickness.ToString("0.##", CultureInfo.InvariantCulture));
            _ = TryCheckRadioByTag(ToolPanel, _currentFontSize.ToString("0.##", CultureInfo.InvariantCulture));
        }
        finally
        {
            _isSyncingControls = false;
        }
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        _windowHandle = helper.Handle;
        NativeMethods.TryEnableDarkTitleBar(_windowHandle);

        _hwndSource = HwndSource.FromHwnd(_windowHandle);
        _hwndSource?.AddHook(WndProc);

        // Der Hotkey ist standardmäßig Strg+Alt+S (bewusst nicht Strg+Shift+S, weil das
        // in vielen Programmen „Speichern unter“ bedeutet) und kann in den Einstellungen
        // geändert werden. Schlägt die Registrierung fehl, bleibt der lokale Fallback.
        _hotkeyRegistered = TryRegisterHotkey(_hotkey);

        if (!_hotkeyRegistered)
        {
            SetStatus(
                $"Der globale Hotkey {_hotkey.DisplayName} ist bereits belegt. " +
                "Du kannst einen anderen Hotkey in den Einstellungen wählen oder „Aufnehmen“ nutzen.",
                isWarning: true);
        }
        else if (!string.IsNullOrWhiteSpace(_settingsWarning))
        {
            SetStatus(_settingsWarning, isWarning: true);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _uiReady = true;
        _editor.CurrentColor = _currentColor;
        _editor.CurrentStrokeThickness = _currentStrokeThickness;
        _editor.CurrentFontSize = _currentFontSize;

        UpdateCaptureUi();
        UpdateZoomLabels();
        UpdateCommandStates();
        UpdateTitle();
        ScheduleAutomaticUpdateCheck();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _isClosed = true;
        if (_updateCheckCts is not null)
        {
            _updateCheckCts.Cancel();
            _updateCheckCts.Dispose();
            _updateCheckCts = null;
        }

        if (_updateService is IDisposable disposableService)
        {
            disposableService.Dispose();
            _updateService = null;
        }

        _document.Changed -= OnDocumentChanged;
        _editor.SelectionChanged -= OnEditorSelectionChanged;
        _editor.ZoomChanged -= OnEditorZoomChanged;

        if (_windowHandle != IntPtr.Zero)
        {
            if (_hotkeyRegistered)
            {
                _ = NativeMethods.UnregisterHotKey(_windowHandle, NativeMethods.HotkeyId);
                _hotkeyRegistered = false;
            }

            _hwndSource?.RemoveHook(WndProc);
            _hwndSource = null;
        }
    }

    private bool TryRegisterHotkey(HotkeyGesture gesture)
    {
        if (_windowHandle == IntPtr.Zero || !gesture.IsValid)
        {
            return false;
        }

        uint modifiers = NativeMethods.ToWin32HotkeyModifiers(gesture.Modifiers) | NativeMethods.ModNoRepeat;
        return NativeMethods.RegisterHotKey(
            _windowHandle,
            NativeMethods.HotkeyId,
            modifiers,
            (uint)gesture.VirtualKey);
    }

    /// <summary>
    /// Registriert einen neuen globalen Hotkey. Schlägt das fehl (z. B. weil ein anderes
    /// Programm die Kombination belegt), wird der bisherige Hotkey wiederhergestellt und
    /// <c>false</c> zurückgegeben. Der lokale Fallback nutzt stets <see cref="_hotkey"/>.
    /// </summary>
    internal bool TryChangeHotkey(HotkeyGesture gesture, out string? error)
    {
        if (!gesture.IsValid)
        {
            error = "Der gewählte Hotkey ist ungültig. Bitte mindestens eine Modifikatortaste und eine unterstützte Taste wählen.";
            return false;
        }

        if (gesture == _hotkey)
        {
            error = null;
            return true;
        }

        HotkeyGesture previous = _hotkey;
        bool wasRegistered = _hotkeyRegistered;

        if (wasRegistered)
        {
            _ = NativeMethods.UnregisterHotKey(_windowHandle, NativeMethods.HotkeyId);
            _hotkeyRegistered = false;
        }

        if (TryRegisterHotkey(gesture))
        {
            _hotkey = gesture;
            _hotkeyRegistered = true;
            _settings = _settings with { Hotkey = gesture };
            UpdateCaptureUi();
            error = null;
            return true;
        }

        // Fehlversuch: den zuvor funktionierenden globalen Hotkey wieder aktivieren.
        if (wasRegistered)
        {
            _hotkeyRegistered = TryRegisterHotkey(previous);
        }

        error =
            $"Der Hotkey {gesture.DisplayName} konnte nicht registriert werden. " +
            "Möglicherweise ist er bereits durch ein anderes Programm belegt.";
        UpdateCaptureUi();
        return false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WmHotkey && wParam.ToInt32() == NativeMethods.HotkeyId)
        {
            handled = true;
            if (!_isFileDialogOpen && !_isCapturing && !_isClosing)
            {
                _ = StartCaptureAsync();
            }
        }

        return IntPtr.Zero;
    }

    // ---------------------------------------------------------------------
    // Aufnahmeoptionen und Einstellungen
    // ---------------------------------------------------------------------

    private void OnCaptureModeChecked(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _isSyncingControls)
        {
            return;
        }

        if (sender is RadioButton { Tag: string tag } &&
            Enum.TryParse(tag, ignoreCase: true, out CaptureTarget mode) &&
            Enum.IsDefined(mode))
        {
            if (mode == _captureMode)
            {
                return;
            }

            _captureMode = mode;
            UpdateCaptureUi();
            PersistSettingsOrWarn();
        }
    }

    private void OnCaptureDelayChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || _isSyncingControls)
        {
            return;
        }

        int index = CaptureDelayBox.SelectedIndex;
        if (index < 0 || index >= AppSettings.AllowedCaptureDelays.Length)
        {
            return;
        }

        int delay = AppSettings.AllowedCaptureDelays[index];
        if (delay == _captureDelaySeconds)
        {
            return;
        }

        _captureDelaySeconds = delay;
        UpdateCaptureUi();
        PersistSettingsOrWarn();
    }

    private void OnIncludeCursorChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _isSyncingControls)
        {
            return;
        }

        bool includeCursor = IncludeCursorCheckBox.IsChecked == true;
        if (includeCursor == _includeCursor)
        {
            return;
        }

        _includeCursor = includeCursor;
        UpdateCaptureUi();
        PersistSettingsOrWarn();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_isCapturing || _isFileDialogOpen || _isClosing)
        {
            return;
        }

        var dialog = new SettingsWindow(_hotkey, _settings.AutomaticUpdateCheck) { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        HotkeyGesture gesture = dialog.SelectedHotkey ?? _hotkey;
        bool hotkeyChanged = gesture != _hotkey;
        bool automaticUpdateChanged = dialog.AutomaticUpdateCheck != _settings.AutomaticUpdateCheck;
        if (!hotkeyChanged && !automaticUpdateChanged)
        {
            return;
        }

        if (hotkeyChanged && !TryChangeHotkey(gesture, out string? error))
        {
            SetStatus(error ?? "Der Hotkey konnte nicht geändert werden.", isWarning: true);
            MessageBox.Show(
                this,
                $"{error}\n\nDer bisherige Hotkey {_hotkey.DisplayName} bleibt aktiv.",
                "Hotkey nicht geändert",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (automaticUpdateChanged)
        {
            _settings = _settings with { AutomaticUpdateCheck = dialog.AutomaticUpdateCheck };
        }

        string changeText = BuildSettingsChangeText(hotkeyChanged, gesture, automaticUpdateChanged);
        if (TryPersistSettings(out string? saveError))
        {
            SetStatus(changeText);
        }
        else
        {
            SetStatus($"{changeText}, aber die Einstellungen konnten nicht gespeichert werden: {saveError}", isWarning: true);
        }
    }

    private string BuildSettingsChangeText(bool hotkeyChanged, HotkeyGesture gesture, bool automaticUpdateChanged)
    {
        string? updateText = automaticUpdateChanged
            ? (_settings.AutomaticUpdateCheck
                ? "automatische Update-Prüfung aktiviert"
                : "automatische Update-Prüfung deaktiviert")
            : null;

        if (hotkeyChanged && updateText is not null)
        {
            return $"Hotkey auf {gesture.DisplayName} geändert, {updateText}.";
        }

        if (hotkeyChanged)
        {
            return $"Hotkey auf {gesture.DisplayName} geändert.";
        }

        string text = updateText ?? "Einstellungen gespeichert";
        return $"{char.ToUpperInvariant(text[0])}{text[1..]}.";
    }

    /// <summary>Aktualisiert alle Texte und Tooltips, die von Hotkey, Modus und Verzögerung abhängen.</summary>
    private void UpdateCaptureUi()
    {
        string modeName = _captureMode == CaptureTarget.Window ? "Fenster" : "Bereich";
        string delaySuffix = _captureDelaySeconds > 0 ? $" nach {_captureDelaySeconds} s" : string.Empty;
        string hotkey = _hotkey.DisplayName;

        HotkeyHintText.Text = $"Hotkey: {hotkey}";
        CaptureButton.ToolTip = $"{modeName} aufnehmen{delaySuffix} ({hotkey})";
        EmptyCaptureButton.Content = $"{modeName} aufnehmen";
        EmptyCaptureButton.ToolTip = $"{modeName} aufnehmen{delaySuffix} ({hotkey})";
        EmptyCaptureHintText.Text = _captureDelaySeconds > 0
            ? $"Globaler Hotkey: {hotkey} · {_captureDelaySeconds} s Verzögerung"
            : $"Globaler Hotkey: {hotkey}";
        CaptureRegionButton.ToolTip = $"Bereich mit der Maus aufziehen{delaySuffix} ({hotkey})";
        CaptureWindowButton.ToolTip = $"Fenster unter dem Mauszeiger anklicken{delaySuffix} ({hotkey})";
    }

    private AppSettings CaptureSettingsSnapshot()
    {
        double width = _settings.WindowWidth;
        double height = _settings.WindowHeight;
        bool maximized = WindowState == WindowState.Maximized;

        if (IsLoaded)
        {
            Rect bounds = WindowState == WindowState.Normal
                ? new Rect(Left, Top, ActualWidth, ActualHeight)
                : RestoreBounds;
            if (bounds.Width >= MinWidth && bounds.Height >= MinHeight)
            {
                width = Math.Min(bounds.Width, AppSettings.MaxWindowExtent);
                height = Math.Min(bounds.Height, AppSettings.MaxWindowExtent);
            }
        }

        return _settings with
        {
            Hotkey = _hotkey,
            CaptureTarget = _captureMode,
            CaptureDelaySeconds = _captureDelaySeconds,
            IncludeCursor = _includeCursor,
            LastDirectory = _lastDirectory,
            StyleColor = _currentColor,
            StrokeThickness = _currentStrokeThickness,
            FontSize = _currentFontSize,
            WindowWidth = width,
            WindowHeight = height,
            WindowMaximized = maximized,
        };
    }

    /// <summary>Schreibt den aktuellen Zustand in die Einstellungsdatei; ohne Store ein reiner No-op.</summary>
    private bool TryPersistSettings(out string? error)
    {
        error = null;
        AppSettings snapshot = CaptureSettingsSnapshot();
        _settings = snapshot;

        if (_settingsStore is null)
        {
            return true;
        }

        SettingsSaveResult result = _settingsStore.Save(snapshot);
        if (!result.Success)
        {
            error = result.Error;
            return false;
        }

        return true;
    }

    private void PersistSettingsOrWarn()
    {
        if (!TryPersistSettings(out string? error))
        {
            SetStatus($"Einstellungen konnten nicht gespeichert werden: {error}", isWarning: true);
        }
    }

    // ---------------------------------------------------------------------
    // Aufnahme
    // ---------------------------------------------------------------------

    private void OnCaptureClick(object sender, RoutedEventArgs e)
    {
        _ = StartCaptureAsync();
    }

    private async Task StartCaptureAsync()
    {
        if (_isCapturing || _isFileDialogOpen || _isClosing)
        {
            return;
        }

        _isCapturing = true;
        BitmapSource? captured = null;
        Exception? captureError = null;
        bool cancelledByUser = false;

        try
        {
            // Eine offene Texteingabe wird zuerst übernommen, damit „ungespeichert“
            // korrekt erkannt und der Text bei Abbruch nicht verloren geht.
            _editor.CommitPendingText();
            if (!ConfirmDiscardUnsavedChanges(
                    "Der aktuelle Screenshot enthält ungespeicherte Änderungen. Möchtest du ihn verwerfen und einen neuen Screenshot aufnehmen?"))
            {
                return;
            }

            // Das eigene Fenster ausblenden und kurz warten, damit der Fenstermanager
            // es tatsächlich vom Desktop entfernt hat, bevor der Desktop gelesen wird.
            Hide();
            await Task.Delay(220);

            if (_captureDelaySeconds > 0)
            {
                bool countdownCompleted = await RunCountdownAsync(_captureDelaySeconds);
                if (!countdownCompleted)
                {
                    cancelledByUser = true;
                    return;
                }

                // Das Countdown-Fenster wurde bereits geschlossen; dem Fenstermanager
                // kurz Zeit geben, es vom Desktop zu entfernen, bevor Pixel gelesen werden.
                await Task.Delay(200);
            }

            PixelRect virtualBounds = ScreenCapturer.GetVirtualScreenBounds();
            BitmapSource desktop = ScreenCapturer.CaptureVirtualScreen(_includeCursor);
            CaptureOverlayWindow overlay = CaptureOverlayWindow.Create(_captureMode, desktop, virtualBounds);

            var completion = new TaskCompletionSource<Int32Rect?>(TaskCreationOptions.RunContinuationsAsynchronously);
            overlay.SelectionCompleted += (_, rect) => completion.TrySetResult(rect);
            overlay.Closed += (_, _) => completion.TrySetResult(null);

            overlay.Show();
            Int32Rect? selection = await completion.Task;
            if (selection is Int32Rect rect && rect.Width > 0 && rect.Height > 0)
            {
                captured = BitmapOperations.Crop(desktop, rect);
            }
        }
        catch (Exception ex)
        {
            // Erst merken und nach dem Wiedereinblenden des Hauptfensters melden:
            // Ein modaler Fehlerdialog mit unsichtbarem Besitzerfenster könnte sonst
            // hinter anderen Fenstern erscheinen.
            captureError = ex;
        }
        finally
        {
            _isCapturing = false;
            RestoreMainWindowAfterCapture();
        }

        if (cancelledByUser)
        {
            if (!_isClosing)
            {
                SetStatus("Aufnahme abgebrochen.");
            }

            return;
        }

        if (captureError is not null)
        {
            if (!_isClosing)
            {
                ShowError("Der Screenshot konnte nicht aufgenommen werden.", captureError);
            }

            return;
        }

        if (captured is not null && !_isClosing)
        {
            LoadScreenshot(captured);
            SetStatus(
                $"Screenshot mit {captured.PixelWidth} × {captured.PixelHeight} Pixeln aufgenommen. " +
                "Bearbeite ihn und speichere oder kopiere das Ergebnis.");
        }
    }

    /// <summary>
    /// Zeigt den Countdown und wartet auf Ablauf oder Abbruch. Das Countdown-Fenster
    /// ist zu diesem Zeitpunkt bereits geschlossen, sodass der Aufrufer nur noch kurz
    /// warten muss, bevor er den Desktop liest.
    /// </summary>
    private static async Task<bool> RunCountdownAsync(int seconds)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var countdown = new CountdownWindow(seconds);
        countdown.Completed += (_, _) => completion.TrySetResult(true);
        countdown.Cancelled += (_, _) => completion.TrySetResult(false);
        countdown.Closed += (_, _) => completion.TrySetResult(false);
        countdown.Show();
        return await completion.Task;
    }

    private void RestoreMainWindowAfterCapture()
    {
        if (_isClosing)
        {
            return;
        }

        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        _editor.Focus();
        UpdateCommandStates();
    }

    /// <summary>
    /// Übernimmt einen fertig zugeschnittenen Screenshot in den Editor. Wird nach der
    /// Aufnahme sowie von der Verifikation aufgerufen.
    /// </summary>
    internal void LoadScreenshot(BitmapSource bitmap)
    {
        LoadScreenshot(bitmap, filePath: null);
    }

    private void LoadScreenshot(BitmapSource bitmap, string? filePath)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        _screenshot = bitmap;
        _currentFilePath = filePath;
        _isDirty = false;
        DirtyIndicator.Visibility = Visibility.Collapsed;

        _editor.LoadScreenshot(bitmap, zoom: 1.0);
        EmptyState.Visibility = Visibility.Collapsed;
        EditorHost.Visibility = Visibility.Visible;
        ToolPanel.IsEnabled = true;

        FitToWindow();
        UpdateCommandStates();
        UpdateTitle();
        _editor.Focus();
    }

    // ---------------------------------------------------------------------
    // Datei öffnen
    // ---------------------------------------------------------------------

    private void OnOpenClick(object sender, RoutedEventArgs e) => OpenImageFile();

    /// <summary>Fragt eine Bilddatei ab und öffnet sie nach Rückfrage bei ungespeicherten Änderungen.</summary>
    private void OpenImageFile()
    {
        if (_isCapturing || _isFileDialogOpen || _isClosing)
        {
            return;
        }

        _editor.CommitPendingText();
        if (!ConfirmDiscardUnsavedChanges(
                "Der aktuelle Screenshot enthält ungespeicherte Änderungen. Möchtest du ihn verwerfen und eine andere Bilddatei öffnen?"))
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Bild öffnen",
            Filter = ImageFileDialogFilter,
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = ResolveInitialDirectory() ?? string.Empty,
        };

        bool? result;
        _isFileDialogOpen = true;
        try
        {
            result = dialog.ShowDialog(this);
        }
        finally
        {
            _isFileDialogOpen = false;
        }

        if (result == true)
        {
            _ = OpenImageFromFile(dialog.FileName);
        }
    }

    /// <summary>
    /// Lädt eine Bilddatei in den Editor. Schlägt das Laden fehl, bleibt der bisherige
    /// Screenshot unverändert und der Fehler wird gemeldet.
    /// </summary>
    internal bool OpenImageFromFile(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        BitmapSource image;
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(fileName);
            image = BitmapOperations.LoadImage(fullPath);
        }
        catch (Exception ex)
        {
            ShowError("Die Bilddatei konnte nicht geöffnet werden.", ex);
            return false;
        }

        LoadScreenshot(image, fullPath);
        _lastDirectory = Path.GetDirectoryName(fullPath) ?? _lastDirectory;

        string message = $"Bild geöffnet: {Path.GetFileName(fullPath)} ({image.PixelWidth} × {image.PixelHeight} px).";
        if (!IsPngPath(fullPath))
        {
            message += " Gespeichert wird als PNG.";
        }

        if (TryPersistSettings(out string? settingsError))
        {
            SetStatus(message);
        }
        else
        {
            SetStatus($"{message} Einstellungen konnten nicht gespeichert werden: {settingsError}", isWarning: true);
        }

        return true;
    }

    private string? ResolveInitialDirectory()
    {
        string? directory = _lastDirectory;
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            directory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }

        return Directory.Exists(directory) ? directory : null;
    }

    private static bool IsPngPath(string? path)
    {
        return !string.IsNullOrWhiteSpace(path) &&
               string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------------
    // Speichern und Zwischenablage
    // ---------------------------------------------------------------------

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        SaveCurrentImage(forceSaveAs: false);
    }

    private void OnSaveAsClick(object sender, RoutedEventArgs e)
    {
        SaveCurrentImage(forceSaveAs: true);
    }

    private void SaveCurrentImage(bool forceSaveAs)
    {
        if (_screenshot is null || _isFileDialogOpen)
        {
            return;
        }

        _editor.CommitPendingText();

        // „Speichern“ schreibt direkt in die zuletzt geöffnete bzw. gespeicherte PNG-Datei.
        // Bei einer anderen Ausgangsdatei (z. B. JPEG) oder auf Wunsch öffnet sich der Dialog.
        if (!forceSaveAs && TrySaveInPlace())
        {
            return;
        }

        BitmapSource composed;
        try
        {
            composed = ComposeCurrentImage();
        }
        catch (Exception ex)
        {
            ShowError("Das Bild konnte nicht zum Speichern zusammengestellt werden.", ex);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Screenshot speichern",
            Filter = "PNG-Bild (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = BuildDefaultSaveName(),
            InitialDirectory = ResolveInitialDirectory() ?? string.Empty,
        };

        _isFileDialogOpen = true;
        bool? result;
        try
        {
            result = dialog.ShowDialog(this);
        }
        finally
        {
            _isFileDialogOpen = false;
        }

        if (result == true)
        {
            _ = SaveComposedImage(composed, dialog.FileName);
        }
    }

    /// <summary>
    /// Speichert direkt in die bekannte PNG-Zieldatei, ohne einen Dialog zu zeigen.
    /// Gibt <c>true</c> zurück, wenn eine PNG-Zieldatei bekannt war und der Speichervorgang
    /// behandelt wurde (erfolgreich oder mit Fehlermeldung).
    /// </summary>
    internal bool TrySaveInPlace()
    {
        if (_screenshot is null || !IsPngPath(_currentFilePath))
        {
            return false;
        }

        _editor.CommitPendingText();

        BitmapSource composed;
        try
        {
            composed = ComposeCurrentImage();
        }
        catch (Exception ex)
        {
            ShowError("Das Bild konnte nicht zum Speichern zusammengestellt werden.", ex);
            return true;
        }

        _ = SaveComposedImage(composed, _currentFilePath!);
        return true;
    }

    /// <summary>
    /// Schreibt das bereits zusammengestellte Bild als PNG und aktualisiert Dateipfad,
    /// Titel und Status. Gibt <c>false</c> zurück (und meldet den Fehler), wenn das
    /// Speichern fehlschlägt.
    /// </summary>
    internal bool SaveComposedImage(BitmapSource composed, string fileName)
    {
        ArgumentNullException.ThrowIfNull(composed);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("Es wurde kein Dateiname angegeben.", nameof(fileName));
        }

        try
        {
            BitmapOperations.SavePng(composed, fileName);
            _currentFilePath = fileName;
            _lastDirectory = Path.GetDirectoryName(fileName) ?? _lastDirectory;
            SetDirty(false);

            // Der zuletzt verwendete Ordner wird direkt nach dem Speichern gesichert.
            // Ein Schreibfehler der Einstellungsdatei darf den erfolgreichen Export nicht
            // verschleiern, wird aber sichtbar in der Statusleiste gemeldet.
            if (TryPersistSettings(out string? settingsError))
            {
                SetStatus($"Als PNG gespeichert: {fileName}");
            }
            else
            {
                SetStatus(
                    $"Als PNG gespeichert: {fileName} (Einstellungen konnten nicht gespeichert werden: {settingsError})",
                    isWarning: true);
            }

            return true;
        }
        catch (Exception ex)
        {
            ShowError("Die PNG-Datei konnte nicht gespeichert werden.", ex);
            return false;
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        CopyCurrentImageToClipboard();
    }

    private void CopyCurrentImageToClipboard()
    {
        if (_screenshot is null)
        {
            return;
        }

        _editor.CommitPendingText();

        try
        {
            BitmapSource composed = ComposeCurrentImage();
            ClipboardService.CopyImage(composed);
            SetStatus("Screenshot in die Zwischenablage kopiert.");
        }
        catch (Exception ex)
        {
            ShowError("Der Screenshot konnte nicht in die Zwischenablage kopiert werden.", ex);
        }
    }

    private BitmapSource ComposeCurrentImage()
    {
        if (_screenshot is null)
        {
            throw new InvalidOperationException("Es ist kein Screenshot geladen.");
        }

        return AnnotationRenderer.Compose(_screenshot, _document.Annotations);
    }

    internal string BuildDefaultSaveName()
    {
        if (!string.IsNullOrWhiteSpace(_currentFilePath))
        {
            string name = Path.GetFileName(_currentFilePath);
            return IsPngPath(name) ? name : Path.GetFileNameWithoutExtension(name) + ".png";
        }

        return $"Screenshot_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png";
    }

    // ---------------------------------------------------------------------
    // Bearbeiten, Auswahl und Stil
    // ---------------------------------------------------------------------

    private void OnUndoClick(object sender, RoutedEventArgs e) => Undo();

    private void OnRedoClick(object sender, RoutedEventArgs e) => Redo();

    private void Undo()
    {
        if (_screenshot is null || _editor.IsEditingText)
        {
            return;
        }

        if (_document.Undo())
        {
            SetStatus("Letzte Änderung rückgängig gemacht.");
        }
    }

    private void Redo()
    {
        if (_screenshot is null || _editor.IsEditingText)
        {
            return;
        }

        if (_document.Redo())
        {
            SetStatus("Letzte Änderung wiederhergestellt.");
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e) => DeleteSelected();

    private void DeleteSelected()
    {
        if (_screenshot is null || _editor.IsEditingText)
        {
            return;
        }

        if (_editor.DeleteSelected())
        {
            SetStatus("Ausgewählte Annotation gelöscht.");
        }
    }

    private void OnToolChecked(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _isSyncingControls)
        {
            return;
        }

        if (sender is RadioButton { Tag: string tag } && Enum.TryParse(tag, out EditorTool tool))
        {
            _editor.ActiveTool = tool;
            UpdateCommandStates();
        }
    }

    private void OnColorChecked(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _isSyncingControls)
        {
            return;
        }

        if (sender is RadioButton { Tag: string tag } && ArgbColor.TryParseHex(tag, out ArgbColor color))
        {
            _currentColor = color;
            _editor.CurrentColor = color;
            ApplyStyleToSelection();
        }
    }

    private void OnThicknessChecked(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _isSyncingControls)
        {
            return;
        }

        if (sender is RadioButton { Tag: string tag } &&
            double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out double thickness) &&
            thickness > 0)
        {
            _currentStrokeThickness = thickness;
            _editor.CurrentStrokeThickness = thickness;
            ApplyStyleToSelection();
        }
    }

    private void OnFontSizeChecked(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _isSyncingControls)
        {
            return;
        }

        if (sender is RadioButton { Tag: string tag } &&
            double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out double fontSize) &&
            fontSize > 0)
        {
            _currentFontSize = fontSize;
            _editor.CurrentFontSize = fontSize;
            ApplyStyleToSelection();
        }
    }

    /// <summary>Wendet die aktuell gewählten Stilwerte auf eine ausgewählte Annotation an.</summary>
    private void ApplyStyleToSelection()
    {
        Annotation? selected = _editor.SelectedAnnotation;
        if (selected is null)
        {
            return;
        }

        Annotation? updated = selected switch
        {
            ArrowAnnotation arrow => arrow with
            {
                Color = _currentColor,
                StrokeThickness = _currentStrokeThickness,
            },
            LineAnnotation line => line with
            {
                Color = _currentColor,
                StrokeThickness = _currentStrokeThickness,
            },
            RectangleAnnotation rectangle => rectangle with
            {
                Color = _currentColor,
                StrokeThickness = _currentStrokeThickness,
            },
            EllipseAnnotation ellipse => ellipse with
            {
                Color = _currentColor,
                StrokeThickness = _currentStrokeThickness,
            },
            NumberAnnotation number => number with
            {
                Color = _currentColor,
                FontSize = _currentFontSize,
            },
            TextAnnotation text => text with
            {
                Color = _currentColor,
                FontSize = _currentFontSize,
            },
            _ => null,
        };

        if (updated is not null)
        {
            _document.Replace(updated);
        }
    }

    /// <summary>
    /// Übernimmt die Stilwerte einer neu ausgewählten Annotation in die Bedienelemente,
    /// damit Änderungen an Farbe, Stärke oder Größe sofort das ausgewählte Objekt betreffen.
    /// </summary>
    private void SyncStyleFromSelection()
    {
        Annotation? selected = _editor.SelectedAnnotation;
        if (selected is null)
        {
            return;
        }

        _isSyncingControls = true;
        try
        {
            switch (selected)
            {
                case ArrowAnnotation arrow:
                    SetCurrentStyle(arrow.Color, arrow.StrokeThickness, fontSize: null);
                    break;
                case LineAnnotation line:
                    SetCurrentStyle(line.Color, line.StrokeThickness, fontSize: null);
                    break;
                case RectangleAnnotation rectangle:
                    SetCurrentStyle(rectangle.Color, rectangle.StrokeThickness, fontSize: null);
                    break;
                case EllipseAnnotation ellipse:
                    SetCurrentStyle(ellipse.Color, ellipse.StrokeThickness, fontSize: null);
                    break;
                case NumberAnnotation number:
                    SetCurrentStyle(number.Color, strokeThickness: null, number.FontSize);
                    break;
                case TextAnnotation text:
                    SetCurrentStyle(text.Color, strokeThickness: null, text.FontSize);
                    break;
            }
        }
        finally
        {
            _isSyncingControls = false;
        }
    }

    private void SetCurrentStyle(ArgbColor color, double? strokeThickness, double? fontSize)
    {
        _currentColor = color;
        _editor.CurrentColor = color;
        _ = TryCheckRadioByTag(ToolPanel, color.ToHex());

        if (strokeThickness is double thickness)
        {
            _currentStrokeThickness = thickness;
            _editor.CurrentStrokeThickness = thickness;
            _ = TryCheckRadioByTag(ToolPanel, thickness.ToString("0.##", CultureInfo.InvariantCulture));
        }

        if (fontSize is double size)
        {
            _currentFontSize = size;
            _editor.CurrentFontSize = size;
            _ = TryCheckRadioByTag(ToolPanel, size.ToString("0.##", CultureInfo.InvariantCulture));
        }
    }

    private static bool TryCheckRadioByTag(DependencyObject parent, string tag)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(parent))
        {
            if (child is RadioButton radio && string.Equals(radio.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                radio.IsChecked = true;
                return true;
            }

            if (child is DependencyObject dependencyObject && TryCheckRadioByTag(dependencyObject, tag))
            {
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------------
    // Zoom
    // ---------------------------------------------------------------------

    private void OnZoomInClick(object sender, RoutedEventArgs e) => ZoomIn();

    private void OnZoomOutClick(object sender, RoutedEventArgs e) => ZoomOut();

    private void OnFitClick(object sender, RoutedEventArgs e)
    {
        if (_screenshot is not null)
        {
            FitToWindow();
            SetStatus("Bild in das Fenster eingepasst.");
        }
    }

    private void ZoomIn()
    {
        if (_screenshot is null)
        {
            return;
        }

        double next = ZoomPresets.FirstOrDefault(value => value > _editor.Zoom + 0.005, EditorView.MaxZoom);
        _editor.SetZoom(next);
    }

    private void ZoomOut()
    {
        if (_screenshot is null)
        {
            return;
        }

        double next = EditorView.MinZoom;
        for (int i = ZoomPresets.Length - 1; i >= 0; i--)
        {
            if (ZoomPresets[i] < _editor.Zoom - 0.005)
            {
                next = ZoomPresets[i];
                break;
            }
        }

        _editor.SetZoom(next);
    }

    private void FitToWindow()
    {
        if (_screenshot is null)
        {
            return;
        }

        // Der sichtbare Bereich hängt davon ab, ob Scrollleisten eingeblendet sind, und
        // diese wiederum vom gewählten Zoom. Deshalb wird der Faktor iterativ stabilisiert:
        // Nach dem Verkleinern verschwinden die Scrollleisten oft und schaffen mehr Platz.
        double zoom = _editor.Zoom;
        for (int pass = 0; pass < 4; pass++)
        {
            EditorScroll.UpdateLayout();
            double viewportWidth = EditorScroll.ViewportWidth > 0 ? EditorScroll.ViewportWidth : EditorScroll.ActualWidth;
            double viewportHeight = EditorScroll.ViewportHeight > 0 ? EditorScroll.ViewportHeight : EditorScroll.ActualHeight;

            // 32 DIP Rand auf jeder Seite, 2 DIP Rahmen und etwas Luft für Scrollleisten.
            double availableWidth = Math.Max(80, viewportWidth - 80);
            double availableHeight = Math.Max(80, viewportHeight - 80);
            double factor = Math.Min(availableWidth / _screenshot.PixelWidth, availableHeight / _screenshot.PixelHeight);

            // „Einpassen“ vergrößert kleine Screenshots nicht über 100 % hinaus.
            double next = Math.Clamp(Math.Min(1.0, factor), EditorView.MinZoom, 1.0);
            bool stable = Math.Abs(next - zoom) < 0.0005;
            zoom = next;
            _editor.SetZoom(zoom);
            if (stable)
            {
                break;
            }
        }

        EditorScroll.UpdateLayout();
        EditorScroll.ScrollToHome();
    }

    private void OnEditorZoomChanged(object? sender, EventArgs e)
    {
        UpdateZoomLabels();
        UpdateCommandStates();
    }

    private void UpdateZoomLabels()
    {
        int percent = (int)Math.Round(_editor.Zoom * 100, MidpointRounding.AwayFromZero);
        ZoomLabel.Text = $"{percent} %";
        StatusZoomText.Text = $"Zoom {percent} %";
    }

    private void OnEditorPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || _screenshot is null)
        {
            return; // Normales Scrollen übernimmt der ScrollViewer.
        }

        if (e.Delta > 0)
        {
            ZoomIn();
        }
        else if (e.Delta < 0)
        {
            ZoomOut();
        }

        e.Handled = true;
    }

    // ---------------------------------------------------------------------
    // Tastatur, Zustand und Meldungen
    // ---------------------------------------------------------------------

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys modifiers = Keyboard.Modifiers;
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control);
        bool alt = modifiers.HasFlag(ModifierKeys.Alt);
        bool shift = modifiers.HasFlag(ModifierKeys.Shift);

        // Lokaler Fallback, falls der globale Hotkey nicht registriert werden konnte.
        // Er nutzt die aktuell konfigurierte Kombination und funktioniert auch während
        // einer Texteingabe; StartCaptureAsync übernimmt den Text zuvor.
        if (MatchesActiveHotkey(key, modifiers))
        {
            e.Handled = true;
            _ = StartCaptureAsync();
            return;
        }

        // Beim Tippen im Textfeld gehören alle übrigen Tasten dem TextBox-Steuerelement
        // (inklusive dessen eigenem Rückgängig und Escape/Enter-Verhalten).
        if (_editor.IsEditingText)
        {
            return;
        }

        if (ctrl && !alt && key == Key.O)
        {
            e.Handled = true;
            OpenImageFile();
        }
        else if (ctrl && !alt && key == Key.S)
        {
            e.Handled = true;
            SaveCurrentImage(forceSaveAs: shift);
        }
        else if (ctrl && !alt && key == Key.C)
        {
            e.Handled = true;
            CopyCurrentImageToClipboard();
        }
        else if (ctrl && !alt && key == Key.Z && !shift)
        {
            e.Handled = true;
            Undo();
        }
        else if (ctrl && !alt && (key == Key.Y || (key == Key.Z && shift)))
        {
            e.Handled = true;
            Redo();
        }
        else if (key == Key.Delete)
        {
            DeleteSelected();
            e.Handled = true;
        }
        else if (key == Key.Escape)
        {
            if (_editor.HandleEscape())
            {
                e.Handled = true;
            }
        }
        else if (ctrl && (key == Key.OemPlus || key == Key.Add))
        {
            e.Handled = true;
            ZoomIn();
        }
        else if (ctrl && (key == Key.OemMinus || key == Key.Subtract))
        {
            e.Handled = true;
            ZoomOut();
        }
        else if (ctrl && (key == Key.D0 || key == Key.NumPad0))
        {
            e.Handled = true;
            if (_screenshot is not null)
            {
                FitToWindow();
            }
        }
        else if (ctrl && (key == Key.D1 || key == Key.NumPad1))
        {
            e.Handled = true;
            if (_screenshot is not null)
            {
                _editor.SetZoom(1.0);
                EditorScroll.ScrollToHome();
            }
        }
    }

    private bool MatchesActiveHotkey(Key key, ModifierKeys modifiers)
    {
        if (!_hotkey.IsValid || (modifiers & ModifierKeys.Windows) != 0)
        {
            return false;
        }

        HotkeyModifiers active = HotkeyModifiers.None;
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            active |= HotkeyModifiers.Control;
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            active |= HotkeyModifiers.Alt;
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            active |= HotkeyModifiers.Shift;
        }

        return active == _hotkey.Modifiers &&
               KeyInterop.VirtualKeyFromKey(key) == _hotkey.VirtualKey;
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _editor.CommitPendingText();

        if (_isDirty && !_skipDirtyPromptOnClose)
        {
            MessageBoxResult result = MessageBox.Show(
                this,
                "Es gibt ungespeicherte Änderungen. Möchtest du ShotDesk trotzdem beenden?",
                "Ungespeicherte Änderungen",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        // Fenstergröße, Stil und zuletzt verwendeter Ordner werden beim Beenden gesichert.
        // Ein Schreibfehler darf das Schließen nicht blockieren; Änderungen an Hotkey und
        // Aufnahmeoptionen melden Speicherfehler bereits sofort in der Statusleiste.
        _ = TryPersistSettings(out _);
        _isClosing = true;
    }

    private bool ConfirmDiscardUnsavedChanges(string message)
    {
        if (!_isDirty)
        {
            return true;
        }

        MessageBoxResult result = MessageBox.Show(
            this,
            message,
            "Ungespeicherte Änderungen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        return result == MessageBoxResult.Yes;
    }

    private void OnEditorSelectionChanged(object? sender, EventArgs e)
    {
        if (!_uiReady)
        {
            return;
        }

        SyncStyleFromSelection();
        UpdateCommandStates();
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        if (!_uiReady)
        {
            return;
        }

        _isDirty = true;
        DirtyIndicator.Visibility = Visibility.Visible;

        // Nach Undo/Redo oder Stiländerungen können sich die angezeigten Stilwerte ändern.
        SyncStyleFromSelection();
        UpdateTitle();
        UpdateCommandStates();
    }

    private void SetDirty(bool isDirty)
    {
        _isDirty = isDirty;
        DirtyIndicator.Visibility = isDirty ? Visibility.Visible : Visibility.Collapsed;
        UpdateTitle();
        UpdateCommandStates();
    }

    private void UpdateTitle()
    {
        if (_screenshot is null)
        {
            Title = "ShotDesk – Screenshot-Editor";
            return;
        }

        string name = string.IsNullOrWhiteSpace(_currentFilePath)
            ? "Unbenannt"
            : Path.GetFileName(_currentFilePath);
        string marker = _isDirty ? " *" : string.Empty;
        Title = $"ShotDesk – {name}{marker}";
    }

    private void UpdateCommandStates()
    {
        if (!_uiReady)
        {
            return;
        }

        bool hasImage = _screenshot is not null;
        bool interactive = hasImage && !_isCapturing;

        CaptureButton.IsEnabled = !_isCapturing && !_isClosing;
        OpenButton.IsEnabled = !_isCapturing && !_isFileDialogOpen && !_isClosing;
        EmptyOpenButton.IsEnabled = OpenButton.IsEnabled;
        CaptureOptionsPanel.IsEnabled = !_isCapturing && !_isFileDialogOpen && !_isClosing;
        SettingsButton.IsEnabled = !_isCapturing && !_isFileDialogOpen && !_isClosing;
        SaveButton.IsEnabled = interactive;
        SaveAsButton.IsEnabled = interactive;
        SaveButton.ToolTip = IsPngPath(_currentFilePath)
            ? $"Speichern nach {Path.GetFileName(_currentFilePath)} (Strg+S); Speichern unter mit Strg+Umschalt+S"
            : "Als PNG speichern (Strg+S)";
        CopyButton.IsEnabled = interactive;
        UndoButton.IsEnabled = interactive && _document.CanUndo;
        RedoButton.IsEnabled = interactive && _document.CanRedo;
        ZoomOutButton.IsEnabled = interactive && _editor.Zoom > EditorView.MinZoom + 0.0001;
        ZoomInButton.IsEnabled = interactive && _editor.Zoom < EditorView.MaxZoom - 0.0001;
        FitButton.IsEnabled = interactive;
        ToolPanel.IsEnabled = interactive;
        DeleteButton.IsEnabled = interactive && _editor.SelectedAnnotationId is not null;

        ImageInfoText.Text = _screenshot is null
            ? "Kein Screenshot"
            : $"{_screenshot.PixelWidth} × {_screenshot.PixelHeight} px";

        UpdateUpdateButtonState(!_isCapturing && !_isFileDialogOpen && !_isClosing && !_isUpdateDialogOpen);
    }

    // ---------------------------------------------------------------------
    // Updates
    // ---------------------------------------------------------------------

    private void ScheduleAutomaticUpdateCheck()
    {
        if (_updateService is null || !_settings.AutomaticUpdateCheck)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _updateCheckCts = cts;
        _ = RunAutomaticUpdateCheckAsync(cts);
    }

    private async Task RunAutomaticUpdateCheckAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(AutomaticUpdateCheckDelay, cts.Token);
            if (cts.IsCancellationRequested || _isClosed || _isClosing || _updateService is not { } service)
            {
                return;
            }

            _isCheckingUpdates = true;
            UpdateCommandStates();
            try
            {
                UpdateCheckResult result = await service.CheckForUpdatesAsync(UpdateService.GetCurrentVersion(), cts.Token);
                if (cts.IsCancellationRequested || _isClosed || _isClosing)
                {
                    return;
                }

                _lastCheckResult = result;
                if (result is { IsUpdateAvailable: true, Release: { } release })
                {
                    SetStatus($"Update {release.Version} ist verfügbar.");
                }
            }
            catch (OperationCanceledException)
            {
                // Fenster wurde geschlossen.
            }
            catch (UpdateException)
            {
                // Die automatische Prüfung bleibt bei Fehlern bewusst still.
            }
            catch (Exception)
            {
                // Auch unerwartete Fehler dürfen den Programmstart nicht stören.
            }
            finally
            {
                _isCheckingUpdates = false;
                if (!_isClosed && !_isClosing)
                {
                    UpdateCommandStates();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Verzögerung wurde durch Schließen abgebrochen.
        }
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_isCapturing || _isFileDialogOpen || _isClosing || _isUpdateDialogOpen || _isCheckingUpdates)
        {
            return;
        }

        IUpdateService? service = _updateService;
        if (service is null)
        {
            try
            {
                service = UpdateService.CreateDefault();
            }
            catch (Exception ex)
            {
                ShowError("Update-Dienst konnte nicht gestartet werden", ex);
                return;
            }

            _updateService = service;
        }

        UpdateCheckResult? knownResult = _lastCheckResult is { IsUpdateAvailable: true, Release: not null } known
            ? known
            : null;

        bool installationStarted = false;
        _isUpdateDialogOpen = true;
        UpdateCommandStates();
        try
        {
            var dialog = new UpdateWindow(
                service,
                UpdateService.GetCurrentVersion(),
                knownResult,
                confirmInstallation: ConfirmUpdateInstallation,
                beforeInstallation: () => _ = TryPersistSettings(out _))
            {
                Owner = this,
            };

            _ = dialog.ShowDialog();
            if (dialog.CheckResult is { } result)
            {
                _lastCheckResult = result;
            }

            installationStarted = dialog.InstallationStarted;
        }
        finally
        {
            _isUpdateDialogOpen = false;
            if (!_isClosed)
            {
                UpdateCommandStates();
            }
        }

        if (installationStarted)
        {
            // Der Benutzer hat die Installation bestätigt (inkl. eventueller Dirty-Warnung);
            // der Helfer wartet auf das Ende dieses Prozesses.
            _skipDirtyPromptOnClose = true;
            Close();
        }
    }

    private bool ConfirmUpdateInstallation()
    {
        return ConfirmDiscardUnsavedChanges(
            "Es gibt ungespeicherte Änderungen. Beim Installieren des Updates wird ShotDesk beendet und die Änderungen gehen verloren. Möchtest du das Update trotzdem installieren?");
    }

    private void UpdateUpdateButtonState(bool interactive)
    {
        UpdateButton.IsEnabled = interactive && !_isCheckingUpdates;

        if (_isCheckingUpdates)
        {
            UpdateButton.Content = "Suche nach Updates…";
            UpdateButton.ToolTip = "Es wird nach Updates gesucht.";
            ApplyUpdateButtonStyle(isAccent: false);
            return;
        }

        if (_lastCheckResult is { IsUpdateAvailable: true, Release: { } release })
        {
            UpdateButton.Content = $"Update {release.Version} verfügbar";
            UpdateButton.ToolTip = $"Version {release.Version} herunterladen und installieren";
            ApplyUpdateButtonStyle(isAccent: true);
            return;
        }

        UpdateButton.Content = "Nach Updates suchen";
        UpdateButton.ToolTip = "Bei GitHub nach einer neuen Version suchen";
        ApplyUpdateButtonStyle(isAccent: false);
    }

    private void ApplyUpdateButtonStyle(bool isAccent)
    {
        Style? desired = TryFindResource(isAccent ? "AccentButton" : "ToolbarButton") as Style;
        if (desired is not null && !ReferenceEquals(UpdateButton.Style, desired))
        {
            UpdateButton.Style = desired;
        }
    }

    private static string? ExistingDirectoryOrNull(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Directory.Exists(path) ? path : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private void SetStatus(string message, bool isWarning = false)
    {
        StatusText.Text = message;
        StatusDot.Fill = isWarning ? WarningStatusBrush : OkStatusBrush;
    }

    private void ShowError(string title, Exception exception)
    {
        SetStatus(title, isWarning: true);
        MessageBox.Show(
            this,
            $"{title}\n\n{exception.Message}",
            "ShotDesk – Fehler",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
