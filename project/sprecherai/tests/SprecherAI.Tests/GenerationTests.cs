using SprecherAI.App.ViewModels;
using SprecherAI.Application;
using static SprecherAI.Tests.MainViewModelFixture;

namespace SprecherAI.Tests;

/// <summary>Einzelerzeugung im Hauptfenster: Bestätigung, Kostenschutz, Modellgrenzen, Abschnitte und Regieseiten.</summary>
public sealed class GenerationTests
{
    private static async Task<MainViewModelFixture> ReadyAsync()
    {
        var fixture = new MainViewModelFixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        fixture.Model.GenerationText = "Synthetischer Testtext.";
        fixture.Api.Generate = WriteSyntheticAudio;
        return fixture;
    }

    [Fact(DisplayName = "Neu erzeugen braucht eine Bestätigung; ein Fehler erhält die vorige Aufnahme, ein Erfolg legt eine neue Datei an")]
    [Trait("Category", "Funktion:erzeugung")]
    public async Task Regeneration_RequiresConfirmationAndNeverLosesPreviousAudio()
    {
        await using var fixture = await ReadyAsync();
        await ExecuteGenerationAsync(fixture.Model);
        var previousFile = fixture.Model.PreviewFile!;
        var previousBytes = await File.ReadAllBytesAsync(previousFile);
        Assert.Equal("Neu erzeugen", fixture.Model.GenerateButtonText);

        fixture.Model.GenerateCommand.Execute(null);
        fixture.Model.ConfirmRegeneration = () => false;
        fixture.Model.GenerateCommand.Execute(null);
        Assert.Equal(1, fixture.Api.GenerationCalls);
        Assert.Equal(previousFile, fixture.Model.PreviewFile);

        fixture.Model.ConfirmRegeneration = () => true;
        fixture.Api.Generate = _ => throw new HttpRequestException("Synthetischer Erzeugungsfehler");
        await ExecuteGenerationAsync(fixture.Model);
        Assert.Equal(2, fixture.Api.GenerationCalls);
        Assert.Equal(previousFile, fixture.Model.PreviewFile);
        Assert.Equal(previousBytes, await File.ReadAllBytesAsync(previousFile));
        Assert.Equal("Dauer: 03:27", fixture.Model.AudioDurationText);
        Assert.True(fixture.Model.CanExport);
        Assert.Contains("fehlgeschlagen", fixture.Model.Status);

        fixture.Api.Generate = WriteSyntheticAudio;
        await ExecuteGenerationAsync(fixture.Model);
        Assert.NotEqual(previousFile, fixture.Model.PreviewFile);
        Assert.True(File.Exists(previousFile));
        Assert.True(fixture.Model.HasPreview);
    }

    [Fact(DisplayName = "Eine nicht lesbare Audiodauer verwirft die erfolgreiche Erzeugung nicht")]
    [Trait("Category", "Funktion:erzeugung")]
    public async Task DurationFailure_DoesNotDeleteSuccessfulGeneration()
    {
        await using var fixture = await ReadyAsync();
        fixture.FailDuration = true;
        await ExecuteGenerationAsync(fixture.Model);
        Assert.True(fixture.Model.HasPreview);
        Assert.True(fixture.Model.CanExport);
        Assert.Equal("", fixture.Model.AudioDurationText);
        Assert.Contains("Audiodauer nicht verfügbar", fixture.Model.Status);
    }

    [Fact(DisplayName = "Ein Doppelklick startet keine zweite kostenpflichtige Anfrage")]
    [Trait("Category", "Funktion:erzeugung")]
    public async Task DoubleClick_DoesNotStartSecondPaidRequest()
    {
        await using var fixture = await ReadyAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Api.Generate = async path => { await gate.Task; return await WriteSyntheticAudio(path); };
        var generation = ExecuteGenerationAsync(fixture.Model);
        Assert.True(fixture.Model.IsProcessing);
        fixture.Model.GenerateCommand.Execute(null);
        Assert.Equal(1, fixture.Api.GenerationCalls);
        gate.SetResult();
        await generation;
        Assert.Equal(1, fixture.Api.GenerationCalls);
    }

