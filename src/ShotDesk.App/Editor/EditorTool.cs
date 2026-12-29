namespace ShotDesk.App.Editor;

/// <summary>Verfügbare Werkzeuge im Screenshot-Editor.</summary>
public enum EditorTool
{
    /// <summary>Annotationen auswählen, verschieben und löschen.</summary>
    Select,

    /// <summary>Gerichtete Pfeile zeichnen.</summary>
    Arrow,

    /// <summary>Rechteckrahmen zeichnen.</summary>
    Rectangle,

    /// <summary>Gerade Linien ohne Spitze zeichnen.</summary>
    Line,

    /// <summary>Ellipsenrahmen zeichnen.</summary>
    Ellipse,

    /// <summary>Nummerierte Plaketten (1, 2, 3 …) durch Klicken setzen.</summary>
    Number,

    /// <summary>Text an der angeklickten Stelle einfügen.</summary>
    Text,
}
