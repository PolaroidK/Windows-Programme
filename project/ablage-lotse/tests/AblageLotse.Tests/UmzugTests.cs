using System.Text.Json;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Gespeicherte Ziele früherer Archivgliederungen ziehen beim Laden an den heutigen Ort um.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "archiv")]
public sealed class UmzugTests
{
    [Theory(DisplayName = "Umzugstabelle bildet frühere Ziele auf die heutige Gliederung ab")]
    // Heutige Gliederung mit Zugänge
    [InlineData("Persönliches/Wiederherstellungscodes.md", "Zugänge/Wiederherstellungscodes.md")]
    [InlineData("Persönliches/Belege", "Zugänge/Belege")]
    [InlineData("Android/Signierschlüssel", "Zugänge/Android-Signierung")]
    [InlineData("Android/Signierschlüssel/keystore.properties", "Zugänge/Android-Signierung/keystore.properties")]
    [InlineData("GitHub/Orvonkey Token Alex.txt", "Zugänge/GitHub-Token Orvonkey.txt")]
    [InlineData("Knuddels/Apple Dev ID.json", "Zugänge/Apple Dev ID.json")]
    [InlineData("Knuddels/FTP-Zugänge/ftp.md", "Zugänge/Knuddels-FTP.md")]
    [InlineData("Knuddels/FTP-Zugänge", "Zugänge")]
    [InlineData("Android/Allgemeine Prompts", "Android/Prompts")]
    [InlineData("Knuddels/Allgemeine-Prompts/Start.md", "Knuddels/Prompts/Start.md")]
    [InlineData("Knuddels/Hall-of-Games", "Knuddels/Hall of Games")]
    [InlineData("Knuddels/Hall-of-Games/Regeln.md", "Knuddels/Hall of Games/Regeln.md")]
    [InlineData("Knuddels/Hall-of-Games/Hall of Games Logo", "Knuddels/Hall of Games/Bilder")]
    [InlineData("Knuddels/Hall-of-Games/Hintergrund Channel/Abend.png", "Knuddels/Hall of Games/Bilder/Abend.png")]
    [InlineData("Knuddels/Hall-of-Games/Profilbild Bot", "Knuddels/Hall of Games/Bilder")]
    [InlineData("Knuddels/Hall-of-Games/Knuddel Memory Bilder", "Knuddels/Hall of Games/Bilder/Memory-Karten")]
    [InlineData("Knuddels/Hall-of-Games/Knuddel Vorlagen", "Knuddels/Hall of Games/Bilder/Knuddel-Figuren")]
    [InlineData("Knuddels/Hall-of-Games/Spiele Prompts (offen)", "Knuddels/Hall of Games/Spielideen")]
    [InlineData("Knuddels/MischWerk/MischWerk", "Knuddels/MischWerk/Bilder/Deko")]
    [InlineData("Knuddels/MischWerk/Platzhalter Homepage", "Knuddels/MischWerk/Bilder/Homepage-Platzhalter")]
    [InlineData("Knuddels/MischWerk/Banner.png", "Knuddels/MischWerk/Bilder/Banner.png")]
    [InlineData("Knuddels/MischWerk/Konzept.md", "Knuddels/MischWerk/Konzept.md")]
    [InlineData("Knuddels/OnlyMen/Assets", "Knuddels/OnlyMen/Bilder")]
    [InlineData("Knuddels/OnlyMen/Background", "Knuddels/OnlyMen/Bilder")]
    [InlineData("Knuddels/OnlyMen/Bot-Nick Bild", "Knuddels/OnlyMen/Bilder")]
    [InlineData("Radio/AutoDJ", "Radio")]
    [InlineData("Radio/AutoDJ/Hilfe.md", "Radio/Hilfe.md")]
    // Nummerierte Gliederung vor der Bereichsaufteilung, jeweils bis zum heutigen Ziel
    [InlineData("10-Daten/Zugangsdaten/Knuddels", "Zugänge")]
    [InlineData("10-Daten/Zugangsdaten/Knuddels/ftp.md", "Zugänge/Knuddels-FTP.md")]
    [InlineData("10-Daten/Signierschlüssel/Android", "Zugänge/Android-Signierung")]
    [InlineData("10-Daten", "Zugänge")]
    [InlineData("20-Wissen/Knuddels/Hall-of-Games", "Knuddels/Hall of Games")]
    [InlineData("20-Wissen/Radio/AutoDJ", "Radio")]
    [InlineData("30-Vorlagen/Knuddels/Allgemeine-Prompts", "Knuddels/Prompts")]
    [InlineData("00-Eingang", "Eingang")]
    [InlineData("90-Archiv/Alt", "Archiv/Alt")]
    // Unberührt bleibt, was nicht umgezogen ist; ähnliche Namen zählen nicht.
    [InlineData("Eingang", "Eingang")]
    [InlineData("Radio/AutoDJ-Notizen", "Radio/AutoDJ-Notizen")]
    [InlineData("Knuddels/Hall of Games/Bilder", "Knuddels/Hall of Games/Bilder")]
    public void UmzugstabelleBildetFruehereZieleAb(string saved, string expected) =>
        Assert.Equal(expected, ArchiveAreas.MigrateTarget(saved));

