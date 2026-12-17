using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Sicherung;

namespace Kontaktkur.Core.Kontakte;

/// <summary>Gegenstelle für das Anwenden von Änderungen; umgesetzt von <see cref="Verbindung.Sitzung"/>.</summary>
public interface IKontaktGegenstelle
{
    string GeraeteName { get; }

    Task<Ergebnis> AenderungenAnwendenAsync(IReadOnlyList<Aenderung> aenderungen, CancellationToken abbruch = default);
}

public sealed record UebertragungsErgebnis(Sicherungsdatei Sicherung, int AngewendetePakete, int Pakete, IReadOnlyList<long> Konflikte)
{
    public bool Vollstaendig => AngewendetePakete == Pakete;
}

/// <summary>
/// Überträgt einen Änderungsplan: erst eine vollständige Sicherung des Ausgangsstands, dann Paket für Paket. Ein
/// Konflikt beendet die Übertragung; bereits angewendete Pakete bleiben gültig, der Rest wird nach dem Neuladen
/// erneut geplant.
/// </summary>
public static class Uebertragung
{
    public static async Task<UebertragungsErgebnis> AusfuehrenAsync(
        IKontaktGegenstelle gegenstelle, Arbeitsstand stand, Aenderungsplan plan, Sicherungen sicherungen,
        IProgress<(int Fertig, int Gesamt)>? fortschritt = null, CancellationToken abbruch = default)
    {
        var sicherung = sicherungen.Anlegen(stand.Ausgangsstand, gegenstelle.GeraeteName);
        var angewendet = 0;
        foreach (var paket in plan.Pakete)
        {
            abbruch.ThrowIfCancellationRequested();
            var ergebnis = await gegenstelle.AenderungenAnwendenAsync(paket, abbruch).ConfigureAwait(false);
            if (ergebnis.Status == ErgebnisStatus.Konflikt)
                return new UebertragungsErgebnis(sicherung, angewendet, plan.Pakete.Count, ergebnis.Konflikte ?? []);
            angewendet++;
            fortschritt?.Report((angewendet, plan.Pakete.Count));
        }
        return new UebertragungsErgebnis(sicherung, angewendet, plan.Pakete.Count, []);
    }
}
