using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ShotDesk.App.Rendering;
using ShotDesk.Core;

namespace ShotDesk.App.Editor;

/// <summary>
/// Interaktive Zeichenfläche: zeigt den Screenshot samt Annotationen an, verarbeitet
/// Maus-/Tastatureingaben für alle Werkzeuge und blendet für die Textwerkzeuge ein
/// direkt im Bild positioniertes Eingabefeld ein.
/// </summary>
/// <remarks>
/// Modellkoordinaten sind immer Bildpixel. Für die Darstellung wird mit
/// <see cref="_zoom"/> in geräteunabhängige Einheiten (DIPs) umgerechnet.
/// </remarks>
public sealed class EditorView : Grid
{
    public const double MinZoom = 0.10;
    public const double MaxZoom = 8.0;

    private const double TextEditorMinimumWidthDip = 176;
    private const double TextEditorMinimumHeightDip = 44;
    private const double DragThresholdDip = 4.0;
    private const double HitToleranceDip = 5.0;
    private const double HandleSizeDip = 8.0;
    private const double HandleHitRadiusDip = 8.0;

    private readonly AnnotationDocument _document;
    private readonly Border _textEditorHost;
    private readonly TextBox _textEditor;

    private BitmapSource? _screenshot;
    private double _zoom = 1.0;

    private EditorTool _activeTool = EditorTool.Select;
    private Guid? _selectedAnnotationId;

    private InteractionMode _interaction = InteractionMode.None;
    private PointD _dragStart;
    private Annotation? _draftAnnotation;
    private Annotation? _dragOriginal;
    private Annotation? _dragPreview;
    private RectD _dragOriginalBounds;
    private ResizeHandle _resizeHandle;

    private bool _isEditingText;
    private PointD _textAnchor;

    private ArgbColor _currentColor = new(255, 229, 57, 53);
    private double _currentStrokeThickness = 4;
    private double _currentFontSize = 24;

    public EditorView(AnnotationDocument document)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _document.Changed += OnDocumentChanged;

        Background = Brushes.Transparent;
        ClipToBounds = true;
        Focusable = true;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        SnapsToDevicePixels = true;
        AutomationProperties.SetName(this, "Screenshot-Editor");
        AutomationProperties.SetAutomationId(this, "EditorView");

