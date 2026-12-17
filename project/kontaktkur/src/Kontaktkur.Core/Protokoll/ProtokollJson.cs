using System.Text.Encodings.Web;
using System.Text.Json;

namespace Kontaktkur.Core.Protokoll;

/// <summary>Einheitliche JSON-Einstellungen für Nachrichten und Sicherungen.</summary>
public static class ProtokollJson
{
    /// <summary>Protokollversion dieses Programms (x-protokollversion im Vertrag).</summary>
    public const int Version = 2;

    /// <summary>Älteste Protokollversion der App, die dieses Programm unterstützt.</summary>
    public const int AeltesteGegenversion = 2;

    public static JsonSerializerOptions Optionen { get; } = new(JsonSerializerDefaults.Web)
    {
        AllowOutOfOrderMetadataProperties = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static byte[] Serialisieren(Nachricht nachricht) => JsonSerializer.SerializeToUtf8Bytes(nachricht, Optionen);

    /// <summary>Liest eine Nachricht; wirft <see cref="UngueltigeNachrichtException"/> bei Verstößen gegen den Vertrag.</summary>
    public static Nachricht Lesen(ReadOnlySpan<byte> utf8)
    {
        try
        {
            return JsonSerializer.Deserialize<Nachricht>(utf8, Optionen)
                ?? throw new UngueltigeNachrichtException("Leere Nachricht.");
        }
        catch (JsonException fehler)
        {
            throw new UngueltigeNachrichtException($"Nachricht passt nicht zum Protokoll: {fehler.Message}");
        }
        catch (NotSupportedException fehler)
        {
            throw new UngueltigeNachrichtException($"Nachricht passt nicht zum Protokoll: {fehler.Message}");
        }
    }
}

public sealed class UngueltigeNachrichtException(string meldung) : Exception(meldung);