    [Theory(DisplayName = "Verschwundene Ziele fallen still auf den nächsten vorhandenen Elternordner zurück")]
    [InlineData("Knuddels/Hall-of-Games/Spiele Prompts (offen)", "Knuddels/Hall of Games")]
    [InlineData("Radio/Entfernt/Tief", "Radio")]
    [InlineData("Gibt-es-nicht/Ordner", "")]
    [InlineData("Persönliches", "Zugänge")]
    public void VerschwundeneZieleFallenZurueck(string saved, string expected)
    {
        var existing = new HashSet<string>(["Radio", "Knuddels", "Knuddels/Hall of Games", "Zugänge"], StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expected, ArchiveAreas.NearestExisting(saved, existing.Contains));
    }

    [Fact(DisplayName = "Gespeicherte Regeln und Favoriten ziehen beim Laden mit um")]
    public void GespeicherteRegelnUndFavoritenZiehenMitUm()
    {
        var profile = NewDirectory("move-profile");
        var rulesPath = Path.Combine(profile, "rules.json");
        File.WriteAllText(rulesPath, JsonSerializer.Serialize(new { SchemaVersion = 1, Rules = new[]
        {
            new SortRule { Match = "keystore", Area = "Android", Folder = "Signierschlüssel" },
            new SortRule { Match = "Memory", Area = "Knuddels", Folder = "Hall-of-Games/Knuddel Memory Bilder" },
        } }));
        var rules = new RuleEngine(); rules.Load(rulesPath);
        Pruefe(rules.Rules[0] is { Area: "Zugänge", Folder: "Android-Signierung" }, "Regelziel nicht umgezogen");
        Pruefe(rules.Rules[1] is { Area: "Knuddels", Folder: "Hall of Games/Bilder/Memory-Karten" }, "Regelziel nicht umgezogen");

        var favoritesPath = Path.Combine(profile, "favorites.json");
        File.WriteAllText(favoritesPath, JsonSerializer.Serialize(new { SchemaVersion = 1, Paths = new[] { "Persönliches/Wiederherstellungscodes.md", "Radio/AutoDJ", "Knuddels/MischWerk/Logo.png" } }));
        var favorites = new Favorites(favoritesPath);
        Pruefe(favorites.Contains("Zugänge/Wiederherstellungscodes.md") && favorites.Contains("Radio") && favorites.Contains("Knuddels/MischWerk/Bilder/Logo.png"), "Favoriten nicht umgezogen");
    }

    [Theory(DisplayName = "Kopien starten im geöffneten Themenordner, nie von selbst in Zugänge")]
    [InlineData("Knuddels/Radio", "Knuddels/Radio")]
    [InlineData("", "Eingang")]
    [InlineData("Zugänge", "Eingang")]
    [InlineData("zugänge/Android-Signierung", "Eingang")]
    public void KopienStartenImThemenordner(string current, string expected) =>
        Assert.Equal(expected, ArchiveAreas.CopyStartFolder(current));
}
