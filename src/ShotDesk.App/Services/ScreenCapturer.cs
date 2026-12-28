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

    /// <summary>Nimmt den gesamten virtuellen Desktop mit der angegebenen BitBlt-Region auf.</summary>
    public static BitmapSource CaptureVirtualScreen()
    {
        return CaptureRegion(GetVirtualScreenBounds());
    }

    /// <summary>Nimmt einen rechteckigen Bildschirmausschnitt in physischen Pixeln auf.</summary>
    public static BitmapSource CaptureRegion(PixelRect region)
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
