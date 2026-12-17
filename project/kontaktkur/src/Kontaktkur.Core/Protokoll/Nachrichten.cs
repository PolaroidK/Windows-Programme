using System.Text.Json.Serialization;

namespace Kontaktkur.Core.Protokoll;

/// <summary>Nachrichten nach contracts/protokoll.json. Das Feld „typ“ unterscheidet die Arten.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "typ", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(Hallo), "hallo")]
[JsonDerivedType(typeof(Koppeln), "koppeln")]
[JsonDerivedType(typeof(Gekoppelt), "gekoppelt")]
[JsonDerivedType(typeof(Anmelden), "anmelden")]
[JsonDerivedType(typeof(Angemeldet), "angemeldet")]
[JsonDerivedType(typeof(KontakteLesen), "kontakteLesen")]
[JsonDerivedType(typeof(KontakteAntwort), "kontakte")]
[JsonDerivedType(typeof(AenderungenAnwenden), "aenderungenAnwenden")]
[JsonDerivedType(typeof(Ergebnis), "ergebnis")]
[JsonDerivedType(typeof(Ping), "ping")]
[JsonDerivedType(typeof(Pong), "pong")]
[JsonDerivedType(typeof(Fehler), "fehler")]
public abstract record Nachricht;

/// <summary>Anfrage mit Kennung; die Antwort wiederholt sie.</summary>
public interface IMitAnfrageId
{
    string Id { get; }
}

public sealed record Hallo(int Protokoll, int AeltesteGegenversion, string Programm) : Nachricht;

public sealed record Geraet(string Name, string App, string Android);

public sealed record Koppeln(string Code, Geraet Geraet) : Nachricht;

public sealed record Gekoppelt(string GeraeteId, string Token, string Rechner) : Nachricht;

public sealed record Anmelden(string GeraeteId, string Token, Geraet Geraet) : Nachricht;

public sealed record Angemeldet(string Rechner) : Nachricht;

public sealed record KontakteLesen(string Id) : Nachricht, IMitAnfrageId;

public sealed record KontakteAntwort(string Id, IReadOnlyList<Konto> Konten, IReadOnlyList<Gruppe> Gruppen, IReadOnlyList<Rohkontakt> Rohkontakte)
    : Nachricht, IMitAnfrageId;

public sealed record AenderungenAnwenden(string Id, IReadOnlyList<Aenderung> Aenderungen) : Nachricht, IMitAnfrageId;

public sealed record Ergebnis(
    string Id,
    ErgebnisStatus Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, long>? NeueIds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<long>? Konflikte = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<long>? GruppenKonflikte = null) : Nachricht, IMitAnfrageId;

[JsonConverter(typeof(JsonStringEnumConverter<ErgebnisStatus>))]
public enum ErgebnisStatus
{
    [JsonStringEnumMemberName("angewendet")] Angewendet,
    [JsonStringEnumMemberName("konflikt")] Konflikt,
}

public sealed record Ping(string Id) : Nachricht, IMitAnfrageId;

public sealed record Pong(string Id) : Nachricht, IMitAnfrageId;

public sealed record Fehler(
    FehlerCode Code,
    string Meldung,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Id = null) : Nachricht;

[JsonConverter(typeof(JsonStringEnumConverter<FehlerCode>))]
public enum FehlerCode
{
    [JsonStringEnumMemberName("protokollversion")] Protokollversion,
    [JsonStringEnumMemberName("nichtGekoppelt")] NichtGekoppelt,
    [JsonStringEnumMemberName("nichtAngemeldet")] NichtAngemeldet,
    [JsonStringEnumMemberName("ungueltigerCode")] UngueltigerCode,
    [JsonStringEnumMemberName("berechtigungFehlt")] BerechtigungFehlt,
    [JsonStringEnumMemberName("kontoNichtBeschreibbar")] KontoNichtBeschreibbar,
    [JsonStringEnumMemberName("ungueltigeNachricht")] UngueltigeNachricht,
    [JsonStringEnumMemberName("intern")] Intern,
}

/// <summary>Ein Kontakt-Konto auf dem Gerät.</summary>
public sealed record Konto(string KontoTyp, string KontoName, string Anzeigename, bool Beschreibbar);

/// <summary>Kontaktgruppe eines Kontos; Mitgliedschaften sind group_membership-Datenzeilen mit der Gruppen-Id in data1.</summary>
public sealed record Gruppe(long Id, string KontoTyp, string KontoName, string Titel, string? SystemId);

/// <summary>Eine Datenzeile (ContactsContract.Data) mit den Spalten data1 bis data14.</summary>
public sealed record Datenzeile(long Id, string Mimetyp, IReadOnlyDictionary<string, string?> Werte, bool Primaer);

/// <summary>Ein Rohkontakt (ContactsContract.RawContacts) mit seinen Datenzeilen.</summary>
public sealed record Rohkontakt(
    long Id,
    long KontaktId,
    string KontoTyp,
    string KontoName,
    long Version,
    bool Favorit,
    bool FotoVorhanden,
    IReadOnlyList<Datenzeile> Daten);

public sealed record NeueDatenzeile(string Mimetyp, IReadOnlyDictionary<string, string?> Werte, bool Primaer = false);

public sealed record GesetzteDatenzeile(
    long DatenId,
    IReadOnlyDictionary<string, string?> Werte,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Primaer = null);

/// <summary>Eine Änderung eines Pakets; das Feld „art“ unterscheidet die Arten.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "art", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(RohkontaktAnlegen), "rohkontaktAnlegen")]
[JsonDerivedType(typeof(RohkontaktAendern), "rohkontaktAendern")]
[JsonDerivedType(typeof(RohkontaktLoeschen), "rohkontaktLoeschen")]
[JsonDerivedType(typeof(GruppeAnlegen), "gruppeAnlegen")]
[JsonDerivedType(typeof(GruppeUmbenennen), "gruppeUmbenennen")]
[JsonDerivedType(typeof(GruppeLoeschen), "gruppeLoeschen")]
public abstract record Aenderung;

public sealed record RohkontaktAnlegen(
    string Ref,
    string KontoTyp,
    string KontoName,
    IReadOnlyList<NeueDatenzeile> Daten,
    bool Favorit = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? FotoVon = null) : Aenderung;

public sealed record RohkontaktAendern(
    long RohkontaktId,
    long ErwarteteVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Favorit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<GesetzteDatenzeile>? Setzen = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<NeueDatenzeile>? Hinzufuegen = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<long>? Entfernen = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? FotoVon = null) : Aenderung;

public sealed record RohkontaktLoeschen(long RohkontaktId, long ErwarteteVersion) : Aenderung;

/// <summary>Legt eine Gruppe an; das Ergebnis nennt unter <see cref="Ref"/> ihre neue Kennung.</summary>
public sealed record GruppeAnlegen(string Ref, string KontoTyp, string KontoName, string Titel) : Aenderung;

/// <summary>Benennt eine selbst angelegte Gruppe um.</summary>
public sealed record GruppeUmbenennen(long GruppeId, string Titel) : Aenderung;

/// <summary>Löscht eine selbst angelegte Gruppe; die Kontakte bleiben, nur ihre Mitgliedschaft entfällt.</summary>
public sealed record GruppeLoeschen(long GruppeId) : Aenderung;
