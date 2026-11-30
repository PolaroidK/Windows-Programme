using SprecherAI.Application;

namespace SprecherAI.Tests;

public sealed class TextSectionerTests
{
    [Fact]
    public void Split_RespectsCharacterLimitAndPreservesWords()
    {
        var text = string.Join(' ', Enumerable.Range(1, 720).Select(index => $"Wort{index}."));

        var sections = TextSectioner.Split(text, maximumCharacters: 300);

        Assert.True(sections.Count > 1);
        Assert.All(sections, section => Assert.InRange(section.Text.Length, 1, 300));
        Assert.Equal(text, string.Join(' ', sections.Select(section => section.Text)));
        Assert.Equal(Enumerable.Range(0, sections.Count), sections.Select(section => section.Index));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Split_RejectsEmptyInput(string text)
    {
        Assert.Throws<ArgumentException>(() => TextSectioner.Split(text));
    }

    [Fact]
    public void Split_RejectsLimitsBelowMinimum()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TextSectioner.Split("Text", maximumCharacters: 49));
    }
}
