using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Übernahme des Profils vom bisherigen Ordnernamen in den Ordner der Kennung de.solvex.ablagelotse.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "profil")]
public sealed class ProfilTests
{
    [Fact(DisplayName = "Bisheriges Profil wird übernommen und danach entfernt")]
    public Task BisherigesProfilWirdUebernommen()
    {
        var root = NewDirectory("profil-uebernahme");
        var legacy = Path.Combine(root, "AblageLotse");
        var target = Path.Combine(root, "de.solvex.ablagelotse");
        Directory.CreateDirectory(Path.Combine(legacy, "unter"));
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"theme\":\"dark\"}");
        File.WriteAllText(Path.Combine(legacy, "unter", "regeln.json"), "[]");
        Directory.CreateDirectory(target);

        Pruefe(LegacyDataMigration.Migrate(legacy, target) == target, "Neuer Ordner erwartet.");
        Pruefe(File.ReadAllText(Path.Combine(target, "settings.json")) == "{\"theme\":\"dark\"}", "Einstellungen fehlen.");
        Pruefe(File.Exists(Path.Combine(target, "unter", "regeln.json")), "Unterordner fehlt.");
        Pruefe(!Directory.Exists(legacy), "Bisheriger Ordner wurde nicht aufgeräumt.");
        return Done();
    }

    [Fact(DisplayName = "Vorhandenes neues Profil bleibt unverändert")]
    public Task VorhandenesNeuesProfilBleibt()
    {
        var root = NewDirectory("profil-vorhanden");
        var legacy = Path.Combine(root, "AblageLotse");
        var target = Path.Combine(root, "de.solvex.ablagelotse");
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "alt");
        File.WriteAllText(Path.Combine(target, "settings.json"), "neu");

        Pruefe(LegacyDataMigration.Migrate(legacy, target) == target);
        Pruefe(File.ReadAllText(Path.Combine(target, "settings.json")) == "neu", "Neues Profil wurde überschrieben.");
        Pruefe(File.ReadAllText(Path.Combine(legacy, "settings.json")) == "alt", "Bisheriges Profil wurde ohne Übernahme gelöscht.");
        Pruefe(LegacyDataMigration.Migrate(Path.Combine(root, "fehlt"), Path.Combine(root, "leer")) == Path.Combine(root, "leer"));
        return Done();
    }
}
