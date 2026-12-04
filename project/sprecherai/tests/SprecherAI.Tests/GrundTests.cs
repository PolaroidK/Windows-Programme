using SprecherAI.Application;
using static SprecherAI.Tests.MainViewModelFixture;

namespace SprecherAI.Tests;

/// <summary>Grundtest (Stufe 2): Kernaktion „Sprache erzeugen“ gegen die simulierte ElevenLabs-Gegenstelle.</summary>
public sealed class GrundTests
{
    [Fact(DisplayName = "Sprache erzeugen liefert eine Vorschau, und nach dem Neustart bleiben Stimme, Modell, Aufnahme und Katalog ohne Netzabfrage erhalten")]
    [Trait("Category", "Grundtest")]
    public async Task ErzeugungUndNeustart()
    {
        await using var fixture = new MainViewModelFixture((_, _) => Task.FromResult(
            new VoicePage([Voice("a", "Anna", "news"), Voice("b", "Beate", "podcast")], null, 2)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices.Single(voice => voice.VoiceId == "b");
        fixture.Model.SelectedModelId = "eleven_v3";
        fixture.Model.GenerationText = "Synthetischer Testtext für den Grundtest.";
        fixture.Api.Generate = WriteSyntheticAudio;

        await ExecuteGenerationAsync(fixture.Model);

        Assert.Equal(1, fixture.Api.GenerationCalls);
        Assert.Equal("Synthetischer Testtext für den Grundtest.", fixture.Api.LastGeneratedText);
        Assert.True(fixture.Model.HasPreview);
        Assert.True(fixture.Model.CanExport);
        Assert.Equal("Dauer: 03:27", fixture.Model.AudioDurationText);
        Assert.Contains("Vorschau bereit", fixture.Model.Status);
        var recording = fixture.Model.PreviewFile!;
        await fixture.Model.FlushPreferencesAsync();

        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);

        Assert.Single(fixture.Api.Tokens);
        Assert.Contains("lokal geladen", restarted.VoiceSearchStatus);
        Assert.Equal("b", restarted.SelectedVoice?.VoiceId);
        Assert.Equal("eleven_v3", restarted.SelectedModelId);
        Assert.True(File.Exists(recording));
        restarted.SelectedVoicePurpose = "Podcasts";
        Assert.Contains("Podcasts", Assert.Single(restarted.Voices).DisplayName);
    }
}
