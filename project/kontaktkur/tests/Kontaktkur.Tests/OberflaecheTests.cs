using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kontaktkur.Tests.Hilfen;
using Kontaktkur.ViewModels;
using Xunit;

namespace Kontaktkur.Tests;

/// <summary>Stufe 3, Einheit oberflaeche: das Hauptmodell mit der Test-App als Handy; dazu die Vorschau auf Aufruf.</summary>
[Collection("WPF")]
public sealed class OberflaecheTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Fact(DisplayName = "Nach der Kopplung lädt das Programm alle Personen und schlägt Google als Zielkonto vor")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task LaedtNachKopplung() => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte()));
        var modell = aufbau.Modell;
        Assert.True(modell.Verbunden);
        Assert.Equal(5, modell.Personen.Count);
        Assert.Equal("com.google", modell.Zielkonto?.Schluessel?.Typ);
        Assert.DoesNotContain(modell.Zielkonten, k => k.Schluessel?.Typ == "com.whatsapp");
        // Dieter als zwei Personen und Anna mit Kopien in Google und im Gerät.
        Assert.Equal(2, modell.Dubletten.Count);
        Assert.Equal("Dubletten (2)", modell.DublettenTitel);
        Assert.Equal(0, modell.AnzahlAenderungen);
    });

    [Fact(DisplayName = "Suche und Kontofilter grenzen die Liste ein, die Auswahl zeigt je Konto einen Editor")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task SucheFilterUndEditor() => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte()));
        var modell = aufbau.Modell;
        modell.Suche = "anna";
        var anna = Assert.Single(modell.Personen);
        modell.Auswahl = anna;
        Assert.Equal(2, modell.Editoren.Count);
        modell.Suche = "";
        modell.Filterkonto = modell.Filter.Single(f => f.Schluessel?.Typ == "com.whatsapp");
        Assert.Equal("Clara Probe", Assert.Single(modell.Personen).Name);
        modell.Filterkonto = modell.Filter[0];
        modell.Auswahl = modell.Personen.Single(p => p.Name == "Clara Probe");
        Assert.False(modell.Editoren.Single(e => e.KontoText == "WhatsApp").Beschreibbar);
    });

    [Fact(DisplayName = "Bearbeiten im Editor merkt eine Änderung vor, Verwerfen stellt den gelesenen Stand her")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task BearbeitenUndVerwerfen() => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte()));
        var modell = aufbau.Modell;
        modell.Auswahl = modell.Personen.Single(p => p.Name == "Bernd Muster");
        var editor = Assert.Single(modell.Editoren);
        editor.Nachname.Wert = "Mustermann";
        Assert.Equal(1, modell.AnzahlAenderungen);
        modell.Verwerfen.Execute(null);
        Assert.Equal(0, modell.AnzahlAenderungen);
        Assert.Contains(modell.Personen, p => p.Name == "Bernd Muster");
    });

    [Fact(DisplayName = "Dublette zusammenführen, alle umziehen, Nummern vereinheitlichen und übertragen räumt das Handy auf")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task AufraeumenUndUebertragen() => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte()));
        var modell = aufbau.Modell;
        foreach (var dublette in modell.Dubletten.ToList()) modell.DubletteZusammenfuehren.Execute(dublette);
        Assert.Empty(modell.Dubletten);
        modell.AlleUmziehen.Execute(null);
        modell.NummernVereinheitlichen.Execute(null);
        Assert.True(modell.AnzahlAenderungen > 0);

        modell.Uebertragen.Execute(null);
        await WpfHost.Bis(() => aufbau.Fenster.Meldungen.Any(m => m.StartsWith("Fertig")) && !modell.Beschaeftigt, "Ende der Übertragung");

        Assert.NotNull(aufbau.Fenster.BestaetigterPlan);
        Assert.All(aufbau.App.Bestand, r => Assert.Contains(r.KontoTyp, new[] { "com.google", "com.whatsapp" }));
        Assert.Equal(4, aufbau.App.Bestand.Count(r => r.KontoTyp == "com.google"));
        Assert.All(aufbau.App.Bestand.SelectMany(r => r.Daten).Where(d => d.Mimetyp == Core.Kontakte.Mimetypen.Telefon),
            d => Assert.StartsWith("+49", d.Werte["data1"]));
        Assert.Single(modell.SicherungenListe);
        Assert.Equal(0, modell.AnzahlAenderungen);
        Assert.Equal(4, modell.Personen.Count);
    });

    [Fact(DisplayName = "Eine Sicherung stellt auf dem Handy gelöschte Kontakte wieder her")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task SicherungWiederherstellen() => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte()));
        var modell = aufbau.Modell;
        modell.Auswahl = modell.Personen.Single(p => p.Name == "Bernd Muster");
        modell.Editoren.Single().Loeschen.Execute(null);
        modell.Uebertragen.Execute(null);
        await WpfHost.Bis(() => aufbau.Fenster.Meldungen.Any(m => m.StartsWith("Fertig")) && !modell.Beschaeftigt, "Löschen auf dem Handy");
        Assert.DoesNotContain(modell.Personen, p => p.Name == "Bernd Muster");

        aufbau.Fenster.Meldungen.Clear();
        modell.Wiederherstellen.Execute(modell.SicherungenListe.Single());
        Assert.Equal(1, modell.AnzahlAenderungen);
        modell.Uebertragen.Execute(null);
        await WpfHost.Bis(() => aufbau.Fenster.Meldungen.Any(m => m.StartsWith("Fertig")) && !modell.Beschaeftigt, "Wiederherstellen auf dem Handy");
        Assert.Contains(modell.Personen, p => p.Name == "Bernd Muster");
    });

    [Fact(DisplayName = "Gruppen anlegen, umbenennen und löschen landet nach dem Übertragen so auf dem Handy")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task GruppenPflegen() => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte()));
        var modell = aufbau.Modell;
        Assert.False(modell.Gruppenliste.Single(g => g.Name == "Meine Kontakte").Veraenderbar);
        Assert.DoesNotContain(modell.Gruppenliste, g => g.Gruppe.SystemId == "Starred");

        modell.Gruppenkonto = modell.Zielkonten.Single(k => k.Schluessel?.Typ == "com.google");
        modell.NeueGruppe = "Verein";
        modell.GruppeAnlegen.Execute(null);
        Assert.Equal("Neu", modell.Gruppenliste.Single(g => g.Name == "Verein").Hinweis);
        modell.Gruppenliste.Single(g => g.Name == "Familie" && g.Konto.StartsWith("Google", StringComparison.Ordinal)).Name = "Verwandte";
        modell.GruppeLoeschen.Execute(modell.Gruppenliste.Single(g => g.Name == "Familie"));
        Assert.Equal(3, modell.AnzahlAenderungen);

        modell.Uebertragen.Execute(null);
        await WpfHost.Bis(() => aufbau.Fenster.Meldungen.Any(m => m.StartsWith("Fertig")) && !modell.Beschaeftigt, "Gruppen auf dem Handy");

        Assert.Equal(["Meine Kontakte", "Starred in Android", "Verein", "Verwandte"],
            aufbau.App.Gruppen.Select(g => g.SystemId == "Contacts" ? "Meine Kontakte" : g.Titel).Order());
        Assert.Equal(0, modell.AnzahlAenderungen);
    });

    [Fact(DisplayName = "Der Inhalt der gewählten Seite ist für Bedienungshilfen erreichbar, andere Seiten nicht")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task SeiteFuerBedienungshilfen() => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte()));
        var fenster = new MainWindow { DataContext = aufbau.Modell, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            fenster.Show();
            fenster.Navigation.SelectedIndex = 1;
            fenster.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var namen = new List<string>();
            void Sammeln(System.Windows.Automation.Peers.AutomationPeer peer)
            {
                // Wie UI Automation: ausgeblendete Elemente zählen nicht.
                if (peer is System.Windows.Automation.Peers.UIElementAutomationPeer { Owner.IsVisible: false }) return;
                namen.Add(peer.GetName());
                foreach (var kind in peer.GetChildren() ?? []) Sammeln(kind);
            }
            Sammeln(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(fenster));

            Assert.Contains("Gruppenliste", namen);
            Assert.Contains("Name der neuen Gruppe", namen);
            Assert.DoesNotContain("Kontaktliste", namen);

            // Listeneinträge tragen lesbare Namen statt Typnamen.
            namen.Clear();
            fenster.Navigation.SelectedIndex = 0;
            fenster.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Sammeln(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(fenster));
            Assert.Contains("Anna Beispiel", namen);
            Assert.DoesNotContain(namen, n => n.StartsWith("Kontaktkur.", StringComparison.Ordinal));
        }
        finally
        {
            fenster.Close();
        }
    });

    /// <summary>
    /// Nur auf ausdrücklichen Aufruf: rendert das echte Hauptfenster mit synthetischen Kontakten nach
    /// build/kontaktkur/<paramref name="name"/>.png; mit <paramref name="dialoge"/> zusätzlich Koppeln und Prüfen.
    /// </summary>
    internal Task Vorschau(string name, bool dunkel, int bereich, bool vorgemerkt = false, bool dialoge = false) => WpfHost.RunAsync(async () =>
    {
        await using var aufbau = await Aufbau.StartenAsync(_ordner, new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Vorschau()));
        var modell = aufbau.Modell;
        if (vorgemerkt) modell.DubletteZusammenfuehren.Execute(modell.Dubletten[0]);
        modell.Auswahl = modell.Personen.Single(p => p.Name == "Anna Beispiel");
        modell.Fenster = aufbau.Fenster;
        Kontaktkur.Styles.Erscheinungsbild.Anwenden(Application.Current, dunkel);
        try
        {
            await Aufnehmen(new MainWindow { DataContext = modell }, name, f => ((MainWindow)f).Navigation.SelectedIndex = bereich);
            if (!dialoge) return;
            await Aufnehmen(new Views.KoppelnFenster("kontaktkur://koppeln?beispiel", ["192.0.2.10:47215"]), $"{name}-koppeln");
            var stand = new Core.Kontakte.Arbeitsstand(Beispielkontakte.Stand());
            var dublette = new Core.Kontakte.DublettenSuche(new Core.Kontakte.Telefonnummern()).Suchen(stand)[0];
            new Core.Kontakte.Zusammenfuehrung(stand, new Core.Kontakte.Telefonnummern())
                .Zusammenfuehren([.. dublette.Personen.Select(p => p.Id)], Beispielkontakte.Google);
            await Aufnehmen(new Views.VorschauFenster(Core.Kontakte.Aenderungsplan.Erstellen(stand)), $"{name}-pruefen");
        }
        finally
        {
            Kontaktkur.Styles.Erscheinungsbild.Anwenden(Application.Current, dunkel: false);
        }
    });

    /// <summary>Zeigt ein Fenster außerhalb der Arbeitsfläche und speichert seinen Inhalt samt Hintergrund als PNG.</summary>
    private static async Task Aufnehmen(Window fenster, string name, Action<Window>? vorbereiten = null)
    {
        fenster.Left = -20000;
        fenster.Top = -20000;
        fenster.ShowActivated = false;
        fenster.ShowInTaskbar = false;
        fenster.WindowStartupLocation = WindowStartupLocation.Manual;
        try
        {
            fenster.Show();
            vorbereiten?.Invoke(fenster);
            fenster.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            // Die Wurzel der Fenstervorlage: Hintergrund und Inhalt samt Rand, ohne Titelleiste.
            var wurzel = (FrameworkElement)VisualTreeHelper.GetChild(fenster, 0);
            var bild = new RenderTargetBitmap((int)wurzel.ActualWidth, (int)wurzel.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bild.Render(wurzel);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bild));
            var ziel = Path.GetFullPath(Path.Combine(Bereich.Wurzel, "..", "..", "build", "kontaktkur", $"{name}.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(ziel)!);
            using var datei = new FileStream(ziel, FileMode.Create);
            png.Save(datei);
        }
        finally
        {
            fenster.Close();
        }
    }

    public void Dispose() => _ordner.Dispose();
}
