using System.Text.Json.Serialization;

namespace Brieftaube.Core.Sync;

[JsonConverter(typeof(JsonStringEnumConverter<StatusLevel>))]
public enum StatusLevel
{
    Ok,
    /// <summary>In diesem Lauf neu abgelegt oder freigegeben.</summary>
    New,
    /// <summary>Zur Kenntnis, ohne Handlungsbedarf (etwa Release ohne Dateien).</summary>
    Info,
    /// <summary>Braucht eine Entscheidung: Freigabe, Konflikt, fehlende Prüfsumme.</summary>
    Attention,
    Error,
}

/// <summary>Anzeigezeile je Produkt (Repository und Bereich); wird im Zustand gespeichert.</summary>
public sealed record ProductStatus(
    string Key,
    string Repository,
    string Area,
    string ProductName,
    string Kind,
    string? LatestVersion,
    string? LatestTag,
    string? StoredVersion,
    string Status,
    StatusLevel Level,
    IReadOnlyList<string> Hints,
    string? Folder,
    bool CanApprove,
    string? PreparedDirectory,
    DateTimeOffset CheckedAt)
{
    /// <summary>Hinweise als eine Zeile für Tabellen und Tooltips.</summary>
    [JsonIgnore]
    public string HintText => string.Join(Environment.NewLine, Hints);

    [JsonIgnore]
    public bool HasHints => Hints.Count > 0;
}
