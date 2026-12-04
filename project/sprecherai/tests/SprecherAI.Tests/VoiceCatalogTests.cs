using SprecherAI.Application;

namespace SprecherAI.Tests;

public sealed class VoiceCatalogTests
{
    [Fact(DisplayName = "Der Katalog sortiert deutsche Namen und findet Namensteile ohne Rücksicht auf Groß- und Kleinschreibung")]
    [Trait("Category", "Funktion:stimmen")]
    public void Filter_SortsGermanNamesAndFindsPartialNamesIgnoringCase()
    {
        var catalog = new VoiceCatalog();
        catalog.AddPage([Voice("z", "Zora"), Voice("b", "berta"), Voice("a", "Änne"), Voice("c", "Clara")]);
        Assert.Equal(["Änne", "berta", "Clara", "Zora"], catalog.Filter("", VoiceCatalog.AllPurposes).Select(voice => voice.Name));
        Assert.Equal("Änne", Assert.Single(catalog.Filter(" ÄN ", VoiceCatalog.AllPurposes)).Name);
        Assert.Empty(catalog.Filter("unbekannt", VoiceCatalog.AllPurposes));
    }

    [Fact(DisplayName = "Einsatzbereiche stammen aus Metadaten und Beschreibung; Stimmen ohne Angabe bleiben erhalten")]
    [Trait("Category", "Funktion:stimmen")]
    public void Filter_CombinesNamesWithMetadataAndDescriptionPurposesWithoutDroppingUnknownVoices()
    {
        var catalog = new VoiceCatalog();
        catalog.AddPage([
            Voice("a", "Anna", "narrative_story", "Great for podcasts and audiobooks."),
            Voice("b", "Beate", "", "Für Nachrichten und Werbung."),
            Voice("c", "Clara"),
            Voice("d", "Newston")]);
        Assert.Equal("a", Assert.Single(catalog.Filter("ann", "Geschichten")).VoiceId);
        Assert.Equal("a", Assert.Single(catalog.Filter("", "Podcasts")).VoiceId);
        Assert.Equal("a", Assert.Single(catalog.Filter("", "Hörbücher")).VoiceId);
        Assert.Equal("b", Assert.Single(catalog.Filter("", "Nachrichten")).VoiceId);
        Assert.Equal("b", Assert.Single(catalog.Filter("", "Werbung")).VoiceId);
        Assert.Empty(catalog.Filter("anna", "Nachrichten"));
        Assert.Equal(2, catalog.Filter("", VoiceCatalog.UnassignedPurpose).Count);
        Assert.Equal(4, catalog.Filter("", VoiceCatalog.AllPurposes).Count);
    }

    [Fact(DisplayName = "Überlappende Seiten werden anhand der Stimmenkennung zusammengeführt")]
    [Trait("Category", "Funktion:stimmen")]
    public void Catalog_DeduplicatesOverlappingPagesById()
    {
        var catalog = new VoiceCatalog();
        var voices = Enumerable.Range(0, 32).Reverse().Select(index => Voice(index.ToString(), $"Stimme {index:0000}"));
        catalog.AddPage(voices);
        catalog.AddPage([Voice("0", "Doppelte Stimme")]);
        var result = catalog.Filter("", VoiceCatalog.AllPurposes);
        Assert.Equal(32, catalog.Count);
        Assert.Equal("Stimme 0000", result[0].Name);
        Assert.Equal("Stimme 0031", result[^1].Name);
        Assert.Equal("31", Assert.Single(catalog.Filter("0031", VoiceCatalog.AllPurposes)).VoiceId);
    }

    private static VoiceOption Voice(string id, string name, string useCase = "", string description = "") =>
        new(id, name, "professional", "de", "", null, description, useCase);

    [Fact(DisplayName = "Der Namenszusatz verwendet dieselbe Einordnung wie die Filter")]
    [Trait("Category", "Funktion:stimmen")]
    public void DisplayName_UsesTheSameCompleteClassificationAsFilters()
    {
        var voice = Voice("a", "Anna - Warm", "narrative_story", "Für Podcasts, Hörbücher und Nachrichten.");
        Assert.Equal("Anna (Geschichten & Podcasts & Nachrichten & Hörbücher)", voice.DisplayName);
        var catalog = new VoiceCatalog();
        catalog.AddPage([voice]);
        foreach (var purpose in VoiceCatalog.FindPurposeNames(voice)) Assert.Single(catalog.Filter("Anna", purpose));
        Assert.Equal("Beate", Voice("b", "Beate").DisplayName);
    }
}
