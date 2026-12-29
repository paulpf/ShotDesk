using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.App.Capture;

/// <summary>
/// Randloses, oberstes Fenster über dem gesamten virtuellen Desktop. Es zeigt den
/// zuvor eingefrorenen Screenshot und lässt den Benutzer entweder einen Bereich
/// aufziehen (Bereichsaufnahme) oder ein Fenster anklicken (Fensteraufnahme).
/// Beide Wege liefern ein Pixelrechteck relativ zum Standbild.
/// </summary>
public partial class CaptureOverlayWindow : Window
{
    private readonly PixelRect _virtualBounds;
    private readonly FrameworkElement _activeView;
    private bool _isFinalized;

    /// <summary>Wird nach gültiger Auswahl ausgelöst, bevor das Fenster geschlossen wird.</summary>
    public event EventHandler<Int32Rect>? SelectionCompleted;

    /// <summary>Bereichsaufnahme: freie Rechteckauswahl per Mausziehen.</summary>
    public CaptureOverlayWindow(BitmapSource snapshot, PixelRect virtualBounds)
        : this(snapshot, virtualBounds, useWindowSelection: false, windows: null)
    {
    }

    /// <summary>Fensteraufnahme: Auswahl per Hover-Rahmen und Klick auf ein Fenster.</summary>
    public CaptureOverlayWindow(
        BitmapSource snapshot,
        PixelRect virtualBounds,
        IReadOnlyList<CapturableWindow> windows)
        : this(
            snapshot,
            virtualBounds,
            useWindowSelection: true,
            windows ?? throw new ArgumentNullException(nameof(windows)))
    {
    }

    private CaptureOverlayWindow(
        BitmapSource snapshot,
        PixelRect virtualBounds,
        bool useWindowSelection,
        IReadOnlyList<CapturableWindow>? windows)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (virtualBounds.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(virtualBounds));
        }

        _virtualBounds = virtualBounds;
        InitializeComponent();

        if (useWindowSelection)
        {
            Title = "Fenster auswählen";
            var windowView = new WindowCaptureOverlayView(snapshot, virtualBounds, windows!);
            windowView.SelectionCompleted += OnViewSelectionCompleted;
            windowView.CancelRequested += OnViewCancelRequested;
            _activeView = windowView;
            Cursor = Cursors.Arrow;
        }
        else
        {
            var regionView = new CaptureOverlayView();
            regionView.SetSnapshot(snapshot);
            regionView.SelectionCompleted += OnViewSelectionCompleted;
            regionView.CancelRequested += OnViewCancelRequested;
            _activeView = regionView;
            Cursor = Cursors.Cross;
        }

        Content = _activeView;

        // Startwerte in DIPs, damit das Fenster schon vor dem ersten Win32-SetWindowPos
        // an der richtigen Stelle erscheint. Die exakten physischen Grenzen werden
        // anschließend in ApplyPhysicalBounds gesetzt.
        double dpiScale = GetSystemDpiScale();
        Left = virtualBounds.X / dpiScale;
        Top = virtualBounds.Y / dpiScale;
        Width = virtualBounds.Width / dpiScale;
        Height = virtualBounds.Height / dpiScale;

        SourceInitialized += (_, _) => ApplyPhysicalBounds();
        Loaded += OnLoaded;
        DpiChanged += OnDpiChanged;
    }

    /// <summary>Die aktuell angezeigte Auswahlansicht (Bereich oder Fenster); für Tests einsehbar.</summary>
    internal FrameworkElement ActiveView => _activeView;

    /// <summary>
    /// Erstellt die passende Auswahlüberlagerung für den gewählten Aufnahmemodus.
    /// Nur im Fenstermodus werden die aktuell sichtbaren Fenster enumeriert.
    /// </summary>
    public static CaptureOverlayWindow Create(
        CaptureTarget target,
        BitmapSource snapshot,
        PixelRect virtualBounds)
    {
        return target == CaptureTarget.Window
            ? new CaptureOverlayWindow(snapshot, virtualBounds, WindowCaptureService.GetCapturableWindows())
            : new CaptureOverlayWindow(snapshot, virtualBounds);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyPhysicalBounds();

        // Nach dem ersten Layout und einer möglichen DPI-Anpassung erneut exakt
        // positionieren und anschließend den Tastaturfokus sicherstellen.
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                ApplyPhysicalBounds();
                Activate();
                Focus();
                _activeView.Focus();
                Keyboard.Focus(_activeView);
            }),
            DispatcherPriority.Loaded);
    }

    private void OnDpiChanged(object sender, DpiChangedEventArgs e)
    {
        // WPF würde das Fenster beim Monitorwechsel auf die neue DPI skalieren. Für eine
        // bildschirmfüllende Auswahlüberlagerung müssen die physischen Grenzen aber
        // unverändert bleiben, daher werden sie nach der DPI-Umstellung erneut gesetzt.
        Dispatcher.BeginInvoke(new Action(ApplyPhysicalBounds), DispatcherPriority.Loaded);
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            FinalizeAndClose();
        }
    }

    private void OnViewSelectionCompleted(object? sender, Int32Rect rect)
    {
        if (_isFinalized)
        {
            return;
        }

        _isFinalized = true;
        SelectionCompleted?.Invoke(this, rect);
        Close();
    }

    private void OnViewCancelRequested(object? sender, EventArgs e)
    {
        FinalizeAndClose();
    }

    private void FinalizeAndClose()
    {
        if (_isFinalized)
        {
            return;
        }

        _isFinalized = true;
        Close();
    }

    private void ApplyPhysicalBounds()
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        // SetWindowPos arbeitet in physischen Pixeln und umgeht damit Rundungsfehler
        // bei der Umrechnung in WPF-DIPs auf Monitoren mit abweichender Skalierung.
        _ = NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HwndTopmost,
            _virtualBounds.X,
            _virtualBounds.Y,
            _virtualBounds.Width,
            _virtualBounds.Height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpShowWindow);
    }

    private static double GetSystemDpiScale()
    {
        try
        {
            uint dpi = NativeMethods.GetDpiForSystem();
            return dpi >= 96 ? dpi / 96.0 : 1.0;
        }
        catch (EntryPointNotFoundException)
        {
            return 1.0;
        }
    }
}
