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
/// zuvor eingefrorenen Screenshot und liefert nach der Auswahl ein Pixelrechteck.
/// </summary>
public partial class CaptureOverlayWindow : Window
{
    private readonly PixelRect _virtualBounds;
    private bool _isFinalized;

    /// <summary>Wird nach gültiger Auswahl ausgelöst, bevor das Fenster geschlossen wird.</summary>
    public event EventHandler<Int32Rect>? SelectionCompleted;

    public CaptureOverlayWindow(BitmapSource snapshot, PixelRect virtualBounds)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (virtualBounds.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(virtualBounds));
        }

        _virtualBounds = virtualBounds;
        InitializeComponent();
        OverlayView.SetSnapshot(snapshot);

        // Startwerte in DIPs, damit das Fenster schon vor dem ersten Win32-SetWindowPos
        // an der richtigen Stelle erscheint. Die exakten physischen Grenzen werden
        // anschließend in ApplyPhysicalBounds gesetzt.
        double dpiScale = GetSystemDpiScale();
        Left = virtualBounds.X / dpiScale;
        Top = virtualBounds.Y / dpiScale;
        Width = virtualBounds.Width / dpiScale;
        Height = virtualBounds.Height / dpiScale;

        OverlayView.SelectionCompleted += OnViewSelectionCompleted;
        OverlayView.CancelRequested += OnViewCancelRequested;
        SourceInitialized += (_, _) => ApplyPhysicalBounds();
        Loaded += OnLoaded;
        DpiChanged += OnDpiChanged;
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
                OverlayView.Focus();
                Keyboard.Focus(OverlayView);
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
