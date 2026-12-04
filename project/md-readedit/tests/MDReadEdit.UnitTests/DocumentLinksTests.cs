using Xunit;

namespace MDReadEdit.UnitTests;

public sealed class DocumentLinksTests
{
    // Ausgangslage (Link, bewusster Klick) → erwartete Aktion.
    public static TheoryData<string, bool, string> Links => new()
    {
        { "file:///C:/test.exe", true, nameof(LinkAction.Block) },
        { "file:///C:/test.cmd", true, nameof(LinkAction.Block) },
        { "file:///C:/test.lnk", true, nameof(LinkAction.Block) },
        { "file:///C:/test.exe:bild.png", true, nameof(LinkAction.Block) },
        { "javascript:alert(1)", true, nameof(LinkAction.Block) },
        { "file://server.invalid/share/a.md", true, nameof(LinkAction.Block) },
        { "file:///C:/TEST.MD", true, nameof(LinkAction.Document) },
        { "file:///C:/Daten.json", true, nameof(LinkAction.Document) },
        { "file:///C:/Daten.json", false, nameof(LinkAction.Block) },
        { "https://example.com", false, nameof(LinkAction.Block) },
        { "https://example.com", true, nameof(LinkAction.Browser) }
    };

    [Theory(DisplayName = "Links öffnen nur nach bewusstem Klick; ausführbare, Skript- und Netzwerkziele bleiben gesperrt")]
    [MemberData(nameof(Links))]
    [Trait("Category", "Funktion:links")]
    public void LinkWirdEingeordnet(string link, bool bewusst, string erwartet)
    {
        Assert.Equal(erwartet, DocumentLinks.Classify(new Uri(link), bewusst).ToString());
    }

    [Fact(DisplayName = "Markdown-HTML wird bereinigt, README-Ausrichtung bleibt und Netzwerkbilder werden nicht geladen")]
    [Trait("Category", "Funktion:links")]
    public void AktiveInhalteWerdenEntfernt()
    {
        var renderer = new MarkdownDocumentRenderer(null, new Dictionary<string, Uri>(), "mdreadedit.invalid");
        var html = renderer.Render("<script>alert(1)</script><img src=\"x\" onerror=\"alert(1)\"><iframe src=\"https://example.com\"></iframe><p align=\"center\">Titel</p>");

        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("onerror", html);
        Assert.DoesNotContain("<iframe", html);
        Assert.Contains("align=\"center\"", html);
        Assert.DoesNotContain("src=", MarkdownDocumentRenderer.RewriteImageTag("<img src=\"%5c%5cserver.invalid%5cshare%5cx.png\">", AppContext.BaseDirectory));
    }

    [Fact(DisplayName = "Links in JSON-Texten folgen denselben Sicherheitsgrenzen wie Markdown")]
    [Trait("Category", "Funktion:links")]
    public void JsonTextLinksSindGesichert()
    {
        var renderer = new MarkdownDocumentRenderer(System.IO.Path.Combine(AppContext.BaseDirectory, "Daten.json"), new Dictionary<string, Uri>(), "mdreadedit.invalid");
        var html = renderer.RenderJsonText("[Info](Ziel.md) [Angriff](javascript:alert) [Netz](file://server.invalid/a.md) <script>test</script>");

        Assert.Contains("mdreadedit.invalid", html);
        Assert.DoesNotContain("href=\"javascript:", html);
        Assert.DoesNotContain("href=\"file:", html);
        Assert.DoesNotContain("<script>", html);
    }
}
