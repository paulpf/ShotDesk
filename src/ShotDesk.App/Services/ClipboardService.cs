using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ShotDesk.App.Services;

/// <summary>
/// Kopiert Bilder in die Windows-Zwischenablage. Die Zwischenablage kann kurzzeitig
/// von anderen Programmen gesperrt sein; deshalb wird der Vorgang mehrfach mit
/// steigender Wartezeit versucht.
/// </summary>
public static class ClipboardService
{
    private const int MaxAttempts = 5;

    public static void CopyImage(BitmapSource bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Clipboard.SetImage(bitmap);
                // Sorgt dafür, dass das Bild auch nach dem Beenden von ShotDesk verfügbar bleibt.
                Clipboard.Flush();
                return;
            }
            catch (ExternalException) when (attempt < MaxAttempts)
            {
                Thread.Sleep(60 * attempt);
            }
        }
    }
}
