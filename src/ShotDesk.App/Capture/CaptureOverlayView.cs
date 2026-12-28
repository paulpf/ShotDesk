using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotDesk.Core;

namespace ShotDesk.App.Capture;

/// <summary>
/// Zeigt den eingefrorenen Desktop, dimmt ihn ab und lässt den Benutzer einen
/// rechteckigen Bereich aufziehen. Die Auswahl wird erst beim Loslassen der
/// Maustaste in ganzzahlige Bildpixel umgerechnet und gemeldet.
/// </summary>
public sealed class CaptureOverlayView : FrameworkElement
{
    private static readonly Brush DimBrush = CreateFrozenBrush(Color.FromArgb(170, 7, 12, 20));
    private static readonly Brush HintBackgroundBrush = CreateFrozenBrush(Color.FromArgb(238, 11, 18, 28));
    private static readonly Brush HintBorderBrush = CreateFrozenBrush(Color.FromArgb(110, 125, 211, 252));
    private static readonly Brush AccentBrush = CreateFrozenBrush(Color.FromRgb(56, 189, 248));
    private static readonly Brush ShadowBrush = CreateFrozenBrush(Color.FromArgb(130, 0, 0, 0));
    private static readonly Brush TextBrush = CreateFrozenBrush(Color.FromRgb(241, 245, 249));
    private static readonly Brush SecondaryTextBrush = CreateFrozenBrush(Color.FromRgb(186, 204, 224));
    private static readonly Typeface UiTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface UiSemiboldTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private BitmapSource? _snapshot;
    private bool _isDragging;
    private Point _selectionStart;
    private Point _selectionCurrent;

    public CaptureOverlayView()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        AutomationProperties.SetName(this, "Bereichsauswahl");
        AutomationProperties.SetAutomationId(this, "CaptureOverlay");
    }

    public event EventHandler<Int32Rect>? SelectionCompleted;

    public event EventHandler? CancelRequested;

    public void SetSnapshot(BitmapSource snapshot)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_snapshot is null || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var fullRect = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawImage(_snapshot, fullRect);

        Rect selection = GetNormalizedSelection();
        if (selection.Width > 0 && selection.Height > 0)
        {
            // EvenOdd-Regel: Der Dimmschleier bedeckt alles außer der Auswahl.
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
        }
        else
        {
            dc.DrawRectangle(DimBrush, null, fullRect);
        }

        if (_isDragging && selection.Width > 0 && selection.Height > 0)
        {
            DrawSizeBadge(dc, selection);
        }
        else if (!_isDragging)
        {
            DrawHint(dc, fullRect);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_snapshot is null)
        {
            return;
        }

        Focus();
        _isDragging = true;
        _selectionStart = ClampToView(e.GetPosition(this));
        _selectionCurrent = _selectionStart;
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isDragging)
        {
            return;
        }

        _selectionCurrent = ClampToView(e.GetPosition(this));
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isDragging)
        {
            return;
        }

        _selectionCurrent = ClampToView(e.GetPosition(this));
        _isDragging = false;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        Rect selection = GetNormalizedSelection();
        PixelRect pixels = ConvertToPixels(selection);
        if (pixels.Width < 2 || pixels.Height < 2)
        {
            // Zu kleiner Klick/Strich: Auswahl verwerfen und im Auswahlmodus bleiben.
            _selectionStart = default;
            _selectionCurrent = default;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        SelectionCompleted?.Invoke(this, new Int32Rect(pixels.X, pixels.Y, pixels.Width, pixels.Height));
        e.Handled = true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        CancelRequested?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_isDragging)
        {
            // Unerwarteter Fokusverlust: laufende Auswahl verwerfen.
            _isDragging = false;
            _selectionStart = default;
            _selectionCurrent = default;
            InvalidateVisual();
        }
    }

    private Point ClampToView(Point point)
    {
        return new Point(
            Math.Clamp(point.X, 0, Math.Max(0, ActualWidth)),
            Math.Clamp(point.Y, 0, Math.Max(0, ActualHeight)));
    }

    private Rect GetNormalizedSelection()
    {
        double x = Math.Min(_selectionStart.X, _selectionCurrent.X);
        double y = Math.Min(_selectionStart.Y, _selectionCurrent.Y);
        double width = Math.Abs(_selectionCurrent.X - _selectionStart.X);
        double height = Math.Abs(_selectionCurrent.Y - _selectionStart.Y);
        return new Rect(x, y, width, height);
    }

    private PixelRect ConvertToPixels(Rect selectionInViewUnits)
    {
        if (_snapshot is null || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return PixelRect.Empty;
        }

        double scaleX = _snapshot.PixelWidth / ActualWidth;
        double scaleY = _snapshot.PixelHeight / ActualHeight;
        var topLeft = new PointD(selectionInViewUnits.Left * scaleX, selectionInViewUnits.Top * scaleY);
        var bottomRight = new PointD(selectionInViewUnits.Right * scaleX, selectionInViewUnits.Bottom * scaleY);
        return PixelRect.FromSelection(topLeft, bottomRight, _snapshot.PixelWidth, _snapshot.PixelHeight);
    }

    private void DrawHint(DrawingContext dc, Rect fullRect)
    {
        const string text = "Bereich mit der Maus aufziehen   ·   Esc oder Rechtsklick zum Abbrechen";
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            UiTypeface,
            13.5,
            TextBrush,
            pixelsPerDip);

        double horizontalPadding = 20;
        double verticalPadding = 10;
        double pillWidth = formatted.Width + (2 * horizontalPadding);
        double pillHeight = formatted.Height + (2 * verticalPadding);
        double x = Math.Max(12, (fullRect.Width - pillWidth) / 2);
        double y = Math.Max(18, Math.Min(36, fullRect.Height * 0.04));
        var pill = new Rect(x, y, Math.Min(pillWidth, fullRect.Width - 24), pillHeight);

        var borderPen = new Pen(HintBorderBrush, 1);
        borderPen.Freeze();
        dc.DrawRoundedRectangle(HintBackgroundBrush, borderPen, pill, pillHeight / 2, pillHeight / 2);
        dc.DrawText(formatted, new Point(x + horizontalPadding, y + verticalPadding));
    }

    private void DrawSizeBadge(DrawingContext dc, Rect selection)
    {
        PixelRect pixels = ConvertToPixels(selection);
        if (pixels.IsEmpty)
        {
            return;
        }

        string text = $"{pixels.Width} × {pixels.Height} px";
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            UiSemiboldTypeface,
            12.5,
            TextBrush,
            pixelsPerDip);

        double paddingX = 10;
        double paddingY = 5;
        double badgeWidth = formatted.Width + (2 * paddingX);
        double badgeHeight = formatted.Height + (2 * paddingY);

        double maxX = Math.Max(8, ActualWidth - badgeWidth - 8);
        double maxY = Math.Max(8, ActualHeight - badgeHeight - 8);
        double x = Math.Clamp(selection.Left + 8, 8, maxX);

        // Bevorzugt unter der Auswahl; wenn dort kein Platz ist, oberhalb oder innen.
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
        var borderPen = new Pen(HintBorderBrush, 1);
        borderPen.Freeze();
        dc.DrawRoundedRectangle(HintBackgroundBrush, borderPen, badge, 7, 7);
        dc.DrawText(formatted, new Point(x + paddingX, y + paddingY));
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