        // Eingabefeld für Textannotationen. Es liegt in einem Canvas über der Zeichenfläche,
        // damit es pixelgenau an der angeklickten Bildposition platziert werden kann.
        _textEditor = new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.NoWrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            SelectionBrush = new SolidColorBrush(Color.FromArgb(150, 56, 189, 248)),
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(4, 2, 4, 2),
            MinWidth = TextEditorMinimumWidthDip,
            MaxWidth = 560,
            MaxHeight = 220,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FocusVisualStyle = null,
        };
        AutomationProperties.SetName(_textEditor, "Texteingabe");
        // PreviewKeyDown (Tunneling) läuft vor der Tastenverarbeitung des TextBox-Steuerelements.
        // So wird ein Zeilenumbruch bei Enter zuverlässig verhindert, während Umschalt+Enter
        // ungehindert an das TextBox weitergereicht wird.
        _textEditor.PreviewKeyDown += OnTextEditorPreviewKeyDown;
        _textEditor.LostKeyboardFocus += OnTextEditorLostKeyboardFocus;
        _textEditor.PreviewMouseDown += (_, _) => { /* Klicks im Eingabefeld dürfen nicht an die Zeichenfläche gelangen. */ };

        _textEditorHost = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(238, 11, 17, 24)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = _textEditor,
            Visibility = Visibility.Collapsed,
        };

        var overlay = new Canvas
        {
            // Kein Hintergrund: leere Bereiche lassen Mausereignisse an die Zeichenfläche durch.
            Background = null,
            IsHitTestVisible = true,
        };
        overlay.Children.Add(_textEditorHost);
        Children.Add(overlay);

        UpdateCursor();
    }

    public event EventHandler? SelectionChanged;

    public event EventHandler? ZoomChanged;

    /// <summary>Aktuell geladener Screenshot oder <c>null</c> im Leerzustand.</summary>
    public BitmapSource? Screenshot => _screenshot;

    public double Zoom => _zoom;

    public bool IsEditingText => _isEditingText;

    public EditorTool ActiveTool
    {
        get => _activeTool;
        set
        {
            if (_activeTool == value)
            {
                return;
            }

            CommitPendingText();
            CancelPointerInteraction();
            _activeTool = value;
            UpdateCursor();
            InvalidateVisual();
        }
    }

    public ArgbColor CurrentColor
    {
        get => _currentColor;
        set
        {
            _currentColor = value;
            if (_isEditingText)
            {
                _textEditor.Foreground = AnnotationRenderer.ToBrush(value);
                _textEditor.CaretBrush = AnnotationRenderer.ToBrush(value);
            }
        }
    }

    public double CurrentStrokeThickness
    {
        get => _currentStrokeThickness;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _currentStrokeThickness = value;
        }
    }

    public double CurrentFontSize
    {
        get => _currentFontSize;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _currentFontSize = value;
            if (_isEditingText)
            {
                _textEditor.FontSize = Math.Max(10, value * _zoom);
            }
        }
    }

    public Guid? SelectedAnnotationId
    {
        get => _selectedAnnotationId;
        private set
        {
            Guid? normalized = value is Guid id && _document.Annotations.Any(a => a.Id == id)
                ? value
                : null;
            if (_selectedAnnotationId == normalized)
            {
                return;
            }

            _selectedAnnotationId = normalized;
            InvalidateVisual();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Die aktuell ausgewählte Annotation (nicht der flüchtige Ziehvorschau-Zustand).</summary>
    public Annotation? SelectedAnnotation =>
        _selectedAnnotationId is Guid id
            ? _document.Annotations.FirstOrDefault(a => a.Id == id)
            : null;

    /// <summary>
    /// Lädt einen neuen Screenshot, leert das Dokument samt Historie und setzt den Zoom.
    /// Wird sowohl nach der Aufnahme als auch beim ersten Anzeigen verwendet.
    /// </summary>
    public void LoadScreenshot(BitmapSource screenshot, double zoom)
    {
        ArgumentNullException.ThrowIfNull(screenshot);

        ExitTextEditing(restoreFocus: false);
        ResetPointerInteraction(releaseCapture: true);
        _document.Reset();
        _selectedAnnotationId = null;
        _screenshot = screenshot;
        _zoom = ClampZoom(zoom);
        ApplySurfaceSize();
        ApplyBitmapScalingMode();

        SelectionChanged?.Invoke(this, EventArgs.Empty);
        ZoomChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>Ändert den Zoom und bricht laufende Zeichen-/Ziehgesten sauber ab.</summary>
    public void SetZoom(double zoom)
    {
        double clamped = ClampZoom(zoom);
        if (Math.Abs(clamped - _zoom) < 0.0001 || _screenshot is null)
        {
            return;
        }

        CommitPendingText();
        ResetPointerInteraction(releaseCapture: true);
        _zoom = clamped;
        ApplySurfaceSize();
        ApplyBitmapScalingMode();
        ZoomChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>
    /// Übernimmt ein eventuell offenes Textfeld. Gibt <c>true</c> zurück, wenn dabei
    /// eine nicht-leere Textannotation hinzugefügt wurde.
    /// </summary>
    public bool CommitPendingText()
    {
        if (!_isEditingText)
        {
            return false;
        }

        string rawText = _textEditor.Text;
        PointD anchor = _textAnchor;
        ArgbColor color = _currentColor;
        double fontSize = _currentFontSize;

        ExitTextEditing(restoreFocus: false);

        string text = rawText.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\r', '\n');
        if (string.IsNullOrWhiteSpace(text))
        {
            InvalidateVisual();
            return false;
        }

        var annotation = new TextAnnotation(anchor, text, color, fontSize);
        _document.Add(annotation);
        SelectedAnnotationId = annotation.Id;
        InvalidateVisual();
        return true;
    }

    /// <summary>Löscht die ausgewählte Annotation (Entf-Taste oder Schaltfläche).</summary>
    public bool DeleteSelected()
    {
        if (_interaction != InteractionMode.None || _selectedAnnotationId is not Guid id)
        {
            return false;
        }

        return _document.Remove(id);
    }

    /// <summary>
    /// Behandelt die Escape-Taste: laufende Geste abbrechen, Texteingabe verwerfen
    /// oder Auswahl aufheben. Gibt <c>true</c> zurück, wenn etwas behandelt wurde.
    /// </summary>
    public bool HandleEscape()
    {
        if (_isEditingText)
        {
            ExitTextEditing(restoreFocus: true);
            return true;
        }

        if (_interaction != InteractionMode.None)
        {
            ResetPointerInteraction(releaseCapture: true);
            UpdateCursor();
            InvalidateVisual();
            return true;
        }

        if (_selectedAnnotationId is not null)
        {
            SelectedAnnotationId = null;
            return true;
        }

        return false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        if (_screenshot is null)
        {
            return;
        }

        double surfaceWidth = _screenshot.PixelWidth * _zoom;
        double surfaceHeight = _screenshot.PixelHeight * _zoom;
        dc.DrawImage(_screenshot, new Rect(0, 0, surfaceWidth, surfaceHeight));

        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (Annotation annotation in _document.Annotations)
        {
            Annotation visible = _dragPreview is not null && annotation.Id == _dragPreview.Id
                ? _dragPreview
                : annotation;
            AnnotationRenderer.Draw(dc, visible, _zoom, pixelsPerDip);
        }

        if (_draftAnnotation is not null)
        {
            AnnotationRenderer.Draw(dc, _draftAnnotation, _zoom, pixelsPerDip);
        }

        if (TryGetDisplayedSelection(out Annotation? selected))
        {
            DrawSelectionOutline(dc, AnnotationRenderer.GetExactBounds(selected));
            if (_activeTool == EditorTool.Select)
            {
                DrawResizeHandles(dc, selected);
            }
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_screenshot is null)
        {
            return;
        }

        if (_isEditingText)
        {
            // Klicks innerhalb des Eingabefelds (inklusive Rahmen und Innenabstand)
            // gehören der Texteingabe. Ein Klick auf die Zeichenfläche außerhalb
            // übernimmt dagegen den eingegebenen Text und wird danach normal behandelt.
            Point inEditor = e.GetPosition(_textEditorHost);
            bool insideTextEditor =
                inEditor.X >= 0 && inEditor.Y >= 0 &&
                inEditor.X <= _textEditorHost.ActualWidth &&
                inEditor.Y <= _textEditorHost.ActualHeight;
            if (insideTextEditor)
            {
                return;
            }

            CommitPendingText();
        }

        PointD imagePoint = ClampToImage(ToImage(e.GetPosition(this)));
        Focus();

        if (_activeTool == EditorTool.Text)
        {
            BeginTextEditing(imagePoint);
            e.Handled = true;
            return;
        }

        if (_activeTool == EditorTool.Number)
        {
            PlaceNumber(imagePoint);
            e.Handled = true;
            return;
        }

        if (_activeTool == EditorTool.Select)
        {
            // Größengriffe der aktuellen Auswahl haben Vorrang vor der Trefferprüfung,
            // damit auch Griffe, die auf anderen Annotationen liegen, sicher ziehbar sind.
            Annotation? selected = SelectedAnnotation;
            if (selected is not null && TryHitResizeHandle(selected, imagePoint, out ResizeHandle handle))
            {
                _interaction = InteractionMode.Resizing;
                _resizeHandle = handle;
                _dragStart = imagePoint;
                _dragOriginal = selected;
                _dragPreview = selected;
                CaptureMouse();
                UpdateCursor(GetResizeCursor(handle));
                e.Handled = true;
                return;
            }

            Annotation? hit = HitTest(imagePoint);
            SelectedAnnotationId = hit?.Id;
            if (hit is not null)
            {
                _interaction = InteractionMode.Moving;
                _dragStart = imagePoint;
                _dragOriginal = hit;
                _dragPreview = hit;
                _dragOriginalBounds = AnnotationRenderer.GetExactBounds(hit);
                CaptureMouse();
                UpdateCursor();
            }

            e.Handled = true;
            return;
        }

        // Pfeil, Linie, Rechteck oder Ellipse: Ziehgeste beginnen.
        _interaction = InteractionMode.Drawing;
        _dragStart = imagePoint;
        _draftAnnotation = null;
        _dragPreview = null;
        _dragOriginal = null;
        CaptureMouse();
        UpdateCursor();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_screenshot is null)
        {
            return;
        }

        PointD imagePoint = ClampToImage(ToImage(e.GetPosition(this)));

        switch (_interaction)
        {
            case InteractionMode.Drawing:
                _draftAnnotation = BuildDraftAnnotation(imagePoint, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                InvalidateVisual();
                e.Handled = true;
                break;

            case InteractionMode.Moving:
                UpdateDragPreview(imagePoint);
                e.Handled = true;
                break;

            case InteractionMode.Resizing:
                UpdateResizePreview(imagePoint, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                e.Handled = true;
                break;

            default:
                if (_activeTool == EditorTool.Select)
                {
                    if (TryHitSelectionHandle(imagePoint, out ResizeHandle hoverHandle))
                    {
                        UpdateCursor(GetResizeCursor(hoverHandle));
                    }
                    else
                    {
                        UpdateCursor(HitTest(imagePoint) is not null ? Cursors.SizeAll : Cursors.Arrow);
                    }
                }

                break;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_interaction == InteractionMode.None)
        {
            return;
        }

        PointD imagePoint = _screenshot is null
            ? _dragStart
            : ClampToImage(ToImage(e.GetPosition(this)));

        if (_interaction == InteractionMode.Drawing)
        {
            Annotation? completed = BuildDraftAnnotation(imagePoint, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            ResetPointerInteraction(releaseCapture: true);

            if (completed is not null && IsLargeEnough(completed))
            {
                _document.Add(completed);
                SelectedAnnotationId = completed.Id;
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_interaction == InteractionMode.Moving)
        {
            UpdateDragPreview(imagePoint);
            Annotation? preview = _dragPreview;
            ResetPointerInteraction(releaseCapture: true);

            if (preview is not null)
            {
                // Replace ist ein No-Op, wenn keine Bewegung stattfand.
                _document.Replace(preview);
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_interaction == InteractionMode.Resizing)
        {
            UpdateResizePreview(imagePoint, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            Annotation? preview = _dragPreview;
            ResetPointerInteraction(releaseCapture: true);

            // Zu kleine Ergebnisse (z. B. versehentliches Klicken ohne Ziehen) werden
            // verworfen; die ursprüngliche Annotation bleibt dann unverändert.
            if (preview is not null && IsLargeEnough(preview))
            {
                _document.Replace(preview);
            }

            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (_interaction != InteractionMode.None)
        {
            ResetPointerInteraction(releaseCapture: true);
            UpdateCursor();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);

        // Wird die Mausaufnahme unerwartet entzogen (z. B. Alt+Tab), wird die Geste
        // verworfen, damit keine halbfertige Annotation zurückbleibt.
        if (_interaction != InteractionMode.None)
        {
            ResetPointerInteraction(releaseCapture: false);
            UpdateCursor();
            InvalidateVisual();
        }
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        if (_selectedAnnotationId is Guid id && !_document.Annotations.Any(a => a.Id == id))
        {
            SelectedAnnotationId = null;
        }

        InvalidateVisual();
    }

    private void OnTextEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_isEditingText)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            ExitTextEditing(restoreFocus: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            CommitPendingText();

            // Nach dem Übernehmen mit Enter ist das Textfeld geschlossen. Die Tastatur-
            // fokussierung muss zurück auf die Zeichenfläche, damit Kürzel wie Strg+Z wirken.
            Focus();
            Keyboard.Focus(this);
            e.Handled = true;
        }
    }

    private void OnTextEditorLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Fokuswechsel (z. B. Klick auf „Speichern“) übernimmt den eingegebenen Text.
        if (_isEditingText)
        {
            CommitPendingText();
        }
    }

    private void BeginTextEditing(PointD imagePoint)
    {
        ExitTextEditing(restoreFocus: false);
        ResetPointerInteraction(releaseCapture: true);
        SelectedAnnotationId = null;

        // Nahe dem rechten/unteren Bildrand wird der Anker so verschoben, dass das
        // Eingabefeld ausreichend Platz innerhalb der sichtbaren Fläche hat.
        double maxX = Math.Max(0, (_screenshot!.PixelWidth * _zoom - TextEditorMinimumWidthDip - 16) / _zoom);
        double maxY = Math.Max(0, (_screenshot.PixelHeight * _zoom - TextEditorMinimumHeightDip - 12) / _zoom);
        _textAnchor = new PointD(Math.Min(imagePoint.X, maxX), Math.Min(imagePoint.Y, maxY));
        _isEditingText = true;

        _textEditor.Text = string.Empty;
        _textEditor.FontSize = Math.Max(10, _currentFontSize * _zoom);
        _textEditor.Foreground = AnnotationRenderer.ToBrush(_currentColor);
        _textEditor.CaretBrush = AnnotationRenderer.ToBrush(_currentColor);
        _textEditorHost.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 125, 211, 252));

        Canvas.SetLeft(_textEditorHost, Math.Max(0, (_textAnchor.X * _zoom) - 4));
        Canvas.SetTop(_textEditorHost, Math.Max(0, (_textAnchor.Y * _zoom) - 4));
        _textEditorHost.Visibility = Visibility.Visible;

        // Sofort fokussieren und zusätzlich nach dem nächsten Layoutdurchlauf erneut,
        // falls das frisch eingeblendete Feld beim ersten Versuch noch nicht fokussierbar war.
        _textEditor.Focus();
        Keyboard.Focus(_textEditor);
        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                if (_isEditingText)
                {
                    _textEditor.Focus();
                    Keyboard.Focus(_textEditor);
                }
            }));
    }

    private void ExitTextEditing(bool restoreFocus)
    {
        if (!_isEditingText)
        {
            return;
        }

        _isEditingText = false;
        _textEditorHost.Visibility = Visibility.Collapsed;
        _textEditor.Text = string.Empty;

        if (restoreFocus)
        {
            Focus();
        }

        InvalidateVisual();
    }

    private Annotation? BuildDraftAnnotation(PointD current, bool constrain)
    {
        if (_screenshot is null)
        {
            return null;
        }

        PointD end = current;
        if (constrain)
        {
            end = _activeTool is EditorTool.Arrow or EditorTool.Line
                ? GeometryUtil.ConstrainAngle(_dragStart, current)
                : GeometryUtil.ConstrainSquare(_dragStart, current);
            end = ClampToImage(end);
        }

        return _activeTool switch
        {
            EditorTool.Arrow => new ArrowAnnotation(_dragStart, end, _currentColor, _currentStrokeThickness),
            EditorTool.Line => new LineAnnotation(_dragStart, end, _currentColor, _currentStrokeThickness),
            EditorTool.Rectangle => new RectangleAnnotation(
                RectD.FromPoints(_dragStart, end),
                _currentColor,
                _currentStrokeThickness),
            EditorTool.Ellipse => new EllipseAnnotation(
                RectD.FromPoints(_dragStart, end),
                _currentColor,
                _currentStrokeThickness),
            _ => null,
        };
    }

    /// <summary>
    /// Setzt eine neue Nummern-Plakette an die angeklickte Stelle. Die Nummerierung
    /// läuft fortlaufend weiter (höchste vorhandene Nummer + 1).
    /// </summary>
    private void PlaceNumber(PointD imagePoint)
    {
        int nextNumber = 1;
        foreach (Annotation existing in _document.Annotations)
        {
            if (existing is NumberAnnotation number && number.Number >= nextNumber)
            {
                nextNumber = number.Number + 1;
            }
        }

        var annotation = new NumberAnnotation(imagePoint, nextNumber, _currentColor, _currentFontSize);
        _document.Add(annotation);
        SelectedAnnotationId = annotation.Id;
    }

    private bool IsLargeEnough(Annotation annotation)
    {
        double threshold = DragThresholdDip / _zoom;
        return annotation switch
        {
            ArrowAnnotation arrow => arrow.Start.DistanceTo(arrow.End) >= threshold,
            LineAnnotation line => line.Start.DistanceTo(line.End) >= threshold,
            RectangleAnnotation rect => rect.Rect.Width >= threshold && rect.Rect.Height >= threshold,
            EllipseAnnotation ellipse => ellipse.Rect.Width >= threshold && ellipse.Rect.Height >= threshold,
            _ => false,
        };
    }

    private void UpdateDragPreview(PointD current)
    {
        if (_dragOriginal is null || _screenshot is null)
        {
            return;
        }

        RectD bounds = _dragOriginalBounds;
        double dx = current.X - _dragStart.X;
        double dy = current.Y - _dragStart.Y;

        // Verschiebung so begrenzen, dass die Annotation vollständig im Bild bleibt.
        double minDx = -bounds.Left;
        double maxDx = _screenshot.PixelWidth - bounds.Right;
        double minDy = -bounds.Top;
        double maxDy = _screenshot.PixelHeight - bounds.Bottom;

        dx = maxDx < minDx ? 0 : Math.Clamp(dx, minDx, maxDx);
        dy = maxDy < minDy ? 0 : Math.Clamp(dy, minDy, maxDy);

        Annotation moved = (Annotation)_dragOriginal.Translate(dx, dy);
        _dragPreview = moved == _dragOriginal ? _dragOriginal : moved;
        InvalidateVisual();
    }

    private void UpdateResizePreview(PointD current, bool constrain)
    {
        if (_dragOriginal is null || _screenshot is null)
        {
            return;
        }

        var imageBounds = new RectD(0, 0, _screenshot.PixelWidth, _screenshot.PixelHeight);
        Annotation? resized = AnnotationResize.Resize(_dragOriginal, _resizeHandle, current, imageBounds, constrain);
        if (resized is null)
        {
            return;
        }

        _dragPreview = resized;
        InvalidateVisual();
    }

    /// <summary>
    /// Prüft, ob ein Bildpunkt auf einem Größengriff der aktuellen Auswahl liegt.
    /// Wird für die Cursorform beim Überfahren und für die Trefferprüfung beim Ziehen genutzt.
    /// </summary>
    internal bool TryHitSelectionHandle(PointD imagePoint, out ResizeHandle handle)
    {
        Annotation? selected = SelectedAnnotation;
        if (selected is null)
        {
            handle = default;
            return false;
        }

        return TryHitResizeHandle(selected, imagePoint, out handle);
    }

    private bool TryHitResizeHandle(Annotation annotation, PointD imagePoint, out ResizeHandle handle)
    {
        double radius = HandleHitRadiusDip / _zoom;
        foreach (ResizeHandle candidate in AnnotationResize.GetHandles(annotation))
        {
            if (AnnotationResize.TryGetHandlePosition(annotation, candidate, out PointD position) &&
                position.DistanceTo(imagePoint) <= radius)
            {
                handle = candidate;
                return true;
            }
        }

        handle = default;
        return false;
    }

    private static Cursor GetResizeCursor(ResizeHandle handle)
    {
        return handle switch
        {
            ResizeHandle.TopLeft or ResizeHandle.BottomRight => Cursors.SizeNWSE,
            ResizeHandle.TopRight or ResizeHandle.BottomLeft => Cursors.SizeNESW,
            _ => Cursors.SizeAll,
        };
    }

    private Annotation? HitTest(PointD imagePoint)
    {
        double tolerance = HitToleranceDip / _zoom;

        // Von oben nach unten prüfen: zuletzt gezeichnete Annotationen liegen oben.
        for (int i = _document.Annotations.Count - 1; i >= 0; i--)
        {
            Annotation annotation = _document.Annotations[i];
            if (annotation is ArrowAnnotation arrow)
            {
                double distance = ArrowGeometry.DistanceToSegment(imagePoint, arrow.Start, arrow.End);
                double arrowTolerance = Math.Max(tolerance, (arrow.StrokeThickness / 2) + (2 / _zoom));
                if (distance <= arrowTolerance)
                {
                    return annotation;
                }

                ArrowHead head = ArrowGeometry.ComputeHead(arrow.Start, arrow.End, arrow.StrokeThickness);
                if (IsPointInTriangle(imagePoint, head.Tip, head.Left, head.Right, 1.5 / _zoom))
                {
                    return annotation;
                }

                continue;
            }

            if (annotation is LineAnnotation line)
            {
                double distance = ArrowGeometry.DistanceToSegment(imagePoint, line.Start, line.End);
                double lineTolerance = Math.Max(tolerance, (line.StrokeThickness / 2) + (2 / _zoom));
                if (distance <= lineTolerance)
                {
                    return annotation;
                }

                continue;
            }

            RectD bounds = AnnotationRenderer.GetExactBounds(annotation);
            double extra = annotation is RectangleAnnotation rectangle
                ? rectangle.StrokeThickness / 2
                : 0;
            if (bounds.Inflate(tolerance + extra).Contains(imagePoint))
            {
                return annotation;
            }
        }

        return null;
    }

    private static bool IsPointInTriangle(PointD p, PointD a, PointD b, PointD c, double tolerance)
    {
        static double Cross(PointD o, PointD u, PointD v) =>
            ((u.X - o.X) * (v.Y - o.Y)) - ((u.Y - o.Y) * (v.X - o.X));

        double d1 = Cross(a, b, p);
        double d2 = Cross(b, c, p);
        double d3 = Cross(c, a, p);
        bool hasNegative = d1 < -tolerance || d2 < -tolerance || d3 < -tolerance;
        bool hasPositive = d1 > tolerance || d2 > tolerance || d3 > tolerance;
        return !(hasNegative && hasPositive);
    }

    private void DrawSelectionOutline(DrawingContext dc, RectD boundsInImagePixels)
    {
        Rect rect = new(
            (boundsInImagePixels.X * _zoom) - 3,
            (boundsInImagePixels.Y * _zoom) - 3,
            (boundsInImagePixels.Width * _zoom) + 6,
            (boundsInImagePixels.Height * _zoom) + 6);

        // Sehr kleine Rechtecke (z. B. ein einzelner Punkt) bleiben sichtbar.
        rect.Width = Math.Max(4, rect.Width);
        rect.Height = Math.Max(4, rect.Height);

        var outlineBrush = new SolidColorBrush(Color.FromRgb(125, 211, 252));
        outlineBrush.Freeze();
        var pen = new Pen(outlineBrush, 1.3)
        {
            DashStyle = new DashStyle([4, 3], 0),
        };
        pen.Freeze();

        dc.DrawRectangle(null, pen, rect);
    }

    private void DrawResizeHandles(DrawingContext dc, Annotation annotation)
    {
        IReadOnlyList<ResizeHandle> handles = AnnotationResize.GetHandles(annotation);
        if (handles.Count == 0)
        {
            return;
        }

        var fill = new SolidColorBrush(Color.FromRgb(241, 245, 249));
        fill.Freeze();
        var border = new SolidColorBrush(Color.FromRgb(47, 128, 237));
        border.Freeze();
        var pen = new Pen(border, 1.4);
        pen.Freeze();

        double half = HandleSizeDip / 2;
        foreach (ResizeHandle handle in handles)
        {
            if (!AnnotationResize.TryGetHandlePosition(annotation, handle, out PointD position))
            {
                continue;
            }

            double x = position.X * _zoom;
            double y = position.Y * _zoom;
            dc.DrawRectangle(fill, pen, new Rect(x - half, y - half, HandleSizeDip, HandleSizeDip));
        }
    }

    private bool TryGetDisplayedSelection(out Annotation selected)
    {
        if (_dragPreview is not null && _dragOriginal is not null && _dragPreview.Id == _dragOriginal.Id)
        {
            selected = _dragPreview;
            return true;
        }

        if (_selectedAnnotationId is Guid id)
        {
            Annotation? found = _document.Annotations.FirstOrDefault(a => a.Id == id);
            if (found is not null)
            {
                selected = found;
                return true;
            }
        }

        selected = null!;
        return false;
    }

    private void ResetPointerInteraction(bool releaseCapture)
    {
        _interaction = InteractionMode.None;
        _draftAnnotation = null;
        _dragOriginal = null;
        _dragPreview = null;
        _dragOriginalBounds = RectD.Empty;
        _resizeHandle = default;

        if (releaseCapture && IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
    }

    private void CancelPointerInteraction()
    {
        if (_interaction != InteractionMode.None)
        {
            ResetPointerInteraction(releaseCapture: true);
            InvalidateVisual();
        }
    }

    private void ApplySurfaceSize()
    {
        if (_screenshot is null)
        {
            Width = 0;
            Height = 0;
            return;
        }

        Width = Math.Max(1, _screenshot.PixelWidth * _zoom);
        Height = Math.Max(1, _screenshot.PixelHeight * _zoom);
    }

    private void ApplyBitmapScalingMode()
    {
        // Bei Vergrößerung bleiben Pixelkanten hart (wichtig für Screenshots);
        // beim Verkleinern wird hochwertig interpoliert.
        RenderOptions.SetBitmapScalingMode(
            this,
            _zoom >= 1.0 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
    }

    private PointD ToImage(Point viewPoint)
    {
        return new PointD(viewPoint.X / _zoom, viewPoint.Y / _zoom);
    }

    private PointD ClampToImage(PointD point)
    {
        if (_screenshot is null)
        {
            return point;
        }

        return new PointD(
            Math.Clamp(point.X, 0, _screenshot.PixelWidth),
            Math.Clamp(point.Y, 0, _screenshot.PixelHeight));
    }

    private void UpdateCursor()
    {
        UpdateCursor(_activeTool == EditorTool.Select ? Cursors.Arrow : Cursors.Cross);
    }

    private void UpdateCursor(Cursor cursor)
    {
        if (Cursor != cursor)
        {
            Cursor = cursor;
        }
    }

    private static double ClampZoom(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            return 1.0;
        }

        return Math.Clamp(zoom, MinZoom, MaxZoom);
    }

    private enum InteractionMode
    {
        None,
        Drawing,
        Moving,
        Resizing,
    }
}
