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

    /// <summary>Wie <see cref="Text(Konto)"/>; ein unbekanntes Konto erscheint mit seinem Typ.</summary>
    public static string Text(Arbeitsstand stand, KontoSchluessel schluessel) =>
        stand.KontoZu(schluessel) is { } konto ? Text(konto) : schluessel.Typ;
}
