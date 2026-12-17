using System.Buffers.Binary;

namespace Kontaktkur.Core.Protokoll;

/// <summary>Rahmen nach x-transport: 4 Byte Länge (Big Endian), danach die Nachricht als UTF-8-JSON.</summary>
public static class Rahmen
{
    public const int HoechsteGroesse = 16 * 1024 * 1024;

    public static async Task SchreibenAsync(Stream ziel, Nachricht nachricht, CancellationToken abbruch)
    {
        var inhalt = ProtokollJson.Serialisieren(nachricht);
        if (inhalt.Length > HoechsteGroesse)
            throw new UngueltigeNachrichtException($"Nachricht ist mit {inhalt.Length} Byte größer als erlaubt.");
        var kopf = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(kopf, (uint)inhalt.Length);
        await ziel.WriteAsync(kopf, abbruch).ConfigureAwait(false);
        await ziel.WriteAsync(inhalt, abbruch).ConfigureAwait(false);
        await ziel.FlushAsync(abbruch).ConfigureAwait(false);
    }

    /// <summary>Liest den nächsten Rahmen; null, wenn die Gegenseite die Verbindung sauber geschlossen hat.</summary>
    public static async Task<Nachricht?> LesenAsync(Stream quelle, CancellationToken abbruch)
    {
        var kopf = new byte[4];
        if (!await VollstaendigLesenAsync(quelle, kopf, abbruch).ConfigureAwait(false)) return null;
        var laenge = BinaryPrimitives.ReadUInt32BigEndian(kopf);
        if (laenge == 0 || laenge > HoechsteGroesse)
            throw new UngueltigeNachrichtException($"Rahmenlänge {laenge} ist nicht zulässig.");
        var inhalt = new byte[laenge];
        if (!await VollstaendigLesenAsync(quelle, inhalt, abbruch).ConfigureAwait(false))
            throw new EndOfStreamException("Verbindung mitten in einer Nachricht getrennt.");
        return ProtokollJson.Lesen(inhalt);
    }

    private static async Task<bool> VollstaendigLesenAsync(Stream quelle, byte[] puffer, CancellationToken abbruch)
    {
        var gelesen = 0;
        while (gelesen < puffer.Length)
        {
            var n = await quelle.ReadAsync(puffer.AsMemory(gelesen), abbruch).ConfigureAwait(false);
            if (n == 0)
            {
                if (gelesen == 0) return false;
                throw new EndOfStreamException("Verbindung mitten in einer Nachricht getrennt.");
            }
            gelesen += n;
        }
        return true;
    }
}
