using System.Net;
using Xunit;

namespace MDReadEdit.UnitTests;

public sealed class JsonDocumentTests
{
    // Ausgangslage (JSON-Quelltext) → erwarteter und ausgeschlossener Inhalt der Leseansicht.
    public static TheoryData<string, string[], string[]> Darstellungen => new()
    {
        { "{\"Beispiel\":\"<script>gefährlich</script>\"}", new[] { "&lt;script&gt;" }, new[] { "<script>" } },
        { "{\"ueberblick\":\"Inhalt\",\"steuer\":5}", new[] { WebUtility.HtmlEncode("Überblick"), "JSON-Schlüssel: ueberblick", "Steuer" }, Array.Empty<string>() },
        { "{\"RELEASE_NOTES.md\":\"Hinweise\"}", new[] { "RELEASE_NOTES.md" }, new[] { "RELEASE NOTES.md" } },
        { "{\"name\":\"Titel\",\"name\":\"Zweiter Titel\"}", new[] { "Zweiter Titel" }, Array.Empty<string>() },
        { "[1,2]", new[] { "2 Einträge" }, Array.Empty<string>() },
        { "{", new[] { "JSON konnte nicht gelesen werden" }, Array.Empty<string>() }
    };

    [Theory(DisplayName = "JSON-Leseansicht zeigt Inhalte als Text, übersetzt bekannte Schlüssel und verliert keine Werte")]
    [MemberData(nameof(Darstellungen))]
    [Trait("Category", "Funktion:json")]
    public void LeseansichtZeigtJson(string json, string[] enthalten, string[] ausgeschlossen)
    {
        var html = JsonDocumentRenderer.Render(json, null);
        foreach (var text in enthalten) Assert.Contains(text, html);
        foreach (var text in ausgeschlossen) Assert.DoesNotContain(text, html);
    }

    [Fact(DisplayName = "JSON-Formatierung erhält Zeilenenden und Umlaute und lässt ungültiges JSON unverändert")]
    [Trait("Category", "Funktion:json")]
    public void FormatierungVeraendertKeineInhalte()
    {
        Assert.True(JsonEditorFormatter.TryFormat("{\r\n\"text\":\"Grüße\"\r\n}", out var formatiert, out _));
        Assert.Contains("\r\n", formatiert);
        Assert.DoesNotContain('\n', formatiert.Replace("\r\n", ""));
        Assert.Contains("Grüße", formatiert);

        Assert.False(JsonEditorFormatter.TryFormat("{ ungültig", out var unveraendert, out var fehler));
        Assert.Equal("{ ungültig", unveraendert);
        Assert.Contains("nicht formatiert", fehler);
    }
}
