using System.IO;
using System.Text;
using UpdateChecker.Models;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 1: Einstellungen, geschützte Anmeldung und Übernahme der Daten aus Version 1.0.</summary>
public sealed class GrundlagenTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Fact(DisplayName = "Einstellungen bleiben nach Speichern erhalten; beschädigte Datei liefert Standardwerte")]
    [Trait("Category", "Grundlagen")]
    public void EinstellungenBleibenErhalten()
    {
        var defaults = new AppSettings();
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Releases", "Android"), defaults.AndroidFolder);
        Assert.Equal("Solvex", defaults.PublisherIdFilter);

        var folder = _ordner.Folder("profil");
        new SettingsService(folder).Save(new AppSettings { AndroidFolder = @"D:\Pakete", AutoCheck = false });
        var loaded = new SettingsService(folder).Load();
        Assert.Equal(@"D:\Pakete", loaded.AndroidFolder);
        Assert.False(loaded.AutoCheck);

        File.WriteAllText(Path.Combine(folder, "settings.json"), "kaputt");
        Assert.True(new SettingsService(folder).Load().RememberLogin);
    }

    [Fact(DisplayName = "Gemerkte Anmeldung liegt nur DPAPI-verschlüsselt vor und lässt sich entfernen")]
    [Trait("Category", "Grundlagen")]
    public void AnmeldungIstGeschuetzt()
    {
        var folder = _ordner.Folder("profil");
        var settings = new SettingsService(folder);
        settings.Save(new AppSettings());
        settings.SaveRefreshToken("synthetic-dpapi-secret");

        Assert.Equal("synthetic-dpapi-secret", settings.LoadRefreshToken());
        Assert.DoesNotContain("synthetic-dpapi-secret", Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(folder, "solvex.token"))));
        Assert.DoesNotContain("synthetic-dpapi-secret", File.ReadAllText(Path.Combine(folder, "settings.json")));

        settings.ClearRefreshToken();
        Assert.Null(settings.LoadRefreshToken());

        File.WriteAllText(Path.Combine(folder, "solvex.token"), "kaputt");
        Assert.Null(settings.LoadRefreshToken());
    }

    [Fact(DisplayName = "Bisherige Einstellungen und Anmeldung werden übernommen und danach entfernt")]
    [Trait("Category", "Grundlagen")]
    public void UebernimmtEinstellungenUndAnmeldung()
    {
        var legacy = Path.Combine(_ordner.Root, "UpdateChecker");
        var legacyService = new SettingsService(legacy);
        legacyService.Save(new() { AutoCheck = false, AndroidFolder = @"D:\Apps" });
        legacyService.SaveRefreshToken("synthetische-anmeldung");

        var folder = SettingsService.DefaultFolder(_ordner.Root);

        Assert.Equal(Path.Combine(_ordner.Root, "de.solvex.updatechecker"), folder);
        Assert.False(Directory.Exists(legacy));
        var service = new SettingsService(folder);
        Assert.Equal(@"D:\Apps", service.Load().AndroidFolder);
        Assert.False(service.Load().AutoCheck);
        Assert.Equal("synthetische-anmeldung", service.LoadRefreshToken());
    }

    [Fact(DisplayName = "Vorhandene Daten unter der Kennung bleiben bei der Übernahme unverändert")]
    [Trait("Category", "Grundlagen")]
    public void BehaeltVorhandenenKennungsordner()
    {
        var legacy = Path.Combine(_ordner.Root, "UpdateChecker");
        var target = Path.Combine(_ordner.Root, "de.solvex.updatechecker");
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "alt");
        File.WriteAllText(Path.Combine(target, "settings.json"), "neu");

        Assert.Equal(target, SettingsService.DefaultFolder(_ordner.Root));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(target, "settings.json")));
        Assert.Equal("alt", File.ReadAllText(Path.Combine(legacy, "settings.json")));
    }

    public void Dispose() => _ordner.Dispose();
}
