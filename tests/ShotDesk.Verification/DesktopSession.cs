using System.Runtime.InteropServices;

namespace ShotDesk.Verification;

/// <summary>
/// Ermittelt den Verbindungszustand der aktuellen Windows-Sitzung. In einer getrennten
/// RDP-Sitzung gibt es keinen aktiven Eingabe-Desktop; GDI-BitBlt kann dort prinzipbedingt
/// keine Bildschirmpixel liefern. Der Aufnahmetest wird in diesem Fall ehrlich als
/// übersprungen ausgewiesen, statt einen Fehler der Anwendung vorzutäuschen.
/// </summary>
internal static class DesktopSession
{
    private const int WtsCurrentSession = -1;
    private const int WtsConnectState = 8;

    [DllImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformation(
        IntPtr server,
        int sessionId,
        int infoClass,
        out IntPtr buffer,
        out int bytesReturned);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    public static bool IsCurrentSessionDisconnected(out string stateName)
    {
        stateName = "Unbekannt";
        try
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, WtsCurrentSession, WtsConnectState, out IntPtr buffer, out int bytes) ||
                buffer == IntPtr.Zero ||
                bytes < sizeof(int))
            {
                return false;
            }

            try
            {
                int state = Marshal.ReadInt32(buffer);
                stateName = state switch
                {
                    0 => "Aktiv",
                    1 => "Verbunden",
                    2 => "Verbindungsabfrage",
                    3 => "Schattenkopie",
                    4 => "Getrennt",
                    5 => "Leerlauf",
                    6 => "Wartend",
                    7 => "Zurückgesetzt",
                    8 => "Heruntergefahren",
                    9 => "Initialisierung",
                    _ => $"Unbekannt ({state})",
                };

                return state is 4 or 7 or 8;
            }
            finally
            {
                WTSFreeMemory(buffer);
            }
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
}
