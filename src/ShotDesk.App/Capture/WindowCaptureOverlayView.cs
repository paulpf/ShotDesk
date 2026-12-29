using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.App.Capture;

/// <summary>
/// Zeigt den eingefrorenen Desktop für die Fensteraufnahme. Das Fenster unter dem
/// Mauszeiger wird hervorgehoben und mit einem Klick als Auswahl gemeldet; die
/// Auswahl wird als Pixelrechteck relativ zur linken oberen Ecke des virtuellen
/// Desktops zurückgegeben, damit der Aufrufer sie direkt aus dem Standbild schneiden kann.
/// </summary>
public sealed class WindowCaptureOverlayView : FrameworkElement
{
    private static readonly Brush DimBrush = CreateFrozenBrush(Color.FromArgb(170, 7, 12, 20));
    private static readonly Brush BadgeBackgroundBrush = CreateFrozenBrush(Color.FromArgb(238, 11, 18, 28));
    private static readonly Brush BadgeBorderBrush = CreateFrozenBrush(Color.FromArgb(110, 125, 211, 252));
    private static readonly Brush AccentBrush = CreateFrozenBrush(Color.FromRgb(56, 189, 248));
    private static readonly Brush ShadowBrush = CreateFrozenBrush(Color.FromArgb(130, 0, 0, 0));
    private static readonly Brush TextBrush = CreateFrozenBrush(Color.FromRgb(241, 245, 249));
    private static readonly Typeface UiTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface UiSemiboldTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private readonly BitmapSource _snapshot;
    private readonly PixelRect _virtualBounds;
    private readonly IReadOnlyList<CapturableWindow> _windows;
    private CapturableWindow? _hoveredWindow;

