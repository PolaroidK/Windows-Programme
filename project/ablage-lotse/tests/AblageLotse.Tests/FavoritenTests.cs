using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Favoriten je Archiv.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "favoriten")]
public sealed class FavoritenTests
{
    [Fact(DisplayName = "Favoriten bleiben gespeichert, folgen Verschiebungen und schützen beschädigte Listen")]
    public Task FavoritenBleibenGespeichertFolgenVerschiebungenUndSchuetzenBeschaedigteListen()
    {
        var path = Path.Combine(NewDirectory("favorites"), "favorites.json"); var favorites = new Favorites(path);
        favorites.Set(["Radio/Grüße", "Radio/Datei.md", "Radio"], true);
        favorites.Follow([new("Radio/Grüße", "Knuddels/Neu")]);
        var loaded = new Favorites(path);
        Pruefe(loaded.Contains("Knuddels/Neu") && !loaded.Contains("Radio/Grüße") && loaded.Covers("Knuddels/Neu/Unter/Datei.md") && !loaded.Covers("Knuddels/Neues"));
        loaded.Follow([new("Radio", "Funk")]); Pruefe(loaded.Contains("Funk") && loaded.Contains("Funk/Datei.md"));
        loaded.Set(["Funk"], false); Pruefe(!new Favorites(path).Contains("Funk"));
        var files = new[] { new ArchiveFile("C:\\x\\Datei.md", "Funk/Datei.md", "Funk", 1, DateTime.UtcNow) };
        Pruefe(ArchiveBrowser.FavoriteEntries(files, ["Knuddels/Neu"], loaded).Select(e => e.Name).SequenceEqual(["Neu", "Datei.md"]));
        Pruefe(ArchiveBrowser.FavoriteEntries([], [], loaded).Count == 0);
        File.WriteAllText(path, "{kaputt"); var damaged = new Favorites(path);
        try { damaged.Set(["Radio"], true); throw new Exception("Beschädigte Liste überschrieben"); } catch (IOException) { }
        Pruefe(File.ReadAllText(path) == "{kaputt" && !damaged.Contains("Radio")); return Done();
    }
}
