using System.IO;
using Xunit;

namespace MDReadEdit.UnitTests;

public sealed class LegacyDataMigrationTests
{
    [Fact(DisplayName = "Bisherige Einstellungen werden nach de.solvex.mdreadedit übernommen")]
    [Trait("Category", "Funktion:profil")]
    public void BisherigeEinstellungenWerdenUebernommen()
    {
        using var ordner = new TestOrdner();
        var legacy = ordner.Datei("MD ReadEdit");
        var target = ordner.Datei("de.solvex.mdreadedit");
        Directory.CreateDirectory(Path.Combine(legacy, "WebView2"));
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"theme\":\"light\"}");
        File.WriteAllText(Path.Combine(legacy, "WebView2", "Local State"), "x");

        Assert.Equal(target, LegacyDataMigration.Migrate(legacy, target));
        Assert.Equal("{\"theme\":\"light\"}", File.ReadAllText(Path.Combine(target, "settings.json")));
        Assert.True(File.Exists(Path.Combine(target, "WebView2", "Local State")));
        Assert.False(Directory.Exists(legacy));
    }

    [Fact(DisplayName = "Vorhandene neue Einstellungen bleiben unverändert")]
    [Trait("Category", "Funktion:profil")]
    public void VorhandeneNeueEinstellungenBleiben()
    {
        using var ordner = new TestOrdner();
        var legacy = ordner.Datei("MD ReadEdit");
        var target = ordner.Datei("de.solvex.mdreadedit");
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "alt");
        File.WriteAllText(Path.Combine(target, "settings.json"), "neu");

        Assert.Equal(target, LegacyDataMigration.Migrate(legacy, target));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(target, "settings.json")));
        Assert.Equal("alt", File.ReadAllText(Path.Combine(legacy, "settings.json")));
    }
}