    public WindowCaptureOverlayView(
        BitmapSource snapshot,
        PixelRect virtualBounds,
        IReadOnlyList<CapturableWindow> windows)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (virtualBounds.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(virtualBounds), "Die Bildschirmgrenzen müssen eine positive Größe haben.");
        }

        ArgumentNullException.ThrowIfNull(windows);

        _snapshot = snapshot;
        _virtualBounds = virtualBounds;
        _windows = windows;

        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Cursor = Cursors.Arrow;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        AutomationProperties.SetName(this, "Fensterauswahl");
        AutomationProperties.SetAutomationId(this, "WindowCaptureOverlay");
    }

    /// <summary>Wird nach Auswahl eines Fensters mit dem Pixelrechteck relativ zum Standbild ausgelöst.</summary>
    public event EventHandler<Int32Rect>? SelectionCompleted;

    /// <summary>Wird bei Rechtsklick ausgelöst und fordert das Abbrechen der Aufnahme an.</summary>
    public event EventHandler? CancelRequested;

    /// <summary>Das aktuell hervorgehobene Fenster; für Tests und Diagnose einsehbar.</summary>
    internal CapturableWindow? HoveredWindow => _hoveredWindow;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var fullRect = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawImage(_snapshot, fullRect);

        Rect? highlighted = _hoveredWindow is null ? null : GetHighlightRect(_hoveredWindow);
        if (highlighted is Rect selection && selection.Width > 0 && selection.Height > 0)
        {
            // EvenOdd-Regel: Der Dimmschleier bedeckt alles außer dem hervorgehobenen Fenster.
            var mask = new GeometryGroup { FillRule = FillRule.EvenOdd };
            mask.Children.Add(new RectangleGeometry(fullRect));
            mask.Children.Add(new RectangleGeometry(selection));
            mask.Freeze();
            dc.DrawGeometry(DimBrush, null, mask);

            var shadowPen = new Pen(ShadowBrush, 5);
            shadowPen.Freeze();
            var accentPen = new Pen(AccentBrush, 2);
            accentPen.Freeze();
            dc.DrawRectangle(null, shadowPen, selection);
            dc.DrawRectangle(null, accentPen, selection);

            DrawWindowBadge(dc, selection, _hoveredWindow!);
        }
        else
        {
            dc.DrawRectangle(DimBrush, null, fullRect);
            DrawHint(dc, fullRect);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        UpdateHover(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        UpdateHover(null);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _ = SelectAtViewPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        RequestCancel();
        e.Handled = true;
    }

    /// <summary>
    /// Aktualisiert das hervorgehobene Fenster für einen Punkt in DIP-Koordinaten
    /// dieser Ansicht. <c>null</c> entfernt die Hervorhebung (Maus hat die Ansicht verlassen).
    /// </summary>
    internal void UpdateHover(Point? pointInView)
    {
        CapturableWindow? hit = pointInView is Point point ? HitTestViewPoint(point) : null;
        if (hit == _hoveredWindow)
        {
            return;
        }

        _hoveredWindow = hit;
        Cursor = hit is null ? Cursors.Arrow : Cursors.Hand;
        InvalidateVisual();
    }

    /// <summary>Ermittelt das oberste Fenster unter einem Punkt in DIP-Koordinaten der Ansicht.</summary>
    internal CapturableWindow? HitTestViewPoint(Point pointInView)
    {
        if (!TryMapViewPointToScreenPixel(pointInView, out int screenX, out int screenY))
        {
            return null;
        }

        return WindowCaptureService.HitTest(_windows, screenX, screenY);
    }

    /// <summary>
    /// Meldet das Fenster unter dem angegebenen Ansichtspunkt als Auswahl. Liefert
    /// <c>false</c>, wenn dort kein aufnehmbares Fenster liegt.
    /// </summary>
    internal bool SelectAtViewPoint(Point pointInView)
    {
        CapturableWindow? hit = HitTestViewPoint(pointInView);
        if (hit is null)
        {
            return false;
        }

        Int32Rect selection = GetRelativePixelRect(hit);
        if (selection.Width <= 0 || selection.Height <= 0)
        {
            return false;
        }

        SelectionCompleted?.Invoke(this, selection);
        return true;
    }

    /// <summary>Fordert das Abbrechen der Aufnahme an (Rechtsklick).</summary>
    internal void RequestCancel()
    {
        CancelRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Rechnet die physischen Fenstergrenzen in DIP-Koordinaten dieser Ansicht um.
    /// Die Ansicht bedeckt den gesamten virtuellen Desktop, sodass die Skalierung
    /// zwischen Standbildpixeln und Ansichtsgröße konstant ist.
    /// </summary>
    internal Rect GetHighlightRect(CapturableWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (ActualWidth <= 0 || ActualHeight <= 0 || _snapshot.PixelWidth <= 0 || _snapshot.PixelHeight <= 0)
        {
            return Rect.Empty;
        }

        Int32Rect pixels = GetRelativePixelRect(window);
        if (pixels.Width <= 0 || pixels.Height <= 0)
        {
            return Rect.Empty;
        }

        double scaleX = ActualWidth / _snapshot.PixelWidth;
        double scaleY = ActualHeight / _snapshot.PixelHeight;
        return new Rect(
            pixels.X * scaleX,
            pixels.Y * scaleY,
            pixels.Width * scaleX,
            pixels.Height * scaleY);
    }

    private bool TryMapViewPointToScreenPixel(Point pointInView, out int screenX, out int screenY)
    {
        screenX = 0;
        screenY = 0;
        if (ActualWidth <= 0 || ActualHeight <= 0 || _snapshot.PixelWidth <= 0 || _snapshot.PixelHeight <= 0)
        {
            return false;
        }

        if (pointInView.X < 0 || pointInView.Y < 0 ||
            pointInView.X > ActualWidth || pointInView.Y > ActualHeight)
        {
            return false;
        }

        int localX = (int)Math.Floor(Math.Clamp(pointInView.X, 0, ActualWidth) * _snapshot.PixelWidth / ActualWidth);
        int localY = (int)Math.Floor(Math.Clamp(pointInView.Y, 0, ActualHeight) * _snapshot.PixelHeight / ActualHeight);
        localX = Math.Clamp(localX, 0, _snapshot.PixelWidth - 1);
        localY = Math.Clamp(localY, 0, _snapshot.PixelHeight - 1);
        screenX = _virtualBounds.X + localX;
        screenY = _virtualBounds.Y + localY;
        return true;
    }

    /// <summary>
    /// Liefert das sichtbare Pixelrechteck eines Fensters relativ zur linken oberen
    /// Ecke des Standbilds. Fenster, die über den virtuellen Desktop hinausragen,
    /// werden dabei zuverlässig beschnitten.
    /// </summary>
    private Int32Rect GetRelativePixelRect(CapturableWindow window)
    {
        PixelRect visible = WindowCaptureService.ClipToBounds(window.Bounds, _virtualBounds);
        if (visible.IsEmpty)
        {
            return new Int32Rect(0, 0, 0, 0);
        }

        int x = visible.X - _virtualBounds.X;
        int y = visible.Y - _virtualBounds.Y;
        int width = Math.Min(visible.Width, _snapshot.PixelWidth - x);
        int height = Math.Min(visible.Height, _snapshot.PixelHeight - y);
        if (x < 0 || y < 0 || width <= 0 || height <= 0)
        {
            return new Int32Rect(0, 0, 0, 0);
        }

        return new Int32Rect(x, y, width, height);
    }

    private void DrawHint(DrawingContext dc, Rect fullRect)
    {
        string text = _windows.Count == 0
            ? "Kein aufnehmbares Fenster gefunden   ·   Esc oder Rechtsklick zum Abbrechen"
            : "Fenster unter dem Mauszeiger anklicken   ·   Esc oder Rechtsklick zum Abbrechen";
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            UiTypeface,
            13.5,
            TextBrush,
            pixelsPerDip);

        const double horizontalPadding = 20;
        const double verticalPadding = 10;
        double pillWidth = Math.Min(formatted.Width + (2 * horizontalPadding), Math.Max(0, fullRect.Width - 24));
        double pillHeight = formatted.Height + (2 * verticalPadding);
        double x = Math.Max(12, (fullRect.Width - pillWidth) / 2);
        double y = Math.Max(18, Math.Min(36, fullRect.Height * 0.04));
        var pill = new Rect(x, y, pillWidth, pillHeight);

        var borderPen = new Pen(BadgeBorderBrush, 1);
        borderPen.Freeze();
        dc.DrawRoundedRectangle(BadgeBackgroundBrush, borderPen, pill, pillHeight / 2, pillHeight / 2);
        dc.DrawText(formatted, new Point(x + horizontalPadding, y + verticalPadding));
    }

    private void DrawWindowBadge(DrawingContext dc, Rect selection, CapturableWindow window)
    {
        Int32Rect pixels = GetRelativePixelRect(window);
        if (pixels.Width <= 0 || pixels.Height <= 0)
        {
            return;
        }

        string title = !string.IsNullOrWhiteSpace(window.Title)
            ? window.Title
            : !string.IsNullOrWhiteSpace(window.ClassName) ? window.ClassName : "Fenster";
        string text = $"{title}   ·   {pixels.Width} × {pixels.Height} px";

        const double horizontalPadding = 10;
        const double verticalPadding = 5;
        double maxBadgeWidth = Math.Min(520, Math.Max(160, ActualWidth - 16));
        double maxTextWidth = Math.Max(40, maxBadgeWidth - (2 * horizontalPadding));
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            UiSemiboldTypeface,
            12.5,
            TextBrush,
            pixelsPerDip)
        {
            MaxTextWidth = maxTextWidth,
            Trimming = TextTrimming.CharacterEllipsis,
        };

        double badgeWidth = Math.Min(maxBadgeWidth, formatted.Width + (2 * horizontalPadding));
        double badgeHeight = formatted.Height + (2 * verticalPadding);

        double maxX = Math.Max(8, ActualWidth - badgeWidth - 8);
        double maxY = Math.Max(8, ActualHeight - badgeHeight - 8);
        double x = Math.Clamp(selection.Left + 8, 8, maxX);

        // Bevorzugt unter dem Fenster; wenn dort kein Platz ist, oberhalb oder innen.
        double y = selection.Bottom + 10;
        if (y > maxY)
        {
            y = selection.Top - badgeHeight - 10;
        }

        if (y < 8)
        {
            y = Math.Clamp(selection.Top + 8, 8, maxY);
        }

        var badge = new Rect(x, y, badgeWidth, badgeHeight);
        var borderPen = new Pen(BadgeBorderBrush, 1);
        borderPen.Freeze();
        dc.DrawRoundedRectangle(BadgeBackgroundBrush, borderPen, badge, 7, 7);
        dc.DrawText(formatted, new Point(x + horizontalPadding, y + verticalPadding));
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
