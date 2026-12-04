using SprecherAI.Engine.ElevenLabs;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

/// <summary>Übernahme von Datenordner und API-Schlüssel aus Version 1.0 in die Kennung de.solvex.sprecherai.</summary>
public sealed class KennungTests : IDisposable
{
    private readonly string root = TestOrdner.Neu("Kennung");

    [Fact(DisplayName = "Der Datenordner SprecherAI aus Version 1.0 wird nach de.solvex.sprecherai übernommen und danach entfernt")]
    [Trait("Category", "Grundlagen")]
    public void DefaultRoot_TakesOverLegacyProgramDataFolderAndRemovesIt()
    {
        var legacy = Path.Combine(root, "SprecherAI");
        var target = Path.Combine(root, "de.solvex.sprecherai");
        Directory.CreateDirectory(Path.Combine(legacy, "projects", "contributions"));
        File.WriteAllText(Path.Combine(legacy, "voice-favorites.json"), "[]");
        File.WriteAllText(Path.Combine(legacy, "projects", "contributions", "beitrag.json"), "{}");
        // Das Setup legt die neuen Ordner leer an; leere Ordner gelten nicht als vorhandene Daten.
        foreach (var name in new[] { "projects", "logs", "output" }) Directory.CreateDirectory(Path.Combine(target, name));

        Assert.Equal(target, ProgramDataPathProvider.DefaultRoot(root));
        Assert.Equal("[]", File.ReadAllText(Path.Combine(target, "voice-favorites.json")));
        Assert.True(File.Exists(Path.Combine(target, "projects", "contributions", "beitrag.json")));
        Assert.False(Directory.Exists(legacy));
    }

    [Fact(DisplayName = "Vorhandene Daten unter de.solvex.sprecherai werden nicht durch den alten Ordner ersetzt")]
    [Trait("Category", "Grundlagen")]
    public void DefaultRoot_KeepsExistingDataUnderIdentity()
    {
        var legacy = Path.Combine(root, "SprecherAI");
        var target = Path.Combine(root, "de.solvex.sprecherai");
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(legacy, "voice-favorites.json"), "alt");
        File.WriteAllText(Path.Combine(target, "voice-favorites.json"), "neu");

        Assert.Equal(target, ProgramDataPathProvider.DefaultRoot(root));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(target, "voice-favorites.json")));
        Assert.Equal("alt", File.ReadAllText(Path.Combine(legacy, "voice-favorites.json")));
    }

    [Fact(DisplayName = "Der API-Schlüssel wird aus dem alten Anmeldeinformationseintrag übernommen und dieser entfernt")]
    [Trait("Category", "Grundlagen")]
    public async Task ApiKeyStore_TakesOverLegacyCredentialAndRemovesIt()
    {
        // Eindeutige Testnamen; der echte Eintrag des Benutzers wird nicht berührt.
        var suffix = Guid.NewGuid().ToString("N");
        var target = "de.solvex.sprecherai.test." + suffix;
        var legacyTarget = "SprecherAI-Test:" + suffix;
        var legacyStore = new WindowsCredentialManagerApiKeyStore(legacyTarget, null);
        var store = new WindowsCredentialManagerApiKeyStore(target, legacyTarget);
        try
        {
            await legacyStore.SaveAsync("synthetischer-schlüssel", CancellationToken.None);

            Assert.Equal("synthetischer-schlüssel", await store.ReadAsync(CancellationToken.None));
            Assert.Null(await legacyStore.ReadAsync(CancellationToken.None));
            Assert.Equal("synthetischer-schlüssel", await new WindowsCredentialManagerApiKeyStore(target, null).ReadAsync(CancellationToken.None));

            await store.DeleteAsync(CancellationToken.None);
            Assert.Null(await store.ReadAsync(CancellationToken.None));
        }
        finally
        {
            await store.DeleteAsync(CancellationToken.None);
        }
    }

    [Fact(DisplayName = "Der User-Agent nennt Kennung und Version")]
    [Trait("Category", "Grundlagen")]
    public void UserAgent_UsesIdentityAndVersion()
    {
        Assert.StartsWith("de.solvex.sprecherai/", ElevenLabsApi.UserAgent, StringComparison.Ordinal);
        Assert.DoesNotContain("+", ElevenLabsApi.UserAgent, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
