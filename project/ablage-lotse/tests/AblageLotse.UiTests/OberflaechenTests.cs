using System.Windows.Threading;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AblageLotse.UiTests;

/// <summary>Kategorien der Teststufen, gleichlautend mit den Fachtests.</summary>
internal static class Kategorie
{
    public const string Name = "Category";
    public const string Grundtest = "Grundtest";
    public const string Oberflaeche = "Funktion:oberflaeche";
}

/// <summary>Stufe 2: Die echte Oberfläche startet unsichtbar, verbindet ein Archiv und zeigt die Übersicht mit gültigem Layout.</summary>
[Trait(Kategorie.Name, Kategorie.Grundtest)]
public sealed class OberflaechenGrundtest
{
    [Fact(DisplayName = "Hauptfenster startet, verbindet das Archiv und zeigt die Übersicht")]
    public Task HauptfensterStartet() => WpfHost.WithWindowAsync("dark", async window =>
    {
        var checks = new LayoutChecks(window);
        checks.Show("", null);
        Rendering.Prepare(window, 1360, 900);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        checks.CheckLayout();
    });
}

/// <summary>Nutzerwege der Oberfläche, jeweils mit eigenem synthetischem Archiv.</summary>
[Trait(Kategorie.Name, Kategorie.Oberflaeche)]
public sealed class OberflaechenTests
{
    [Fact(DisplayName = "Fenster, Dialoge, Import und Vorschau")]
    public Task Allgemein() => WpfHost.WithWindowAsync("dark", window => new GeneralTests(window).RunAsync());

    [Fact(DisplayName = "Dateiaktionen, Fassungen und Rücknahme")]
    public Task Dateiaktionen() => WpfHost.WithWindowAsync("dark", window => new FileActionTests(window).RunAsync());

    [Fact(DisplayName = "Eingang einsortieren und überwachte Ordner")]
    public Task Eingang() => WpfHost.WithWindowAsync("dark", window => new InboxTests(window).RunAsync());

    [Fact(DisplayName = "Internes und externes Drag-and-drop")]
    public Task DragAndDrop() => WpfHost.WithWindowAsync("dark", window => new DragDropTests(window).RunAsync());

    [Fact(DisplayName = "Verlauf, Suche und gelöschte Ablagen")]
    public Task Navigation() => WpfHost.WithWindowAsync("dark", window => new NavigationTests(window).RunAsync());

    [Fact(DisplayName = "Zugänge, Projektordner, Bildvorschläge und Namenshinweis")]
    public Task Helfer() => WpfHost.WithWindowAsync("dark", window => new HelferTests(window).RunAsync());

    /// <summary>Layout und Kontrast der dokumentierten Ansichten; mit ABLAGELOTSE_VORSCHAU entstehen daraus die Vorschaubilder.</summary>
    [Theory(DisplayName = "Ansicht hält Layout und Kontrast ein")]
    [InlineData("light", "light", "", null, false, false, null)]
    [InlineData("overview", "dark", "", null, false, false, null)]
    [InlineData("dark", "dark", "Knuddels/Radio/Sendung", "Sendungsplan-01.md", false, false, null)]
    [InlineData("compact", "dark", "Knuddels/Radio/Sendung", "Sendungsplan-01.md", true, false, null)]
    [InlineData("busy", "dark", "", null, true, true, null)]
    [InlineData("drag", "dark", "Knuddels/Radio", "Logo-Beispiel.png", false, false, "Gestaltung")]
    public Task Ansicht(string name, string theme, string folder, string? select, bool compact, bool busy, string? dropTarget) =>
        WpfHost.WithWindowAsync(theme, async window =>
        {
            var checks = new LayoutChecks(window);
            checks.Show(folder, select);
            int width = compact ? 980 : 1360, height = compact ? 650 : 900;
            checks.ShowBusy(busy);
            var content = Rendering.Prepare(window, width, height);
            checks.ShowDropTarget(dropTarget);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // Die eingebettete Vorschau lädt bewusst verzögert.
            if (select != null) { await Task.Delay(800); content.UpdateLayout(); }
            checks.CheckLayout();
            Rendering.Save(content, width, height, Testarchiv.ImagePath(window.SettingsStore.DirectoryPath, "ablagelotse-" + name));
        });
}
