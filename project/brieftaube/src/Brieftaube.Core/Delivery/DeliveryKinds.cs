using System.IO.Enumeration;

namespace Brieftaube.Core.Delivery;

public enum FileRole
{
    /// <summary>Fertige Auslieferung, wird abgelegt.</summary>
    Deliverable,
    /// <summary>Beilage wie Prüfsummenlisten; gehört nach dem Standard nicht in die Releases-Ablage.</summary>
    Ignored,
}

public sealed record FileKindRule(string Kind, FileRole Role, string Description, params string[] Patterns)
{
    public bool Matches(string fileName) =>
        Patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, fileName, ignoreCase: true));
}

public sealed record FileKind(string Kind, FileRole Role, string Description, bool Known);

/// <summary>
/// Einzige Stelle der Zuordnung von Release-Dateien zu Auslieferungsart und Ablageverfahren. Neue Arten
/// (etwa Web-Pakete) werden hier als Regel beziehungsweise als Strategie ergänzt; Ordner der Ablage:
/// &lt;Ablage&gt;/&lt;Art&gt;/&lt;Produkt&gt;.
/// </summary>
public static class DeliveryKinds
{
    public const string Android = "Android";
    public const string Windows = "Windows";
    public const string Browser = "Browser";
    public const string KnuddelsUserApps = "Knuddels User Apps";
    public const string Other = "Sonstige";

    /// <summary>Reihenfolge ist Vorrang.</summary>
    public static IReadOnlyList<FileKindRule> FileRules { get; } =
    [
        new(Other, FileRole.Ignored, "Prüfsummen- oder Signaturbeilage", "SHA256SUMS*", "*.sha256", "*.sha512", "*.asc", "*.sig"),
        new(Android, FileRole.Deliverable, "Android-Paket", "*.apk"),
        new(Windows, FileRole.Deliverable, "Windows-Auslieferung", "*.msi", "*.exe", "*.msix", "*.msixbundle", "*.zip"),
        new(Browser, FileRole.Deliverable, "Browser-Userscript", "*.user.js", "*.js"),
    ];

    /// <summary>Ablageverfahren in Vorrangfolge; das erste passende übernimmt das Release.</summary>
    public static IReadOnlyList<IDeliveryStrategy> Strategies { get; } =
    [
        new UserAppPackageStrategy(),
        new NoAssetsStrategy(),
        new FileDeliveryStrategy(),
    ];

    /// <summary>Unbekannte Dateiarten landen sichtbar unter „Sonstige“, statt still einer Art zugeordnet zu werden.</summary>
    public static FileKind Classify(string fileName)
    {
        var rule = FileRules.FirstOrDefault(candidate => candidate.Matches(fileName));
        return rule is null
            ? new FileKind(Other, FileRole.Deliverable, "nicht zugeordnete Dateiart", false)
            : new FileKind(rule.Kind, rule.Role, rule.Description, true);
    }
}
