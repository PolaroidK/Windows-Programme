using Kontaktkur.Core.Kontakte;

namespace Kontaktkur.ViewModels;

/// <summary>Dialoge, die das Hauptmodell braucht; umgesetzt vom Hauptfenster.</summary>
public interface IFensterDienst
{
    /// <summary>Zeigt den QR-Code zum Koppeln; das zurückgegebene Objekt schließt den Dialog.</summary>
    IDisposable KopplungZeigen(string link, IReadOnlyList<string> adressen, Action geschlossen);

    /// <summary>Zeigt die Vorschau aller Änderungen; true, wenn übertragen werden soll.</summary>
    bool PlanBestaetigen(Aenderungsplan plan);

    bool Frage(string text);

    void Meldung(string text);

    void OrdnerOeffnen(string pfad);
}
