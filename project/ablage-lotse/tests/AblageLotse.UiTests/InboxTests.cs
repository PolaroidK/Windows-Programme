using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Eingang einsortieren und überwachte Ordner.</summary>
internal sealed class InboxTests(MainWindow window) : MainWindowDriver(window)
{
    public async Task RunAsync()
    {
        if (repository == null || watched == null) throw new InvalidOperationException("Kein Testarchiv verbunden.");
        void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        var suffix = Guid.NewGuid().ToString("N")[..8];
        string P(string name) => "Eingang/" + name + " " + suffix;
        await File.WriteAllTextAsync(repository.Resolve(P("Rechnung") + ".md"), "Enthält EingangMerkwort" + suffix);
        await File.WriteAllTextAsync(repository.Resolve(P("Notiz") + ".md"), "Ohne Treffer");
        await File.WriteAllTextAsync(repository.Resolve(P("Zweite") + ".md"), "Späterer Begriff" + suffix);
        Directory.CreateDirectory(repository.Resolve(P("Bündel"))); await File.WriteAllTextAsync(repository.Resolve(P("Bündel") + "/Innen.md"), "zusammen");
        rules.Remember("EingangMerkwort" + suffix, "Persönliches/Belege " + suffix);
        await RefreshAndIndexAsync(); Navigate("Eingang");
        Check(SortInboxButton.Visibility == Visibility.Visible, "Einsortieren fehlt im Eingang.");
        var window = new InboxWindow(InboxEntries().Where(e => e.Name.Contains(suffix)), directories.Concat(areas), rules.Rules, searchIndex.TextFor);
        InboxRow Row(string name) => window.Rows.Single(r => r.Name.StartsWith(name));
        Check(Row("Rechnung").Target == "Persönliches/Belege " + suffix && Row("Notiz").Target == "" && window.Moves.Count == 1, "Vorschläge stammen nicht aus gemerkten Zuordnungen.");
        CaptureFrame(window, "Eingang", 1000, 600);
        Check(window.EntriesGrid.Columns[0].ActualWidth >= 200 && window.EntriesGrid.Columns[2].ActualWidth >= 200, "Namen oder Ziele sind im Eingang nicht lesbar.");
        window.EntriesGrid.SelectedItem = Row("Notiz"); window.Destination.Text = "Eingang"; window.Assign(); Check(Row("Notiz").Target == "", "Eingang gilt als Ziel.");
        window.Destination.Text = "Radio/Neu " + suffix; window.Keyword.Text = "Begriff" + suffix; window.Assign();
        Check(Row("Notiz").Target == "Radio/Neu " + suffix && Row("Zweite").Target == "Radio/Neu " + suffix && window.ChangedRules != null, "Gemerkter Begriff wirkt nicht sofort.");
        window.EntriesGrid.SelectedItems.Clear(); window.EntriesGrid.SelectedItem = Row("Bündel"); window.Destination.Text = "Radio/Neu " + suffix; window.Assign();
        Check(window.Moves.Count == 4 && window.AcceptButton.IsEnabled, "Einträge fehlen beim Einsortieren.");
        Directory.CreateDirectory(repository.Resolve("Radio/Neu " + suffix)); await File.WriteAllTextAsync(repository.Resolve("Radio/Neu " + suffix + "/Notiz " + suffix + ".md"), "Belegt");
        var moves = window.Moves; var changed = window.ChangedRules; window.Close();
        await main.Imports!.SortInboxAsync(moves, changed, false);
        Check(File.Exists(repository.Resolve("Persönliches/Belege " + suffix + "/Rechnung " + suffix + ".md")) && File.Exists(repository.Resolve("Radio/Neu " + suffix + "/Bündel " + suffix + "/Innen.md")), "Einsortieren legt Ziele oder Ordner falsch ab.");
        Check(File.Exists(repository.Resolve(P("Notiz") + ".md")) && await File.ReadAllTextAsync(repository.Resolve("Radio/Neu " + suffix + "/Notiz " + suffix + ".md")) == "Belegt", "Namenskonflikt überschreibt oder stoppt den Rest.");
        await UndoAsync(); Check(File.Exists(repository.Resolve(P("Rechnung") + ".md")) && File.Exists(repository.Resolve(P("Bündel") + "/Innen.md")), "Einsortieren lässt sich nicht rückgängig machen.");

        var folder = Path.Combine(settingsStore.DirectoryPath, "watch-" + suffix); Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "Bekannt.md"), "alt"); watched.Add(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "Download " + suffix + ".md"), "Neuer Download " + suffix); File.SetLastWriteTimeUtc(Path.Combine(folder, "Download " + suffix + ".md"), DateTime.UtcNow.AddMinutes(-1));
        await RefreshWatchedAsync();
        Check(newFiles.Single().Name == "Download " + suffix + ".md" && NewFilesButton.Visibility == Visibility.Visible, "Neue Datei wird nicht gemeldet.");
        Check(!files.Any(f => f.Name.StartsWith("Download " + suffix)), "Neue Datei wurde ohne Auftrag übernommen.");
        var dialog = new WatchedFoldersWindow(watched, newFiles); CaptureFrame(dialog, "Überwachte-Ordner", 820, 560);
        Check(dialog.Files.Columns[0].ActualWidth >= 220, "Dateinamen überwachter Ordner sind nicht lesbar.");
        Check(dialog.ImportButton.IsEnabled && dialog.ImportButton.Content is "1 Datei übernehmen", "Übernehmen fehlt."); dialog.Close();
        Navigate("Radio"); await main.Imports!.ImportWatchedAsync(newFiles, false); await RefreshWatchedAsync();
        Check(File.Exists(repository.Resolve("Eingang/Download " + suffix + ".md")) && File.Exists(Path.Combine(folder, "Download " + suffix + ".md")) && newFiles.Count == 0, "Übernahme verwendet das falsche Ziel oder verändert das Original.");
        watched.Remove(folder); await RefreshWatchedAsync();
        File.Delete(repository.Resolve("Eingang/Download " + suffix + ".md"));
        foreach (var name in new[] { "Rechnung", "Notiz", "Zweite" }) File.Delete(repository.Resolve(P(name) + ".md"));
        Directory.Delete(repository.Resolve(P("Bündel")), true); Directory.Delete(repository.Resolve("Radio/Neu " + suffix), true); Directory.Delete(repository.Resolve("Persönliches/Belege " + suffix));
        rules.Rules.RemoveAll(r => r.Match.EndsWith(suffix)); session.SaveRules(); undo.Clear();
        await RefreshAndIndexAsync(); Navigate("");
    }
}
