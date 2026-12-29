using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ShotDesk.App.Services;

/// <summary>Bildoperationen rund um Laden, Zuschneiden und atomares Speichern als PNG.</summary>
public static class BitmapOperations
{
    /// <summary>
    /// Lädt das erste Bild einer Datei (PNG, JPEG, BMP, GIF, TIFF und weitere von WIC
    /// unterstützte Formate) und normalisiert es auf <see cref="PixelFormats.Pbgra32"/>.
    /// Die Datei wird vollständig in den Speicher gelesen und sofort wieder geschlossen,
    /// sodass sie danach nicht gesperrt bleibt.
    /// </summary>
    public static BitmapSource LoadImage(string filePath)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Es wurde kein Dateipfad angegeben.", nameof(filePath));
        }

        string fullPath = Path.GetFullPath(filePath);
        BitmapSource frame;
        using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                throw new InvalidDataException("Die Datei enthält kein Bild.");
            }

            frame = decoder.Frames[0];
        }

        if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0)
        {
            throw new InvalidDataException("Das Bild hat keine gültigen Abmessungen.");
        }

        BitmapSource normalized = frame.Format == PixelFormats.Pbgra32
            ? frame
            : new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, destinationPalette: null, alphaThreshold: 0);
        normalized.Freeze();
        return normalized;
    }

    /// <summary>Schneidet einen Bereich aus einem Bild aus und validiert die Grenzen.</summary>
    public static BitmapSource Crop(BitmapSource source, Int32Rect rect)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rect), "Der Zuschneidebereich muss eine positive Größe haben.");
        }

        if (rect.X < 0 || rect.Y < 0 ||
            (long)rect.X + rect.Width > source.PixelWidth ||
            (long)rect.Y + rect.Height > source.PixelHeight)
        {
            throw new ArgumentOutOfRangeException(nameof(rect), "Der Zuschneidebereich liegt außerhalb des Bildes.");
        }

        var cropped = new CroppedBitmap(source, rect);
        cropped.Freeze();
        return cropped;
    }

    /// <summary>
    /// Speichert das Bild als PNG. Es wird zuerst in eine temporäre Datei im Zielordner
    /// geschrieben und anschließend atomar verschoben, damit ein Fehler (z. B. voller
    /// Datenträger) keine beschädigte Zieldatei hinterlässt.
    /// </summary>
    public static void SavePng(BitmapSource bitmap, string filePath)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Es wurde kein Dateipfad angegeben.", nameof(filePath));
        }

        string fullPath = Path.GetFullPath(filePath);
        string? directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory))
        {
            throw new ArgumentException("Der Dateipfad enthält keinen gültigen Ordner.", nameof(filePath));
        }

        Directory.CreateDirectory(directory);
        string tempPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                encoder.Save(stream);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (IOException)
            {
                // Die ursprüngliche Ausnahme (falls vorhanden) darf nicht von der Bereinigung verdeckt werden.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
