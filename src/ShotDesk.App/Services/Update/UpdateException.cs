namespace ShotDesk.App.Services;

/// <summary>
/// Fehler beim Prüfen, Herunterladen oder Installieren eines Updates. Die Meldung
/// ist für die direkte Anzeige in der Oberfläche formuliert.
/// </summary>
public sealed class UpdateException : Exception
{
    public UpdateException(string message)
        : base(message)
    {
    }

    public UpdateException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
