using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotDesk.App.Rendering;
using ShotDesk.App.Services;
using ShotDesk.Core;

namespace ShotDesk.Verification;

/// <summary>
/// Integrationstests der WPF-nahen Dienste. Sie laufen auf einem STA-Thread und
/// benötigen eine interaktive Windows-Sitzung (für BitBlt und Zwischenablage).
/// </summary>
internal static class IntegrationTests
{
    private const int BackdropWidth = 640;
    private const int BackdropHeight = 400;

    public static void Renderer_ComposesAllAnnotationsPixelAccurately(string outputDirectory)
    {
        BitmapSource backdrop = CreateBackdrop(BackdropWidth, BackdropHeight);

        // Ohne Annotationen muss die Komposition pixelgleich mit der Vorlage sein.
        BitmapSource unchanged = AnnotationRenderer.Compose(backdrop, Array.Empty<Annotation>());
        Check.Equal(BackdropWidth, unchanged.PixelWidth, "Komposition muss die Bildbreite erhalten.");
        Check.Equal(BackdropHeight, unchanged.PixelHeight, "Komposition muss die Bildhöhe erhalten.");
        byte[] originalPixels = ReadPbgra32Pixels(backdrop);
        byte[] composedPixels = ReadPbgra32Pixels(unchanged);
        Check.True(originalPixels.AsSpan().SequenceEqual(composedPixels), "Leere Komposition muss pixelgleich mit dem Screenshot sein.");

        var arrow = new ArrowAnnotation(
            new PointD(60, 80),
            new PointD(300, 160),
            ArgbColor.FromRgb(0xE5, 0x39, 0x35),
            4);
        var rectangle = new RectangleAnnotation(
            new RectD(360, 80, 180, 120),
            ArgbColor.FromRgb(0x43, 0xA0, 0x47),
            4);
        var line = new LineAnnotation(
            new PointD(470, 270),
            new PointD(600, 350),
            ArgbColor.FromRgb(0x1E, 0x88, 0xE5),
            4);
        var ellipse = new EllipseAnnotation(
            new RectD(60, 220, 180, 60),
            ArgbColor.FromRgb(0x8E, 0x24, 0xAA),
            4);
        var number = new NumberAnnotation(
            new PointD(330, 300),
            1,
            ArgbColor.FromRgb(0xFD, 0xD8, 0x35),
            32);
        var text = new TextAnnotation(
            new PointD(60, 294),
            "Hallo ShotDesk",
            ArgbColor.White,
            32);

        Annotation[] annotations = [arrow, line, rectangle, ellipse, number, text];
        BitmapSource composed = AnnotationRenderer.Compose(backdrop, annotations);
        BitmapOperations.SavePng(composed, Path.Combine(outputDirectory, "komposition-annotiert.png"));
        byte[] pixels = ReadPbgra32Pixels(composed);

        // Pfeil: Mittelpunkt des Schafts muss rot sein.
        Rgba arrowPixel = GetPixelFromBuffer(pixels, BackdropWidth, 180, 120);
        Check.True(arrowPixel.R > 180 && arrowPixel.G < 120 && arrowPixel.B < 120,
            $"Pfeilschaft bei (180,120) muss rot sein, war aber {arrowPixel}.");

        // Linie: Mittelpunkt muss blau sein und runde Enden besitzen.
        Rgba linePixel = GetPixelFromBuffer(pixels, BackdropWidth, 535, 310);
        Check.True(linePixel.B > 170 && linePixel.R < 110,
            $"Linie bei (535,310) muss blau sein, war aber {linePixel}.");
        int changedLineCapPixels = CountDifferentPixels(originalPixels, pixels, BackdropWidth, 462, 264, 16, 16);
        Check.True(changedLineCapPixels > 20, $"Runde Linienkappe am Start muss sichtbar sein (geänderte Pixel: {changedLineCapPixels}).");

        // Rechteck: obere Kante (innerhalb der Rahmenstärke) muss grün sein.
        Rgba rectanglePixel = GetPixelFromBuffer(pixels, BackdropWidth, 450, 82);
        Check.True(rectanglePixel.G > 120 && rectanglePixel.G > rectanglePixel.R && rectanglePixel.G > rectanglePixel.B,
            $"Rechteckrahmen bei (450,82) muss grün sein, war aber {rectanglePixel}.");

        // Ellipse: obere Kante muss violett sein, die Mitte bleibt ungefüllt.
        Rgba ellipsePixel = GetPixelFromBuffer(pixels, BackdropWidth, 150, 222);
        Check.True(ellipsePixel.R > 100 && ellipsePixel.B > 120 && ellipsePixel.G < 90,
            $"Ellipsenrahmen bei (150,222) muss violett sein, war aber {ellipsePixel}.");
        int ellipseCenterIndex = ((250 * BackdropWidth) + 150) * 4;
        Check.True(
            originalPixels.AsSpan(ellipseCenterIndex, 4).SequenceEqual(pixels.AsSpan(ellipseCenterIndex, 4)),
            "Die Mitte der Ellipse darf nicht gefüllt werden.");

        // Nummer: gelbe Plakette mit dunkler Ziffer.
        Rgba numberPixel = GetPixelFromBuffer(pixels, BackdropWidth, 330, 282);
        Check.True(numberPixel.R > 230 && numberPixel.G > 190 && numberPixel.B < 130,
            $"Nummern-Plakette bei (330,282) muss gelb sein, war aber {numberPixel}.");
        int changedNumberPixels = CountDifferentPixels(originalPixels, pixels, BackdropWidth, 318, 288, 24, 24);
        Check.True(changedNumberPixels > 12, $"Die Ziffer im Kreis muss sichtbar sein (geänderte Pixel: {changedNumberPixels}).");

        // Text: Im erwarteten Bereich müssen viele Pixel gegenüber der Vorlage verändert sein.
        int changedTextPixels = CountDifferentPixels(originalPixels, pixels, BackdropWidth, 50, 286, 460, 78);
        Check.True(changedTextPixels > 200, $"Textbereich muss sichtbar verändert sein (geänderte Pixel: {changedTextPixels}).");

        bool hasNearWhitePixel = false;
        for (int y = 286; y < 364; y++)
        {
            for (int x = 50; x < 560; x++)
            {
                Rgba pixel = GetPixelFromBuffer(pixels, BackdropWidth, x, y);
                if (pixel.R > 225 && pixel.G > 225 && pixel.B > 225)
                {
                    hasNearWhitePixel = true;
                    break;
                }
            }

            if (hasNearWhitePixel)
            {
                break;
            }
        }

        Check.True(hasNearWhitePixel, "Der weiße Text muss helle Pixel im Textbereich erzeugen.");

        RectD textBounds = AnnotationRenderer.GetExactBounds(text);
        Check.True(textBounds.Width > 120, $"Exakte Textbreite muss gemessen werden (war {textBounds.Width:F1}).");
        Check.True(textBounds.Height > 30, $"Exakte Texthöhe muss gemessen werden (war {textBounds.Height:F1}).");
        Check.True(AnnotationRenderer.GetExactBounds(arrow).Contains(new PointD(180, 120)), "Pfeilbegrenzung muss den Schaft einschließen.");
        Check.Equal(rectangle.Rect, AnnotationRenderer.GetExactBounds(rectangle), "Rechteckbegrenzung muss den Modellgrenzen entsprechen.");
        Check.Equal(line.VisualBounds, AnnotationRenderer.GetExactBounds(line), "Linienbegrenzung muss den Modellgrenzen entsprechen.");
        Check.Equal(ellipse.Rect, AnnotationRenderer.GetExactBounds(ellipse), "Ellipsenbegrenzung muss den Modellgrenzen entsprechen.");
        Check.Equal(number.VisualBounds, AnnotationRenderer.GetExactBounds(number), "Nummernbegrenzung muss der Plakettenbegrenzung entsprechen.");
    }

