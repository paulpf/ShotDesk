using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ShotDesk.App.Services;

/// <summary>Bildoperationen rund um Zuschneiden und atomares Speichern als PNG.</summary>
public static class BitmapOperations
{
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
