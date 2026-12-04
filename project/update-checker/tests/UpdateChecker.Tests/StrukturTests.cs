using System.IO;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 1: Bereichseigene Eingaben und Trennung persönlicher Daten, soweit die Stammprüfung sie nicht abdeckt.</summary>
public sealed class StrukturTests
{
    /// <summary>project/update-checker/ im Repository-Stamm.</summary>
    private static string Bereich
    {
        get
        {
            var repository = new DirectoryInfo(AppContext.BaseDirectory);
            while (repository is not null && !Directory.Exists(Path.Combine(repository.FullName, "project", "update-checker"))) repository = repository.Parent;
            if (repository is null) throw new DirectoryNotFoundException("Repository-Stamm nicht gefunden.");
            return Path.Combine(repository.FullName, "project", "update-checker");
        }
    }

    [Theory(DisplayName = "Eingaben für Build, Setup, Logo und Vorschau liegen im Bereich")]
    [Trait("Category", "Grundlagen")]
    [InlineData("src/UpdateChecker/UpdateChecker.csproj")]
    [InlineData("tests/UpdateChecker.Tests/UpdateChecker.Tests.csproj")]
    [InlineData("src/UpdateChecker/Assets/updatechecker-mark.svg")]
    [InlineData("src/UpdateChecker/Assets/updatechecker-mark.ico")]
    [InlineData("installer/UpdateChecker.Installer.wixproj")]
    [InlineData("installer/Package.wxs")]
    [InlineData("docs/screenshots/update-checker.png")]
    [InlineData("global.json")]
    [InlineData("NuGet.Config")]
    public void EingabeLiegtVor(string relative)
    {
        Assert.True(File.Exists(Path.Combine(Bereich, relative)), $"Fehlende Projekteingabe: project/update-checker/{relative}");
    }

    [Fact(DisplayName = "Neben den Quellen liegen weder persönliche Einstellungen noch Token-Dateien")]
    [Trait("Category", "Grundlagen")]
    public void KeinePersoenlichenDatenNebenDenQuellen()
    {
        var gefunden = Directory.EnumerateFiles(Bereich, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) is "settings.json" or "solvex.token")
            .Select(path => Path.GetRelativePath(Bereich, path))
            .ToList();
        Assert.Empty(gefunden);
    }

    [Fact(DisplayName = "Build-Ausgaben liegen unter build/ und nicht in bin- oder obj-Ordnern neben den Quellen")]
    [Trait("Category", "Grundlagen")]
    public void KeineBuildAusgabenNebenDenQuellen()
    {
        var belegt = Directory.EnumerateDirectories(Bereich, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) is "bin" or "obj" && Directory.EnumerateFileSystemEntries(path).Any())
            .Select(path => Path.GetRelativePath(Bereich, path))
            .ToList();
        Assert.Empty(belegt);
    }
}
