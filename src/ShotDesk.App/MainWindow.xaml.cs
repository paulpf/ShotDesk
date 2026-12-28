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

    private static readonly Brush OkStatusBrush = CreateFrozenBrush(52, 211, 153);
    private static readonly Brush WarningStatusBrush = CreateFrozenBrush(251, 191, 36);

    private readonly AnnotationDocument _document = new();
    private readonly EditorView _editor;

    private BitmapSource? _screenshot;
    private string? _currentFilePath;
    private string? _lastDirectory;

    private bool _isDirty;
    private bool _uiReady;
    private bool _isCapturing;
    private bool _isSaveDialogOpen;
    private bool _isSyncingControls;
    private bool _isClosing;

    private ArgbColor _currentColor = new(255, 229, 57, 53);
    private double _currentStrokeThickness = 4;
    private double _currentFontSize = 24;

    private IntPtr _windowHandle;
    private HwndSource? _hwndSource;
    private bool _hotkeyRegistered;

    public MainWindow()
    {
        InitializeComponent();

        _editor = new EditorView(_document);
        EditorHost.Child = _editor;
        _editor.SelectionChanged += OnEditorSelectionChanged;
        _editor.ZoomChanged += OnEditorZoomChanged;
        _document.Changed += OnDocumentChanged;

        SourceInitialized += OnWindowSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        _windowHandle = helper.Handle;
        NativeMethods.TryEnableDarkTitleBar(_windowHandle);

        _hwndSource = HwndSource.FromHwnd(_windowHandle);
        _hwndSource?.AddHook(WndProc);

        // Globaler Hotkey: Strg+Alt+S. Bewusst nicht Strg+Shift+S, weil das in vielen
        // Programmen „Speichern unter“ bedeutet und global belegt nicht höflich wäre.
        _hotkeyRegistered = NativeMethods.RegisterHotKey(
            _windowHandle,
            NativeMethods.HotkeyId,
            NativeMethods.ModControl | NativeMethods.ModAlt | NativeMethods.ModNoRepeat,
            NativeMethods.VirtualKeyS);

        if (!_hotkeyRegistered)
        {
            SetStatus(
                "Der globale Hotkey Strg+Alt+S ist bereits belegt. Nutze die Schaltfläche „Aufnehmen“.",
                isWarning: true);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _uiReady = true;
        _editor.CurrentColor = _currentColor;
        _editor.CurrentStrokeThickness = _currentStrokeThickness;
        _editor.CurrentFontSize = _currentFontSize;

        UpdateZoomLabels();
        UpdateCommandStates();
        UpdateTitle();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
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

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WmHotkey && wParam.ToInt32() == NativeMethods.HotkeyId)
        {
            handled = true;
            if (!_isSaveDialogOpen && !_isCapturing && !_isClosing)
            {
                _ = StartCaptureAsync();
            }
        }

        return IntPtr.Zero;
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
        if (_isCapturing || _isSaveDialogOpen || _isClosing)
        {
            return;
        }

        _isCapturing = true;
        BitmapSource? captured = null;
        Exception? captureError = null;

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

            PixelRect virtualBounds = ScreenCapturer.GetVirtualScreenBounds();
            BitmapSource desktop = ScreenCapturer.CaptureVirtualScreen();
            var overlay = new CaptureOverlayWindow(desktop, virtualBounds);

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
        ArgumentNullException.ThrowIfNull(bitmap);

        _screenshot = bitmap;
        _currentFilePath = null;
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
    // Speichern und Zwischenablage
    // ---------------------------------------------------------------------

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        SaveCurrentImage();
    }

    private void SaveCurrentImage()
    {
        if (_screenshot is null || _isSaveDialogOpen)
        {
            return;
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
        };

        string? initialDirectory = _lastDirectory;
        if (string.IsNullOrWhiteSpace(initialDirectory) || !Directory.Exists(initialDirectory))
        {
            initialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }

        dialog.InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : string.Empty;

        _isSaveDialogOpen = true;
        bool? result;
        try
        {
            result = dialog.ShowDialog(this);
        }
        finally
        {
            _isSaveDialogOpen = false;
        }

        if (result == true)
        {
            _ = SaveComposedImage(composed, dialog.FileName);
        }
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
            SetStatus($"Als PNG gespeichert: {fileName}");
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

    private string BuildDefaultSaveName()
    {
        if (!string.IsNullOrWhiteSpace(_currentFilePath))
        {
            return Path.GetFileName(_currentFilePath);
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
            RectangleAnnotation rectangle => rectangle with
            {
                Color = _currentColor,
                StrokeThickness = _currentStrokeThickness,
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
                case RectangleAnnotation rectangle:
                    SetCurrentStyle(rectangle.Color, rectangle.StrokeThickness, fontSize: null);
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
        // Er funktioniert auch während einer Texteingabe; StartCaptureAsync übernimmt
        // den eingegebenen Text, bevor es entscheidet, ob etwas verworfen wird.
        if (ctrl && alt && key == Key.S)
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

        if (ctrl && !alt && key == Key.S)
        {
            e.Handled = true;
            SaveCurrentImage();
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

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _editor.CommitPendingText();

        if (_isDirty)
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
        SaveButton.IsEnabled = interactive;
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
