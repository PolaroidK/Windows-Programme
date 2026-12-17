using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Kontakte;

/// <summary>Lesbarer Name eines Kontos, überall gleich: „Google (erika@example.com)“, „Gerät“, „WhatsApp“.</summary>
public static class Kontobeschriftung
{
    public static string Text(Konto konto) =>
        string.IsNullOrEmpty(konto.KontoName) || konto.KontoName == konto.KontoTyp ||
        string.Equals(konto.KontoName, konto.Anzeigename, StringComparison.OrdinalIgnoreCase)
            ? konto.Anzeigename
            : $"{konto.Anzeigename} ({konto.KontoName})";

    /// <summary>Kurzform für enge Stellen wie die Kontaktliste: nur der Kontotyp, solange er im Arbeitsstand eindeutig ist.</summary>
    public static string Kurz(Arbeitsstand stand, KontoSchluessel schluessel)
    {
        if (stand.KontoZu(schluessel) is not { } konto) return schluessel.Typ;
        var gleichnamig = stand.Konten.Count(k => string.Equals(k.Anzeigename, konto.Anzeigename, StringComparison.OrdinalIgnoreCase));
        return gleichnamig > 1 ? Text(konto) : konto.Anzeigename;
    }

    /// <summary>Wie <see cref="Text(Konto)"/>; ein unbekanntes Konto erscheint mit seinem Typ.</summary>
    public static string Text(Arbeitsstand stand, KontoSchluessel schluessel) =>
        stand.KontoZu(schluessel) is { } konto ? Text(konto) : schluessel.Typ;
}