    [Theory(DisplayName = "Modellgrenzen erhalten die volle Eingabe und senden höchstens eine Anfrage")]
    [Trait("Category", "Funktion:erzeugung")]
    [InlineData("eleven_v4", 10000, true)]
    [InlineData("eleven_v4", 10001, false)]
    [InlineData("eleven_v3", 5000, true)]
    [InlineData("eleven_v3", 5001, false)]
    [InlineData("eleven_v4_turbo", 3000, true)]
    [InlineData("eleven_v4_turbo", 3001, false)]
    public async Task ModelLimits_PreserveFullInputAndSendAtMostOneRequest(string modelId, int length, bool allowed)
    {
        await using var fixture = await ReadyAsync();
        fixture.Model.SelectedModelId = modelId;
        var text = "[sings] " + new string('ä', length - 8);
        fixture.Model.GenerationText = text;
        Assert.Equal(allowed, fixture.Model.CanGenerate);
        if (allowed) { await ExecuteGenerationAsync(fixture.Model); Assert.Equal(text, fixture.Api.LastGeneratedText); }
        else fixture.Model.GenerateCommand.Execute(null);
        Assert.Equal(allowed ? 1 : 0, fixture.Api.GenerationCalls);
        fixture.Model.SelectedModel = fixture.Model.Models.First(m => m.Id == "eleven_v3");
        Assert.Equal(text, fixture.Model.GenerationText);
        Assert.Equal(5000, fixture.Model.GenerationTextLimit);
        fixture.Model.SelectedModelId = "eleven_v4";
        Assert.Equal(10000, fixture.Model.GenerationTextLimit);
        Assert.Equal(text, fixture.Model.GenerationText);
    }

    [Fact(DisplayName = "Die Abschnittsteilung hält die Zeichengrenze ein, erhält Wörter und lehnt leere Texte und zu kleine Grenzen ab")]
    [Trait("Category", "Funktion:erzeugung")]
    public void TextSectioner_RespectsLimitsAndRejectsInvalidInput()
    {
        var text = string.Join(' ', Enumerable.Range(1, 720).Select(index => $"Wort{index}."));
        var sections = TextSectioner.Split(text, maximumCharacters: 300);
        Assert.True(sections.Count > 1);
        Assert.All(sections, section => Assert.InRange(section.Text.Length, 1, 300));
        Assert.Equal(text, string.Join(' ', sections.Select(section => section.Text)));
        Assert.Equal(Enumerable.Range(0, sections.Count), sections.Select(section => section.Index));
        Assert.Throws<ArgumentException>(() => TextSectioner.Split(""));
        Assert.Throws<ArgumentException>(() => TextSectioner.Split("   "));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextSectioner.Split("Text", maximumCharacters: 49));
    }

    [Fact(DisplayName = "Die Regieseiten erreichen jede Anweisung und passen die Seitengröße an")]
    [Trait("Category", "Funktion:erzeugung")]
    public async Task DirectionPagination_ReachesEveryInstructionAndAdaptsPageSize()
    {
        await using var fixture = new MainViewModelFixture((_, _) => Task.FromResult(new VoicePage([], null, 0)));
        foreach (var group in fixture.Model.DirectionGroups)
        {
            fixture.Model.SelectedDirectionGroup = group;
            fixture.Model.SetDirectionLayout(4, 2);
            var tags = new List<DirectionTag>();
            do
            {
                tags.AddRange(fixture.Model.VisibleDirectionTags);
                if (!fixture.Model.CanNextDirectionPage) break;
                fixture.Model.NextDirectionPageCommand.Execute(null);
            } while (true);
            Assert.Equal(group.Tags, tags);
            fixture.Model.SetDirectionLayout(8, 3);
            Assert.NotEmpty(fixture.Model.VisibleDirectionTags);
            while (fixture.Model.CanPreviousDirectionPage) fixture.Model.PreviousDirectionPageCommand.Execute(null);
            Assert.Equal(group.Tags[0], fixture.Model.VisibleDirectionTags[0]);
        }
    }
}
