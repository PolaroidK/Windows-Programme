using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Tests.Hilfen;
using Xunit;

namespace Kontaktkur.Tests;

/// <summary>Stufe 1: Protokollvertrag und Rahmen, auf denen jede Verbindung zur App beruht.</summary>
public sealed class GrundlagenTests
{
    private static readonly JsonSchema Vertrag = JsonSchema.FromText(File.ReadAllText(Bereich.Datei("contracts/protokoll.json")));

    public static TheoryData<string> Nachrichten()
    {
        var werte = new Dictionary<string, string?> { ["data1"] = "+49 30 1234567", ["data2"] = "2", ["data3"] = null };
        Nachricht[] alle =
        [
            new Hallo(1, 1, "Kontaktkur 1.0"),
            new Koppeln("AAAAAAAAAAAAAAAAAAAAAA", new Geraet("Testgerät", "1.0", "17")),
            new Gekoppelt("BBBBBBBBBBBBBBBBBBBBBB", new string('C', 43), "PC"),
            new Anmelden("BBBBBBBBBBBBBBBBBBBBBB", new string('C', 43), new Geraet("Testgerät", "1.0", "17")),
            new Angemeldet("PC"),
            new KontakteLesen("1"),
            Beispielkontakte.Stand("2"),
            new AenderungenAnwenden("3",
            [
                new RohkontaktAnlegen("n1", "com.google", "erika@example.com", [new NeueDatenzeile("vnd.android.cursor.item/phone_v2", werte)], true, 2),
                new RohkontaktAendern(1, 3, null, [new GesetzteDatenzeile(1000, werte)], [new NeueDatenzeile("vnd.android.cursor.item/note", werte)], [1001], 2),
                new RohkontaktLoeschen(2, 1),
            ]),
            new Ergebnis("3", ErgebnisStatus.Angewendet, new Dictionary<string, long> { ["n1"] = 77 }),
            new Ergebnis("3", ErgebnisStatus.Konflikt, Konflikte: [2]),
            new Ping("4"),
            new Pong("4"),
            new Fehler(FehlerCode.Protokollversion, "Bitte aktualisieren."),
            new Fehler(FehlerCode.KontoNichtBeschreibbar, "Nicht beschreibbar.", "3"),
        ];
        var daten = new TheoryData<string>();
        foreach (var n in alle) daten.Add(JsonSerializer.Serialize(n, ProtokollJson.Optionen));
        return daten;
    }

    [Theory(DisplayName = "Jede Nachricht des Programms erfüllt den Protokollvertrag und liest sich gleich zurück")]
    [MemberData(nameof(Nachrichten))]
    [Trait("Category", "Grundlagen")]
    public void NachrichtErfuelltVertrag(string json)
    {
        var ergebnis = Vertrag.Evaluate(JsonDocument.Parse(json).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        Assert.True(ergebnis.IsValid, json);
        var zurueck = ProtokollJson.Lesen(System.Text.Encoding.UTF8.GetBytes(json));
        Assert.Equal(json, JsonSerializer.Serialize(zurueck, ProtokollJson.Optionen));
    }

    [Fact(DisplayName = "Programm und Vertrag nennen dieselbe Protokollversion")]
    [Trait("Category", "Grundlagen")]
    public void VersionPasstZumVertrag()
    {
        var vertrag = JsonNode.Parse(File.ReadAllText(Bereich.Datei("contracts/protokoll.json")))!;
        Assert.Equal(ProtokollJson.Version, vertrag["x-protokollversion"]!.GetValue<int>());
        Assert.Equal(ProtokollJson.AeltesteGegenversion, vertrag["x-aelteste-unterstuetzte-version"]!.GetValue<int>());
    }

    [Fact(DisplayName = "Rahmen übertragen Nachrichten vollständig und lehnen unzulässige Längen ab")]
    [Trait("Category", "Grundlagen")]
    public async Task RahmenRundlaufUndGrenzen()
    {
        using var strom = new MemoryStream();
        await Rahmen.SchreibenAsync(strom, new Ping("ä1"), CancellationToken.None);
        await Rahmen.SchreibenAsync(strom, new Pong("ä1"), CancellationToken.None);
        strom.Position = 0;
        Assert.Equal(new Ping("ä1"), await Rahmen.LesenAsync(strom, CancellationToken.None));
        Assert.Equal(new Pong("ä1"), await Rahmen.LesenAsync(strom, CancellationToken.None));
        Assert.Null(await Rahmen.LesenAsync(strom, CancellationToken.None));

        using var zuGross = new MemoryStream([0x01, 0x00, 0x00, 0x01]);
        await Assert.ThrowsAsync<UngueltigeNachrichtException>(() => Rahmen.LesenAsync(zuGross, CancellationToken.None));
        using var abgeschnitten = new MemoryStream([0x00, 0x00, 0x00, 0x10, (byte)'{']);
        await Assert.ThrowsAsync<EndOfStreamException>(() => Rahmen.LesenAsync(abgeschnitten, CancellationToken.None));
        Assert.Throws<UngueltigeNachrichtException>(() => ProtokollJson.Lesen("{\"typ\":\"unbekannt\"}"u8));
        Assert.Throws<UngueltigeNachrichtException>(() => ProtokollJson.Lesen("{\"typ\":\"hallo\",\"protokoll\":1}"u8));
    }
}
