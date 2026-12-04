using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Verlauf, Suche, Umbenennen sowie Löschen und Wiederherstellen von Ablagen.</summary>
internal sealed class NavigationTests(MainWindow window) : MainWindowDriver(window)
{
    private sealed class TestPresentationSource : PresentationSource
    {
        public override Visual RootVisual { get; set; } = null!;
        public override bool IsDisposed => false;
        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }
    public async Task RunAsync()
    {
        if (repository == null) throw new InvalidOperationException("Kein Testarchiv.");
        void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        Navigate("Knuddels/Radio/Sendung");
        Rendering.Prepare(main, 980, 650);
        FileGrid.SelectedIndex = 20;
        var selection = (ArchiveEntry)FileGrid.SelectedItem;
        var scroll = Descendants<ScrollViewer>(FileGrid).First(); scroll.ScrollToVerticalOffset(18); FileGrid.UpdateLayout();
        var offset = scroll.VerticalOffset;
        Navigate("Radio");
        var back = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.XButton1) { RoutedEvent = Mouse.PreviewMouseDownEvent };
        main.RaiseEvent(back);
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check(back.Handled && currentFolder == "Knuddels/Radio/Sendung" && (FileGrid.SelectedItem as ArchiveEntry)?.RelativePath == selection.RelativePath, "Maustaste Zurück stellt Ordner und Auswahl nicht wieder her.");
        Check(Math.Abs(Descendants<ScrollViewer>(FileGrid).First().VerticalOffset - offset) < 1, $"Scrollposition ging beim Zurückgehen verloren: {offset} → {Descendants<ScrollViewer>(FileGrid).First().VerticalOffset}.");
        await RefreshAndIndexAsync();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check(Math.Abs(Descendants<ScrollViewer>(FileGrid).First().VerticalOffset - offset) < 1, "Bestandsabgleich verändert die Scrollposition.");
        var forward = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.XButton2) { RoutedEvent = Mouse.PreviewMouseDownEvent };
        main.RaiseEvent(forward); Check(forward.Handled && currentFolder == "Radio", "Maustaste Vorwärts funktioniert nicht.");
        var keyBack = new KeyEventArgs(Keyboard.PrimaryDevice, new TestPresentationSource(), 0, Key.BrowserBack) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        main.RaiseEvent(keyBack); Check(keyBack.Handled && currentFolder == "Knuddels/Radio/Sendung", "Tastatur Zurück funktioniert nicht.");
        ForwardButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check(currentFolder == "Radio", "Vorwärtsbutton funktioniert nicht.");
        SearchBox.Text = "Nachschlagen";
        Check(FileGrid.Items.Cast<ArchiveEntry>().Any(e => e.Name == "SPCast-AutoDJ-Hilfe.md" && e.SearchHint.Contains("Inhalt:")), "Inhaltssuche findet den unbekannten Dateinamen nicht.");
        FileGrid.SelectedItem = FileGrid.Items.Cast<ArchiveEntry>().First(e => e.Name == "SPCast-AutoDJ-Hilfe.md");
        Navigate("Knuddels"); BackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(SearchBox.Text == "Nachschlagen" && selected?.Name == "SPCast-AutoDJ-Hilfe.md", "Suchbegriff oder ausgewählter Treffer ging verloren.");
        SearchHere.IsChecked = true; Navigate("Knuddels"); SearchHere.IsChecked = true; SearchBox.Text = "Nachschlagen";
        Check(FileGrid.Items.Count == 0, "Ordnersuche verlässt den gewählten Themenordner.");
        SearchHere.IsChecked = false; Check(FileGrid.Items.Count > 0, "Suche über die gesamte Ablage fehlt.");
        Navigate("Knuddels/Radio");
        PrepareFolderContext(FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.Name == "Gestaltung"));
        Check(RenameMenuItem.IsEnabled && NewFolderMenuItem.IsEnabled && ContextOpen.IsEnabled && SyncButton.Content is "Abgleichen", "Kontextaktionen oder Anmeldung fehlen.");
        var name = "Gestaltung Grüße " + Guid.NewGuid().ToString("N")[..8];
        rules.Remember("SynthetischesMerkwort", "Knuddels/Radio/Gestaltung");
        await RenameAsync("Knuddels/Radio/Gestaltung", name);
        Check(Directory.Exists(repository.Resolve("Knuddels/Radio/" + name)) && rules.Decide("SynthetischesMerkwort").Folder == "Radio/" + name, "Umbenennen führt die gemerkte Zuordnung nicht nach.");
        await RenameAsync("Knuddels/Radio/" + name, "Gestaltung");
        rules.Rules.RemoveAll(r => r.Match == "SynthetischesMerkwort"); session.SaveRules();
        var source = Path.Combine(settingsStore.DirectoryPath, "imports", "4711-" + Guid.NewGuid().ToString("N") + ".md");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        await File.WriteAllTextAsync(source, "Dieser Text enthält den SynthetischenLernbegriff für das Thema.");
        rules.Remember("SynthetischenLernbegriff", "Knuddels/Radio/Gestaltung"); Navigate("");
        await main.ImportAsync([source], false);
        Check(File.Exists(repository.Resolve("Knuddels/Radio/Gestaltung/" + Path.GetFileName(source))) && File.Exists(source), "Gelernte Inhaltszuordnung beim Import fehlt.");
        File.Delete(repository.Resolve("Knuddels/Radio/Gestaltung/" + Path.GetFileName(source)));
        rules.Rules.RemoveAll(r => r.Match == "SynthetischenLernbegriff"); session.SaveRules();
        await RefreshAndIndexAsync(); Navigate("");
        var area = "Papierkorb Grüße " + Guid.NewGuid().ToString("N")[..8];
        await CreateFolderAsync("", area);
        File.WriteAllText(repository.Resolve(area + "/Unbekannt.md"), "SynthetischerPapierkorbSuchbegriff");
        rules.Remember("SynthetischerPapierkorbSuchbegriff", area);
        rules.Rules.Add(new() { Name = "Vorher bewusst aus", Match = "PapierkorbAbsichtlichAus", Area = area, Enabled = false });
        rules.Remember("AnderesPapierkorbMerkwort", "Radio"); session.SaveRules();
        var unchangedPlan = repository.InspectAreaDeletion(area);
        using (var lockedRules = new FileStream(settingsStore.RulesPath(repository.Root), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { await DeleteCollectionAsync(unchangedPlan); throw new InvalidOperationException("Gesperrte Zuordnungsdatei wurde ignoriert."); }
            catch (InvalidOperationException ex) when (ex.Message.StartsWith("Unerwarteter Dialog im isolierten Test:", StringComparison.Ordinal)) { }
        }
        Check(Directory.Exists(repository.Resolve(area)) && rules.Decide("SynthetischerPapierkorbSuchbegriff").Area == area, "Speicherfehler hat die Ablage oder ihre Zuordnung entfernt.");
        using (var lockedSource = new FileStream(repository.Resolve(area + "/Unbekannt.md"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { await DeleteCollectionAsync(unchangedPlan); throw new InvalidOperationException("Gesperrte Ablage wurde ignoriert."); }
            catch (InvalidOperationException ex) when (ex.Message.StartsWith("Unerwarteter Dialog im isolierten Test:", StringComparison.Ordinal)) { }
        }
        var preservedRules = new RuleEngine(); preservedRules.Load(settingsStore.RulesPath(repository.Root));
        Check(Directory.Exists(repository.Resolve(area)) && preservedRules.Decide("SynthetischerPapierkorbSuchbegriff").Area == area, "Papierkorb-Fehler stellt die gespeicherte Zuordnung nicht wieder her.");
        await RefreshAndIndexAsync(); Navigate(area); Navigate("Radio"); Navigate("");
        SearchBox.Text = "SynthetischerPapierkorbSuchbegriff";
        Check(FileGrid.Items.Cast<ArchiveEntry>().Any(e => e.RelativePath.StartsWith(area + "/", StringComparison.Ordinal)), "Löschtest fehlt im Suchindex.");
        SearchBox.Text = "";
        var receipt = await DeleteCollectionAsync(repository.InspectAreaDeletion(area));
        bool restoredInApp = false;
        var restoredArea = area + " gerettet";
        try
        {
            Check(receipt != null && !repository.Areas.Contains(area), "Gelöschte Ablage bleibt in der Themenauswahl.");
            Check(rules.Decide("SynthetischerPapierkorbSuchbegriff").Area == "Eingang" && rules.Decide("AnderesPapierkorbMerkwort").Area == "Radio", "Löschen deaktiviert falsche oder keine Zuordnungen.");
            var saved = new RuleEngine(); saved.Load(settingsStore.RulesPath(repository.Root));
            Check(saved.Rules.Single(r => r.Match == "SynthetischerPapierkorbSuchbegriff").Enabled == false, "Deaktivierte Zuordnung wurde nicht gespeichert.");
            Check(!main.History.All.Any(v => v.Folder == area), "Verlauf verweist weiter auf gelöschte Ablage.");
            SearchBox.Text = "SynthetischerPapierkorbSuchbegriff";
            Check(FileGrid.Items.Count == 0, "Suchindex enthält gelöschte Inhalte.");
            var deleted = (await WindowsRecycleBin.ListAreasAsync(repository.Root)).Single(item => item.Name == area);
            Check(saved.Rules.Single(r => r.Match == "SynthetischerPapierkorbSuchbegriff").DeletionPause?.RecycledPath == deleted.Receipt.RecycledPath,
                "Gespeicherte Löschquittung passt nicht zum echten Papierkorbeintrag.");
            rules.Rules.Clear(); rules.Rules.AddRange(saved.Rules);
            Check(await RestoreCollectionAsync(deleted, restoredArea) == restoredArea, "Wiederherstellung aus dem Programm ist fehlgeschlagen.");
            restoredInApp = true;
            Check(currentFolder.Length == 0 && (FileGrid.SelectedItem as ArchiveEntry)?.RelativePath == restoredArea, "Wiederhergestellte Ablage wird nicht in der Übersicht ausgewählt.");
            var reloaded = new RuleEngine(); reloaded.Load(settingsStore.RulesPath(repository.Root));
            Check(reloaded.Decide("SynthetischerPapierkorbSuchbegriff").Area == restoredArea && !reloaded.Rules.Single(r => r.Match == "PapierkorbAbsichtlichAus").Enabled,
                "Wiederherstellung reaktiviert falsche Zuordnungen oder speichert den neuen Ablagenamen nicht.");
            rules.Rules.Clear(); rules.Rules.AddRange(reloaded.Rules);
            var nextImport = Path.Combine(settingsStore.DirectoryPath, "imports", "Wiederhergestellt-" + Guid.NewGuid().ToString("N") + ".md");
            File.WriteAllText(nextImport, "Neuer Inhalt mit SynthetischerPapierkorbSuchbegriff nach der Wiederherstellung.");
            await main.ImportAsync([nextImport], false);
            Check(File.Exists(repository.Resolve(restoredArea + "/" + Path.GetFileName(nextImport))) && File.Exists(nextImport), "Import nach Wiederherstellung verwendet die gespeicherte Zuordnung nicht.");
            File.Delete(repository.Resolve(restoredArea + "/" + Path.GetFileName(nextImport)));
            Check(!(await WindowsRecycleBin.ListAreasAsync(repository.Root)).Any(item => item.Name == area), "Wiederhergestellte Ablage bleibt in der Papierkorbliste.");
        }
        finally { if (!restoredInApp && receipt != null && !Directory.Exists(repository.Resolve(area)) && !Directory.Exists(repository.Resolve(restoredArea))) await WindowsRecycleBin.RestoreAsync(receipt); }
        await RefreshAndIndexAsync(); SearchBox.Text = "SynthetischerPapierkorbSuchbegriff";
        Check(repository.Areas.Contains(restoredArea) && FileGrid.Items.Count == 1, "Wiederhergestellte Ablage und Inhalte erscheinen nicht wieder.");
        // Ausschließlich die synthetisch angelegten Einträge aufräumen.
        File.Delete(repository.Resolve(restoredArea + "/Unbekannt.md")); File.Delete(repository.Resolve(restoredArea + "/.ablagelotse-folder")); Directory.Delete(repository.Resolve(restoredArea));
        rules.Rules.RemoveAll(r => r.Match is "SynthetischerPapierkorbSuchbegriff" or "AnderesPapierkorbMerkwort" or "PapierkorbAbsichtlichAus"); session.SaveRules();
        await RefreshAndIndexAsync(); Navigate("");

        var failedArea = "Speicherfehler Grüße " + Guid.NewGuid().ToString("N")[..8];
        await CreateFolderAsync("", failedArea);
        File.WriteAllText(repository.Resolve(failedArea + "/Original.txt"), "Synthetisches Original bleibt erhalten.");
        rules.Remember("SpeicherfehlerMerkbegriff", failedArea); session.SaveRules();
        var failedReceipt = await DeleteCollectionAsync(repository.InspectAreaDeletion(failedArea));
        try
        {
            var deleted = (await WindowsRecycleBin.ListAreasAsync(repository.Root)).Single(item => item.Name == failedArea);
            using (var lockedRules = new FileStream(settingsStore.RulesPath(repository.Root), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { await RestoreCollectionAsync(deleted, failedArea); throw new InvalidOperationException("Speicherfehler beim Reaktivieren wurde nicht gemeldet."); }
                catch (InvalidOperationException ex) when (ex.Message.StartsWith("Unerwarteter Dialog im isolierten Test:", StringComparison.Ordinal) && ex.Message.Contains("Ablage wurde wiederhergestellt")) { }
            }
            var unchangedRules = new RuleEngine(); unchangedRules.Load(settingsStore.RulesPath(repository.Root));
            Check(File.ReadAllText(repository.Resolve(failedArea + "/Original.txt")) == "Synthetisches Original bleibt erhalten." &&
                unchangedRules.Decide("SpeicherfehlerMerkbegriff").Area == "Eingang" && rules.Decide("SpeicherfehlerMerkbegriff").Area == "Eingang",
                "Speicherfehler verliert wiederhergestellte Inhalte oder behauptet eine gespeicherte Reaktivierung.");
        }
        finally
        {
            if (!Directory.Exists(repository.Resolve(failedArea)) && failedReceipt != null) await WindowsRecycleBin.RestoreAsync(failedReceipt);
            File.Delete(repository.Resolve(failedArea + "/Original.txt")); File.Delete(repository.Resolve(failedArea + "/.ablagelotse-folder")); Directory.Delete(repository.Resolve(failedArea));
            rules.Rules.RemoveAll(rule => rule.Match == "SpeicherfehlerMerkbegriff"); session.SaveRules();
        }
        await RefreshAndIndexAsync(); Navigate("");
    }
}
