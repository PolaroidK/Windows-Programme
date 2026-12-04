using UpdateChecker.Models;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 3, Einheit filter: Plattform-, Status- und Suchfilter der Ergebnisliste.</summary>
public sealed class FilterTests
{
    [Theory(DisplayName = "Ergebnisfilter berücksichtigt Plattform, Status und Suche")]
    [Trait("Category", "Funktion:filter")]
    [InlineData("Alle Plattformen", "Alle Status", "", true)]
    [InlineData("Windows", "Alle Status", "", false)]
    [InlineData("Android", "Update verfügbar", "maß", true)]
    [InlineData("Android", "Aktuell", "", false)]
    [InlineData("Android", "Alle Status", " alex ", true)]
    [InlineData("Android", "Alle Status", "xyz", false)]
    public void FiltertErgebnisse(string platform, string status, string search, bool expected)
    {
        var entry = new UpdateEntry { Name = "Maßnahmenheft", Detail = "Alex", Platform = "Android", Status = "Update verfügbar" };
        Assert.Equal(expected, EntryFilter.Matches(entry, platform, status, search));
    }

    [Fact(DisplayName = "Fehlende Datei fasst den Windows-Status zusammen")]
    [Trait("Category", "Funktion:filter")]
    public void FehlendeDateiWirdErkannt()
    {
        var entry = new UpdateEntry { Platform = "Windows", Status = "Installationsdatei fehlt" };
        Assert.True(EntryFilter.Matches(entry, "Windows", "Datei fehlt", ""));
    }
}
