using System.Runtime.InteropServices;
using System.Text;
using ShotDesk.Core;

namespace ShotDesk.App.Services;

/// <summary>
/// Ein sichtbares, nicht minimiertes Top-Level-Fenster eines fremden Prozesses.
/// <see cref="Bounds"/> liegt in physischen Bildschirmkoordinaten und ist bereits
/// auf den virtuellen Desktop zugeschnitten.
/// </summary>
public sealed record CapturableWindow(IntPtr Handle, PixelRect Bounds, string Title, string ClassName);

/// <summary>
/// Ermittelt die für die Fensteraufnahme wählbaren Top-Level-Fenster. Die Liste ist
/// in der Z-Reihenfolge von oben nach unten sortiert, sodass bei überlappenden
/// Fenstern das sichtbar oberste gewinnt.
/// </summary>
public static class WindowCaptureService
{
    private const int MaxClassNameLength = 256;
    private const int MaxTitleLength = 512;

    /// <summary>
    /// Fensterklassen der Windows-Shell (Desktop, Taskleiste, Task-Ansicht, Startmenü,
    /// Infobereich), die keine sinnvollen Aufnahmeziele sind.
    /// </summary>
    private static readonly HashSet<string> ShellClassNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "MultitaskingViewFrame",
        "ForegroundStaging",
        "TaskListThumbnailWnd",
        "Shell_InputSwitchTopLevelWindow",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow",
    };

    /// <summary>
    /// Liefert alle aufnehmbaren Fenster in Z-Reihenfolge (oberstes zuerst).
    /// Eigene Fenster, unsichtbare, minimierte, per DWM ausgeblendete („cloaked“)
    /// und Shell-Fenster werden ausgelassen; Fenster außerhalb des virtuellen
    /// Desktops werden verworfen, teilweise sichtbare entsprechend zugeschnitten.
    /// </summary>
    public static IReadOnlyList<CapturableWindow> GetCapturableWindows()
    {
        PixelRect virtualBounds = ScreenCapturer.GetVirtualScreenBounds();
        var windows = new List<CapturableWindow>();
        uint ownProcessId = (uint)Environment.ProcessId;

        // Der Delegat bleibt während des synchronen EnumWindows-Aufrufs am Leben.
        NativeMethods.EnumWindowsProc callback = (hWnd, _) =>
        {
            if (TryDescribeWindow(hWnd, ownProcessId, virtualBounds, out CapturableWindow? window) && window is not null)
            {
                windows.Add(window);
            }

            // Immer true liefern, damit die Enumeration nicht vorzeitig abbricht.
            return true;
        };

        _ = NativeMethods.EnumWindows(callback, IntPtr.Zero);
        return windows;
    }

    /// <summary>
    /// Trifft das oberste Fenster, dessen (bereits zugeschnittene) Grenzen den
    /// angegebenen physischen Bildschirmpunkt enthalten. Rechte und untere Kante
    /// gehören nicht mehr zum Fenster, damit direkt benachbarte Fenster eindeutig sind.
    /// </summary>
    public static CapturableWindow? HitTest(IReadOnlyList<CapturableWindow> windows, int screenX, int screenY)
    {
        ArgumentNullException.ThrowIfNull(windows);

        foreach (CapturableWindow window in windows)
        {
            if (Contains(window.Bounds, screenX, screenY))
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>Schneidet ein Pixelrechteck auf ein anderes zu; außerhalb bleibt leer.</summary>
    public static PixelRect ClipToBounds(PixelRect bounds, PixelRect clip)
    {
        if (bounds.IsEmpty || clip.IsEmpty)
        {
            return PixelRect.Empty;
        }

        long left = Math.Max((long)bounds.X, clip.X);
        long top = Math.Max((long)bounds.Y, clip.Y);
        long right = Math.Min((long)bounds.X + bounds.Width, (long)clip.X + clip.Width);
        long bottom = Math.Min((long)bounds.Y + bounds.Height, (long)clip.Y + clip.Height);
        if (right <= left || bottom <= top)
        {
            return PixelRect.Empty;
        }

        return new PixelRect((int)left, (int)top, (int)(right - left), (int)(bottom - top));
    }

    /// <summary>True, wenn der Klassenname zu einem Shell-Fenster gehört.</summary>
    internal static bool IsShellWindowClass(string className)
    {
        return !string.IsNullOrEmpty(className) && ShellClassNames.Contains(className);
    }

    private static bool Contains(PixelRect bounds, int x, int y)
    {
        if (bounds.IsEmpty)
        {
            return false;
        }

        long right = (long)bounds.X + bounds.Width;
        long bottom = (long)bounds.Y + bounds.Height;
        return x >= bounds.X && x < right && y >= bounds.Y && y < bottom;
    }

    private static bool TryDescribeWindow(
        IntPtr hWnd,
        uint ownProcessId,
        PixelRect virtualBounds,
        out CapturableWindow? window)
    {
        window = null;
        if (hWnd == IntPtr.Zero || !NativeMethods.IsWindowVisible(hWnd) || NativeMethods.IsIconic(hWnd))
        {
            return false;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hWnd, out uint processId);
        if (processId == 0 || processId == ownProcessId)
        {
            return false;
        }

        string className = ReadClassName(hWnd);
        if (IsShellWindowClass(className))
        {
            return false;
        }

        // Fenster anderer virtueller Desktops und ausgeblendete UWP-Apps sind „cloaked“,
        // obwohl IsWindowVisible true liefert.
        if (IsCloaked(hWnd))
        {
            return false;
        }

        if (!TryGetWindowBounds(hWnd, out PixelRect rawBounds))
        {
            return false;
        }

        PixelRect bounds = ClipToBounds(rawBounds, virtualBounds);
        if (bounds.IsEmpty)
        {
            return false;
        }

        window = new CapturableWindow(hWnd, bounds, ReadWindowTitle(hWnd), className);
        return true;
    }

    private static bool IsCloaked(IntPtr hWnd)
    {
        try
        {
            int result = NativeMethods.DwmGetWindowAttributeInt(
                hWnd,
                NativeMethods.DwmwaCloaked,
                out int cloaked,
                sizeof(int));
            return result == 0 && cloaked != 0;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    private static bool TryGetWindowBounds(IntPtr hWnd, out PixelRect bounds)
    {
        // Die erweiterten DWM-Rahmengrenzen entsprechen dem tatsächlich sichtbaren
        // Fenster ohne unsichtbare Größenänderungsränder und passen damit exakt zum
        // eingefrorenen Desktop. Auf älteren Systemen oder bei Fehlern dient
        // GetWindowRect als Rückfallebene.
        if (TryGetDwmFrameBounds(hWnd, out bounds))
        {
            return true;
        }

        if (NativeMethods.GetWindowRect(hWnd, out NativeMethods.Rect rect))
        {
            var fallback = new PixelRect(rect.Left, rect.Top, rect.Width, rect.Height);
            if (!fallback.IsEmpty)
            {
                bounds = fallback;
                return true;
            }
        }

        bounds = PixelRect.Empty;
        return false;
    }

    private static bool TryGetDwmFrameBounds(IntPtr hWnd, out PixelRect bounds)
    {
        bounds = PixelRect.Empty;
        try
        {
            int size = Marshal.SizeOf<NativeMethods.Rect>();
            int result = NativeMethods.DwmGetWindowAttributeRect(
                hWnd,
                NativeMethods.DwmwaExtendedFrameBounds,
                out NativeMethods.Rect rect,
                size);
            if (result != 0)
            {
                return false;
            }

            var candidate = new PixelRect(rect.Left, rect.Top, rect.Width, rect.Height);
            if (candidate.IsEmpty)
            {
                return false;
            }

            bounds = candidate;
            return true;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    private static string ReadClassName(IntPtr hWnd)
    {
        var buffer = new StringBuilder(MaxClassNameLength);
        int length = NativeMethods.GetClassName(hWnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString(0, Math.Min(length, buffer.Length)) : string.Empty;
    }

    private static string ReadWindowTitle(IntPtr hWnd)
    {
        var buffer = new StringBuilder(MaxTitleLength);
        int length = NativeMethods.GetWindowText(hWnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString(0, Math.Min(length, buffer.Length)).Trim() : string.Empty;
    }
}
