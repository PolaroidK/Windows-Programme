using Kontaktkur.Tests.Hilfen;
using Xunit;

namespace Kontaktkur.Tests;

/// <summary>Stufe 1: bereichseigene Eingaben sind vorhanden, neben den Quellen liegen keine privaten Daten oder Build-Ausgaben.</summary>
public sealed class StrukturTests
{
    [Theory(DisplayName = "Eingaben für Build, Installer, Logo, Vertrag und Vorschau liegen im Bereich")]
    [Trait("Category", "Grundlagen")]
    [InlineData("global.json")]
    [InlineData("NuGet.Config")]
    [InlineData("Directory.Build.props")]
    [InlineData("contracts/protokoll.json")]
    [InlineData("installer/Kontaktkur.Installer.wixproj")]
    [InlineData("installer/Package.wxs")]
    [InlineData("src/Kontaktkur/Assets/kontaktkur.svg")]
    [InlineData("src/Kontaktkur/Assets/kontaktkur.ico")]
    [InlineData("docs/screenshots/kontaktkur.png")]
    [InlineData("THIRD_PARTY_NOTICES.md")]
    public void EingabeVorhanden(string relativ) => Assert.True(File.Exists(Bereich.Datei(relativ)), relativ);

    [Fact(DisplayName = "Neben den Quellen liegen weder Kontaktdaten, Sicherungen noch Kopplungsschlüssel")]
    [Trait("Category", "Grundlagen")]
    public void KeinePrivatenDaten()
    {
        string[] verboten = ["*.vcf", "kopplungen.json", "*.pfx", "*.dpapi", "*.log"];
        var funde = verboten.SelectMany(muster => Directory.EnumerateFiles(Bereich.Wurzel, muster, SearchOption.AllDirectories)).ToList();
        Assert.Empty(funde);
    }

    [Fact(DisplayName = "Build-Ausgaben liegen unter build/ und nicht in bin- oder obj-Ordnern neben den Quellen")]
    [Trait("Category", "Grundlagen")]
    public void KeineBuildAusgabenImBereich()
    {
        var ordner = Directory.EnumerateDirectories(Bereich.Wurzel, "*", SearchOption.AllDirectories)
            .Where(d => Path.GetFileName(d) is "bin" or "obj").ToList();
        Assert.Empty(ordner);
    }
}
