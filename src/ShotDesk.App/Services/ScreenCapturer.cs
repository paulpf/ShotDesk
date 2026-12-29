using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotDesk.Core;

namespace ShotDesk.App.Services;

/// <summary>
/// Nimmt den gesamten virtuellen Desktop (alle Monitore) per GDI-BitBlt auf.
/// Der Rückgabewert ist ein eingefrorenes <see cref="BitmapSource"/>, das gefahrlos
/// zwischen UI-Thread und Hintergrundthread verwendet werden kann.
/// </summary>
public static class ScreenCapturer
{
    /// <summary>Physische Begrenzung aller Monitore in Bildschirmkoordinaten.</summary>
    public static PixelRect GetVirtualScreenBounds()
    {
        int x = NativeMethods.GetSystemMetrics(NativeMethods.SmXVirtualScreen);
        int y = NativeMethods.GetSystemMetrics(NativeMethods.SmYVirtualScreen);
        int width = NativeMethods.GetSystemMetrics(NativeMethods.SmCxVirtualScreen);
        int height = NativeMethods.GetSystemMetrics(NativeMethods.SmCyVirtualScreen);
        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("Die Bildschirmabmessungen konnten nicht ermittelt werden.");
        }

        return new PixelRect(x, y, width, height);
    }

    /// <summary>
    /// Nimmt den gesamten virtuellen Desktop auf. Mit <paramref name="includeCursor"/> wird
    /// der sichtbare Mauszeiger an seiner aktuellen Position mit ins Bild gezeichnet.
    /// </summary>
    public static BitmapSource CaptureVirtualScreen(bool includeCursor = false)
    {
        return CaptureRegion(GetVirtualScreenBounds(), includeCursor);
    }

    /// <summary>
    /// Nimmt einen rechteckigen Bildschirmausschnitt in physischen Pixeln auf. Der optionale
    /// Mauszeiger wird nur gezeichnet, wenn seine Position im Ausschnitt liegt.
    /// </summary>
    public static BitmapSource CaptureRegion(PixelRect region, bool includeCursor = false)
    {
        if (region.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(region), "Der Aufnahmebereich ist leer.");
        }

        IntPtr screenDc = IntPtr.Zero;
        IntPtr memoryDc = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previousObject = IntPtr.Zero;

        try
        {
            screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Der Bildschirm konnte nicht gelesen werden.");
            }

            memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
            if (memoryDc == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Ein Aufnahmekontext konnte nicht erstellt werden.");
            }

            bitmap = NativeMethods.CreateCompatibleBitmap(screenDc, region.Width, region.Height);
            if (bitmap == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Die Aufnahmefläche konnte nicht erstellt werden.");
            }

            previousObject = NativeMethods.SelectObject(memoryDc, bitmap);
            if (previousObject == IntPtr.Zero || previousObject == new IntPtr(-1))
            {
                previousObject = IntPtr.Zero;
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Die Aufnahmefläche konnte nicht ausgewählt werden.");
            }

            // CAPTUREBLT nimmt auch geschichtete Fenster (z. B. Schatten) mit auf.
            uint rasterOperation = NativeMethods.Srccopy | NativeMethods.CaptureBlt;
            bool copied = NativeMethods.BitBlt(
                memoryDc,
                0,
                0,
                region.Width,
                region.Height,
                screenDc,
                region.X,
                region.Y,
                rasterOperation);
            if (!copied)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Der Bildschirminhalt konnte nicht kopiert werden.");
            }

            if (includeCursor)
            {
                // Der Mauszeiger wird direkt in die Aufnahmefläche gezeichnet, bevor sie in
                // eine BitmapSource umgewandelt wird. Ein Fehler darf die Aufnahme nicht abbrechen.
                _ = TryDrawCursor(memoryDc, region);
            }

            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            // CreateBitmapSourceFromHBitmap kopiert die Pixel; das Quell-Handle bleibt in unserer Verantwortung.
            // Das Ergebnis wird anschließend in ein garantiert undurchsichtiges Pbgra32-Bild überführt:
            // GDI-Bitmaps kennen keinen Alphakanal, und je nach Windows-Version liefert WPF hier
            // Bgr32, Bgra32 mit Alpha 0 oder Pbgra32. Ein Bildschirmfoto ist immer vollständig deckend.
            return ToOpaquePbgra32(source);
        }
        catch (Win32Exception)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidOperationException("Der Screenshot konnte nicht erstellt werden.", ex);
        }
        finally
        {
            if (memoryDc != IntPtr.Zero && previousObject != IntPtr.Zero)
            {
                _ = NativeMethods.SelectObject(memoryDc, previousObject);
            }

            if (bitmap != IntPtr.Zero)
            {
                _ = NativeMethods.DeleteObject(bitmap);
            }

            if (memoryDc != IntPtr.Zero)
            {
                _ = NativeMethods.DeleteDC(memoryDc);
            }

            if (screenDc != IntPtr.Zero)
            {
                _ = NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    /// <summary>
    /// Liest den aktuell sichtbaren Mauszeiger aus und zeichnet ihn an seiner Position
    /// relativ zum Aufnahmebereich in die angegebene Zeichenfläche. Gibt <c>false</c>
    /// zurück, wenn kein Mauszeiger sichtbar ist oder das Zeichnen fehlschlägt.
    /// </summary>
    internal static bool TryDrawCursor(IntPtr targetDc, PixelRect region)
    {
        var info = new NativeMethods.CursorInfo
        {
            Size = Marshal.SizeOf<NativeMethods.CursorInfo>(),
        };

        if (!NativeMethods.GetCursorInfo(ref info) ||
            (info.Flags & NativeMethods.CursorShowing) == 0 ||
            (info.Flags & NativeMethods.CursorSuppressed) != 0 ||
            info.Cursor == IntPtr.Zero)
        {
            return false;
        }

        int x = info.Position.X - region.X;
        int y = info.Position.Y - region.Y;

        // Liegt der Zeiger weit außerhalb des Ausschnitts, ist Zeichnen unnötig; GDI würde
        // den Cursor ohnehin vollständig abschneiden.
        const int maxCursorExtent = 256;
        if (x < -maxCursorExtent || y < -maxCursorExtent ||
            x > region.Width + maxCursorExtent || y > region.Height + maxCursorExtent)
        {
            return false;
        }

        return DrawCursorIcon(targetDc, x, y, info.Cursor);
    }

    /// <summary>
    /// Zeichnet ein Cursor-Handle mit Hotspot bei (<paramref name="x"/>, <paramref name="y"/>)
    /// in die Zeichenfläche. Die Größe wird aus den Cursor-Bitmaps bestimmt, damit der Zeiger
    /// auch auf Monitoren mit abweichender DPI-Skalierung korrekt dargestellt wird.
    /// </summary>
    internal static bool DrawCursorIcon(IntPtr targetDc, int x, int y, IntPtr cursorHandle)
    {
        if (targetDc == IntPtr.Zero || cursorHandle == IntPtr.Zero)
        {
            return false;
        }

        int width = 0;
        int height = 0;
        if (NativeMethods.GetIconInfo(cursorHandle, out NativeMethods.IconInfo iconInfo))
        {
            try
            {
                bool hasColorBitmap = iconInfo.ColorBitmap != IntPtr.Zero;
                IntPtr bitmap = hasColorBitmap ? iconInfo.ColorBitmap : iconInfo.MaskBitmap;
                if (bitmap != IntPtr.Zero &&
                    NativeMethods.GetObjectBitmap(bitmap, Marshal.SizeOf<NativeMethods.Bitmap>(), out NativeMethods.Bitmap bitmapInfo) != 0)
                {
                    width = Math.Abs(bitmapInfo.Width);
                    // Monochrome Cursor speichern AND- und XOR-Maske untereinander in einer Bitmap.
                    height = hasColorBitmap ? Math.Abs(bitmapInfo.Height) : Math.Abs(bitmapInfo.Height) / 2;
                }
            }
            finally
            {
                if (iconInfo.MaskBitmap != IntPtr.Zero)
                {
                    _ = NativeMethods.DeleteObject(iconInfo.MaskBitmap);
                }

                if (iconInfo.ColorBitmap != IntPtr.Zero)
                {
                    _ = NativeMethods.DeleteObject(iconInfo.ColorBitmap);
                }
            }
        }

        return NativeMethods.DrawIconEx(
            targetDc,
            x,
            y,
            cursorHandle,
            width,
            height,
            0,
            IntPtr.Zero,
            NativeMethods.DiNormal);
    }

    /// <summary>
    /// Konvertiert ein Bild in ein eingefrorenes Pbgra32-Bitmap mit voller Deckkraft.
    /// </summary>
    /// <remarks>
    /// GDI-Bitmaps liefern über <see cref="Imaging.CreateBitmapSourceFromHBitmap"/> in der Regel
    /// <see cref="PixelFormats.Bgra32"/> mit korrekten Farbwerten, aber Alpha 0 (der Alphakanal
    /// einer GDI-Bitmap ist undefiniert). Eine Umwandlung in Pbgra32 würde diese Farben daher
    /// mit Alpha 0 multiplizieren und dunkel werden lassen. Stattdessen werden die Farbkanäle
    /// direkt übernommen und Alpha auf 255 gesetzt; bei Alpha 255 sind Bgra32 und Pbgra32
    /// rechnerisch identisch.
    /// </remarks>
    internal static BitmapSource ToOpaquePbgra32(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        PixelFormat format = source.Format;
        BitmapSource straight = format == PixelFormats.Bgra32 || format == PixelFormats.Bgr32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, destinationPalette: null, alphaThreshold: 0);

        int width = straight.PixelWidth;
        int height = straight.PixelHeight;
        int stride = checked(width * 4);
        var pixels = new byte[checked(stride * height)];
        straight.CopyPixels(pixels, stride, 0);

        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
        }

        BitmapSource opaque = BitmapSource.Create(
            width,
            height,
            96,
            96,
            PixelFormats.Pbgra32,
            palette: null,
            pixels,
            stride);
        opaque.Freeze();
        return opaque;
    }
}
