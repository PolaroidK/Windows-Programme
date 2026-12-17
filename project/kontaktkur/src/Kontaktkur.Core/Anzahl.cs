namespace Kontaktkur.Core;

/// <summary>Zahl mit passend gebeugtem Wort für Oberflächentexte, statt „Änderung(en)“.</summary>
public static class Anzahl
{
    /// <summary>„1 Änderung“, „0 Änderungen“, „3 Änderungen“.</summary>
    public static string Text(int anzahl, string einzahl, string mehrzahl) =>
        $"{anzahl} {(anzahl == 1 ? einzahl : mehrzahl)}";
}