    public static void BitmapOperations_CropsAndSavesAtomicPng(string outputDirectory)
    {
        BitmapSource source = CreateBackdrop(320, 200);
        byte[] sourcePixels = ReadPbgra32Pixels(source);

        var cropRect = new Int32Rect(20, 30, 120, 80);
        BitmapSource cropped = BitmapOperations.Crop(source, cropRect);
        Check.Equal(120, cropped.PixelWidth, "Zuschneiden muss die Breite übernehmen.");
        Check.Equal(80, cropped.PixelHeight, "Zuschneiden muss die Höhe übernehmen.");

        byte[] croppedPixels = ReadPbgra32Pixels(cropped);
        for (int y = 0; y < cropRect.Height; y++)
        {
            for (int x = 0; x < cropRect.Width; x++)
            {
                int sourceIndex = (((y + cropRect.Y) * 320) + (x + cropRect.X)) * 4;
                int cropIndex = ((y * cropRect.Width) + x) * 4;
                for (int channel = 0; channel < 4; channel++)
                {
                    if (sourcePixels[sourceIndex + channel] != croppedPixels[cropIndex + channel])
                    {
                        throw new VerificationException($"Zugeschnittener Pixel ({x},{y}) weicht von der Quelle ab.");
                    }
                }
            }
        }

        Check.Throws<ArgumentOutOfRangeException>(() => BitmapOperations.Crop(source, new Int32Rect(0, 0, 0, 10)), "Breite 0 muss abgelehnt werden.");
        Check.Throws<ArgumentOutOfRangeException>(() => BitmapOperations.Crop(source, new Int32Rect(-1, 0, 10, 10)), "Negative Koordinate muss abgelehnt werden.");
        Check.Throws<ArgumentOutOfRangeException>(() => BitmapOperations.Crop(source, new Int32Rect(300, 0, 21, 10)), "Über den rechten Rand hinaus muss abgelehnt werden.");

        string savePath = Path.Combine(outputDirectory, "png-roundtrip.png");
        BitmapSource annotated = AnnotationRenderer.Compose(source, new Annotation[]
        {
            new ArrowAnnotation(new PointD(20, 20), new PointD(200, 120), ArgbColor.FromRgb(229, 57, 53), 4),
        });
        BitmapOperations.SavePng(annotated, savePath);

        byte[] header = File.ReadAllBytes(savePath).Take(8).ToArray();
        Check.True(header.SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }), "Gespeicherte Datei muss die PNG-Signatur besitzen.");

        BitmapSource loaded = LoadBitmap(savePath);
        Check.Equal(320, loaded.PixelWidth, "Gespeichertes PNG muss die Breite erhalten.");
        Check.Equal(200, loaded.PixelHeight, "Gespeichertes PNG muss die Höhe erhalten.");
        Check.True(ReadPbgra32Pixels(annotated).AsSpan().SequenceEqual(ReadPbgra32Pixels(loaded)), "PNG-Roundtrip muss die Pixel exakt erhalten.");

        // Vorhandene Datei überschreiben und dabei eine andere Größe verwenden.
        BitmapOperations.SavePng(cropped, savePath);
        BitmapSource overwritten = LoadBitmap(savePath);
        Check.Equal(120, overwritten.PixelWidth, "Überschreiben muss die neue Breite liefern.");
        Check.Equal(80, overwritten.PixelHeight, "Überschreiben muss die neue Höhe liefern.");
        Check.True(ReadPbgra32Pixels(cropped).AsSpan().SequenceEqual(ReadPbgra32Pixels(overwritten)), "Überschriebenes PNG muss die neuen Pixel enthalten.");

        bool tempFileLeft = Directory.EnumerateFiles(outputDirectory).Any(path => path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
        Check.False(tempFileLeft, "Nach dem Speichern dürfen keine temporären Dateien zurückbleiben.");
    }

    public static void BitmapOperations_LoadsCommonImageFormats(string outputDirectory)
    {
        BitmapSource source = CreateBackdrop(160, 100);

        // PNG: exakter Pixel-Roundtrip und kanonisches Pbgra32.
        string pngPath = Path.Combine(outputDirectory, "laden-test.png");
        BitmapOperations.SavePng(source, pngPath);
        BitmapSource loadedPng = BitmapOperations.LoadImage(pngPath);
        Check.Equal(PixelFormats.Pbgra32, loadedPng.Format, "Geladenes PNG muss als Pbgra32 vorliegen.");
        Check.True(loadedPng.IsFrozen, "Geladenes Bild muss eingefroren sein.");
        Check.Equal(160, loadedPng.PixelWidth, "Geladenes PNG muss die Breite erhalten.");
        Check.Equal(100, loadedPng.PixelHeight, "Geladenes PNG muss die Höhe erhalten.");
        Check.True(ReadPbgra32Pixels(source).AsSpan().SequenceEqual(ReadPbgra32Pixels(loadedPng)),
            "Geladenes PNG muss pixelgleich mit der Quelle sein.");
        File.Delete(pngPath);

        // JPEG: WIC-Decoder, deckende Ausgabe, plausible Maße.
        string jpegPath = Path.Combine(outputDirectory, "laden-test.jpg");
        var jpegEncoder = new JpegBitmapEncoder { QualityLevel = 95 };
        jpegEncoder.Frames.Add(BitmapFrame.Create(source));
        using (FileStream stream = File.Create(jpegPath))
        {
            jpegEncoder.Save(stream);
        }

        BitmapSource loadedJpeg = BitmapOperations.LoadImage(jpegPath);
        Check.Equal(PixelFormats.Pbgra32, loadedJpeg.Format, "Geladenes JPEG muss auf Pbgra32 normalisiert werden.");
        Check.True(loadedJpeg.IsFrozen, "Geladenes JPEG muss eingefroren sein.");
        Check.Equal(160, loadedJpeg.PixelWidth, "Geladenes JPEG muss die Breite erhalten.");
        Check.Equal(100, loadedJpeg.PixelHeight, "Geladenes JPEG muss die Höhe erhalten.");
        Rgba jpegPixel = GetPixel(loadedJpeg, 80, 50);
        Check.Equal((byte)255, jpegPixel.A, "Geladenes JPEG muss deckend sein.");
        File.Delete(jpegPath);

        // Datei bleibt nach dem Laden nicht gesperrt.
        string lockedCheckPath = Path.Combine(outputDirectory, "laden-freigabe.png");
        BitmapOperations.SavePng(source, lockedCheckPath);
        _ = BitmapOperations.LoadImage(lockedCheckPath);
        File.Delete(lockedCheckPath);

        Check.Throws<FileNotFoundException>(() => BitmapOperations.LoadImage(Path.Combine(outputDirectory, "gibt-es-nicht.png")),
            "Fehlende Datei muss eine FileNotFoundException liefern.");

        string corruptPath = Path.Combine(outputDirectory, "laden-kaputt.png");
        File.WriteAllText(corruptPath, "Das ist kein Bild.");
        Check.Throws<Exception>(() => BitmapOperations.LoadImage(corruptPath),
            "Beschädigte Bilddatei muss eine Ausnahme liefern.");
        File.Delete(corruptPath);

        Check.Throws<ArgumentException>(() => BitmapOperations.LoadImage("   "),
            "Leerer Dateipfad muss abgelehnt werden.");
    }

    public static void ScreenCapturer_CapturesRealDesktop(string outputDirectory)
    {
        if (DesktopSession.IsCurrentSessionDisconnected(out string sessionState))
        {
            throw new SkipException(
                $"Die aktuelle Windows-Sitzung ist „{sessionState}“ und besitzt keinen aktiven Eingabe-Desktop. " +
                "GDI-BitBlt kann dort keine Bildschirmpixel liefern. Dieser Test muss in einer aktiven lokalen oder " +
                "verbundenen RDP-Sitzung ausgeführt werden.");
        }

        PixelRect bounds = ScreenCapturer.GetVirtualScreenBounds();
        Check.True(bounds.Width > 0 && bounds.Height > 0, "Virtueller Desktop muss eine positive Größe haben.");

        BitmapSource desktop = ScreenCapturer.CaptureVirtualScreen();
        Check.Equal(bounds.Width, desktop.PixelWidth, "Aufnahme muss die Breite des virtuellen Desktops haben.");
        Check.Equal(bounds.Height, desktop.PixelHeight, "Aufnahme muss die Höhe des virtuellen Desktops haben.");
        Check.Equal(PixelFormats.Pbgra32, desktop.Format, "GDI-Aufnahme muss als Pbgra32 vorliegen.");

        byte[] pixels = ReadPbgra32Pixels(desktop);
        var sampledColors = new HashSet<int>();
        int nonBlackSamples = 0;
        int totalSamples = 0;
        for (int y = 0; y < desktop.PixelHeight; y += 16)
        {
            for (int x = 0; x < desktop.PixelWidth; x += 16)
            {
                Rgba pixel = GetPixelFromBuffer(pixels, desktop.PixelWidth, x, y);
                sampledColors.Add((pixel.R << 16) | (pixel.G << 8) | pixel.B);
                if (pixel.R != 0 || pixel.G != 0 || pixel.B != 0)
                {
                    nonBlackSamples++;
                }

                totalSamples++;
            }
        }

        string rawPath = Path.Combine(outputDirectory, "desktop-aufnahme.png");
        BitmapOperations.SavePng(desktop, rawPath);

        Console.WriteLine(
            $"           Desktop: {bounds.Width}×{bounds.Height} px bei ({bounds.X},{bounds.Y}), " +
            $"{sampledColors.Count} verschiedene Farben in {totalSamples} Stichproben, " +
            $"{nonBlackSamples} nicht-schwarze Stichproben.");
        Check.True(totalSamples > 0, "Es müssen Pixelproben möglich sein.");
    }

    public static void ScreenCapturer_RejectsEmptyRegion()
    {
        Check.Throws<ArgumentOutOfRangeException>(
            () => ScreenCapturer.CaptureRegion(PixelRect.Empty),
            "Leerer Aufnahmebereich muss abgelehnt werden.");
    }

    public static void ScreenCapturer_NormalizesGdiCaptureToOpaquePbgra32()
    {
        // GDI-Bitmaps kommen über WPF als Bgra32 mit Alpha 0 und korrekten Farbwerten an
        // (per GDI-Probe verifiziert). Die Normalisierung darf die Farben nicht verändern
        // und muss Alpha auf 255 setzen.
        byte[] gdiPixels =
        [
            0xE5, 0x88, 0x1E, 0x00, // B, G, R, A=0  -> RGB(30,136,229)
            0x10, 0x20, 0x30, 0x00, // B, G, R, A=0  -> RGB(48,32,16)
        ];
        BitmapSource gdiLike = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, palette: null, gdiPixels, 8);
        BitmapSource opaque = ScreenCapturer.ToOpaquePbgra32(gdiLike);
        Check.Equal(PixelFormats.Pbgra32, opaque.Format, "Normalisierte Aufnahme muss Pbgra32 sein.");
        Check.Equal(2, opaque.PixelWidth, "Breite muss erhalten bleiben.");
        Check.Equal(1, opaque.PixelHeight, "Höhe muss erhalten bleiben.");
        byte[] normalized = ReadPbgra32Pixels(opaque);
        Check.True(normalized.AsSpan().SequenceEqual(new byte[]
        {
            0xE5, 0x88, 0x1E, 0xFF,
            0x10, 0x20, 0x30, 0xFF,
        }), $"Farben müssen unverändert und Alpha 255 sein, war: {BitConverter.ToString(normalized)}.");

        // Auch Bgr32-Quellen (ohne Alphakanal) müssen deckend werden.
        byte[] bgrPixels = [0x01, 0x02, 0x03, 0x00];
        BitmapSource bgr = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, palette: null, bgrPixels, 4);
        byte[] normalizedBgr = ReadPbgra32Pixels(ScreenCapturer.ToOpaquePbgra32(bgr));
        Check.True(normalizedBgr.AsSpan().SequenceEqual(new byte[] { 0x01, 0x02, 0x03, 0xFF }),
            $"Bgr32-Quelle muss deckend erhalten bleiben, war: {BitConverter.ToString(normalizedBgr)}.");
    }

    public static void ScreenCapturer_DrawsCursorIconIntoBitmap()
    {
        IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
        {
            throw new SkipException("In dieser Sitzung ist kein Bildschirm-Gerätekontext verfügbar.");
        }

        const int size = 96;
        const uint whiteness = 0x00FF0062;
        const int hotX = 32;
        const int hotY = 32;
        IntPtr memoryDc = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;
        try
        {
            memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
            Check.True(memoryDc != IntPtr.Zero, "Ein Speicher-Gerätekontext muss erstellt werden können.");
            bitmap = NativeMethods.CreateCompatibleBitmap(screenDc, size, size);
            Check.True(bitmap != IntPtr.Zero, "Eine Zeichenfläche muss erstellt werden können.");
            previous = NativeMethods.SelectObject(memoryDc, bitmap);
            Check.True(previous != IntPtr.Zero, "Die Zeichenfläche muss ausgewählt werden können.");
            Check.True(PatBlt(memoryDc, 0, 0, size, size, whiteness), "Die Zeichenfläche muss weiß gefüllt werden können.");

            IntPtr cursor = NativeMethods.LoadCursor(IntPtr.Zero, new IntPtr(NativeMethods.IdcArrow));
            Check.True(cursor != IntPtr.Zero, "Der Standard-Pfeilcursor muss geladen werden können.");

            Check.False(ScreenCapturer.DrawCursorIcon(memoryDc, hotX, hotY, IntPtr.Zero),
                "Ohne Cursor-Handle darf nichts gezeichnet werden.");
            Check.False(ScreenCapturer.DrawCursorIcon(IntPtr.Zero, hotX, hotY, cursor),
                "Ohne Zeichenfläche darf nichts gezeichnet werden.");
            Check.True(ScreenCapturer.DrawCursorIcon(memoryDc, hotX, hotY, cursor),
                "Der Cursor muss in die Zeichenfläche gezeichnet werden können.");

            BitmapSource raw = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            BitmapSource opaque = new FormatConvertedBitmap(raw, PixelFormats.Bgr32, null, 0);
            byte[] pixels = ReadPbgra32Pixels(opaque);

            // Der Standardpfeil besitzt dunkle Umrisse; rund um den Hotspot muss die weiße
            // Fläche sichtbar verändert worden sein.
            int changed = 0;
            for (int y = hotY - 8; y < hotY + 32; y++)
            {
                for (int x = hotX - 8; x < hotX + 32; x++)
                {
                    Rgba pixel = GetPixelFromBuffer(pixels, size, x, y);
                    // Auch weich gezeichnete Kanten und Schatten zählen als Veränderung gegenüber Weiß.
                    if (pixel.R < 240 || pixel.G < 240 || pixel.B < 240)
                    {
                        changed++;
                    }
                }
            }

            Check.True(changed > 60, $"Der gezeichnete Mauszeiger muss dunkle Pixel erzeugen (gefunden: {changed}).");

            Rgba corner = GetPixelFromBuffer(pixels, size, 4, 4);
            Check.True(corner.R == 255 && corner.G == 255 && corner.B == 255,
                $"Bereiche außerhalb des Cursors müssen unverändert weiß bleiben, waren {corner}.");
        }
        finally
        {
            if (memoryDc != IntPtr.Zero && previous != IntPtr.Zero)
            {
                _ = NativeMethods.SelectObject(memoryDc, previous);
            }

            if (bitmap != IntPtr.Zero)
            {
                _ = NativeMethods.DeleteObject(bitmap);
            }

            if (memoryDc != IntPtr.Zero)
            {
                _ = NativeMethods.DeleteDC(memoryDc);
            }

            _ = NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PatBlt(IntPtr hDc, int x, int y, int width, int height, uint rasterOperation);

    public static void ClipboardService_CopiesComposedImage(string outputDirectory)
    {
        BitmapSource backdrop = CreateBackdrop(BackdropWidth, BackdropHeight);
        var arrow = new ArrowAnnotation(
            new PointD(60, 80),
            new PointD(300, 160),
            ArgbColor.FromRgb(0xE5, 0x39, 0x35),
            4);
        var rectangle = new RectangleAnnotation(
            new RectD(360, 80, 180, 120),
            ArgbColor.FromRgb(0x43, 0xA0, 0x47),
            4);
        var text = new TextAnnotation(new PointD(60, 294), "Clipboard", ArgbColor.White, 32);
        BitmapSource composed = AnnotationRenderer.Compose(backdrop, new Annotation[] { arrow, rectangle, text });

        ClipboardService.CopyImage(composed);

        Check.True(Clipboard.ContainsImage(), "Nach dem Kopieren muss die Zwischenablage ein Bild enthalten.");
        BitmapSource? pasted = Clipboard.GetImage();
        Check.True(pasted is not null, "Das Bild muss aus der Zwischenablage gelesen werden können.");
        Check.Equal(BackdropWidth, pasted!.PixelWidth, "Zwischenablagebild muss die Breite behalten.");
        Check.Equal(BackdropHeight, pasted.PixelHeight, "Zwischenablagebild muss die Höhe behalten.");

        Rgba arrowPixel = GetPixel(pasted, 180, 120);
        Check.True(arrowPixel.R > 180 && arrowPixel.G < 120 && arrowPixel.B < 120,
            $"Pfeil im Zwischenablagebild muss rot sein, war aber {arrowPixel}.");
        Rgba rectanglePixel = GetPixel(pasted, 450, 82);
        Check.True(rectanglePixel.G > 120 && rectanglePixel.G > rectanglePixel.R && rectanglePixel.G > rectanglePixel.B,
            $"Rechteck im Zwischenablagebild muss grün sein, war aber {rectanglePixel}.");

        byte[] backdropPixels = ReadPbgra32Pixels(backdrop);
        byte[] pastedPixels = ReadPbgra32Pixels(pasted);
        int changedTextPixels = CountDifferentPixels(backdropPixels, pastedPixels, BackdropWidth, 50, 286, 460, 78);
        Check.True(changedTextPixels > 120, $"Text im Zwischenablagebild muss sichtbar sein (geänderte Pixel: {changedTextPixels}).");

        BitmapOperations.SavePng(pasted, Path.Combine(outputDirectory, "zwischenablage-ergebnis.png"));
    }

    /// <summary>
    /// Erzeugt einen deterministischen, dunklen Testhintergrund direkt im Pixelpuffer.
    /// Bewusst ohne RenderTargetBitmap, damit der Test nicht von der WPF-Rendering-Pipeline
    /// oder einem aktiven Desktop abhängt.
    /// </summary>
    internal static BitmapSource CreateBackdrop(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        double panelLeft = width * 0.08;
        double panelRight = width * 0.92;
        double panelTop = height * 0.12;
        double panelBottom = height * 0.88;
        const double panelAlpha = 60 / 255.0;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double gradient = ((x / (double)Math.Max(1, width - 1)) + (y / (double)Math.Max(1, height - 1))) / 2.0;
                double r = 17 + ((43 - 17) * gradient);
                double g = 29 + ((62 - 29) * gradient);
                double b = 43 + ((86 - 43) * gradient);

                if (x >= panelLeft && x <= panelRight && y >= panelTop && y <= panelBottom)
                {
                    r = (r * (1 - panelAlpha)) + (148 * panelAlpha);
                    g = (g * (1 - panelAlpha)) + (163 * panelAlpha);
                    b = (b * (1 - panelAlpha)) + (184 * panelAlpha);
                }

                // Ein paar helle Linien simulieren UI-Inhalte und erzeugen Varianz.
                for (int i = 0; i < 5; i++)
                {
                    double lineY = (height * 0.22) + (i * height * 0.11);
                    double lineEndX = width * (0.42 + (i * 0.07));
                    if (y >= lineY && y < lineY + 2 && x >= width * 0.14 && x <= lineEndX)
                    {
                        const double lineAlpha = 90 / 255.0;
                        r = (r * (1 - lineAlpha)) + (203 * lineAlpha);
                        g = (g * (1 - lineAlpha)) + (213 * lineAlpha);
                        b = (b * (1 - lineAlpha)) + (225 * lineAlpha);
                    }
                }

                int index = ((y * width) + x) * 4;
                pixels[index] = (byte)Math.Round(b);
                pixels[index + 1] = (byte)Math.Round(g);
                pixels[index + 2] = (byte)Math.Round(r);
                pixels[index + 3] = 255;
            }
        }

        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, palette: null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    internal static BitmapSource LoadBitmap(string path)
    {
        using FileStream stream = File.OpenRead(path);
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapFrame frame = decoder.Frames[0];
        frame.Freeze();
        return frame;
    }

    internal static byte[] ReadPbgra32Pixels(BitmapSource source)
    {
        BitmapSource pbgra = source.Format == PixelFormats.Pbgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        int stride = pbgra.PixelWidth * 4;
        var pixels = new byte[stride * pbgra.PixelHeight];
        pbgra.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    internal static Rgba GetPixel(BitmapSource source, int x, int y)
    {
        return GetPixelFromBuffer(ReadPbgra32Pixels(source), source.PixelWidth, x, y);
    }

    private static Rgba GetPixelFromBuffer(byte[] pixels, int width, int x, int y)
    {
        int index = ((y * width) + x) * 4;
        // Pbgra32 liegt als B, G, R, A im Speicher.
        return new Rgba(pixels[index + 2], pixels[index + 1], pixels[index], pixels[index + 3]);
    }

    private static int CountDifferentPixels(byte[] first, byte[] second, int width, int x0, int y0, int regionWidth, int regionHeight)
    {
        int changed = 0;
        for (int y = y0; y < y0 + regionHeight; y++)
        {
            for (int x = x0; x < x0 + regionWidth; x++)
            {
                int index = ((y * width) + x) * 4;
                if (first[index] != second[index] ||
                    first[index + 1] != second[index + 1] ||
                    first[index + 2] != second[index + 2])
                {
                    changed++;
                }
            }
        }

        return changed;
    }

    internal readonly record struct Rgba(byte R, byte G, byte B, byte A)
    {
        public override string ToString() => $"RGBA({R},{G},{B},{A})";
    }
}
