using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class T9Tests
{
    // a transposed pair, a missing letter and an extra letter are fixed
    // when exactly one dictionary word is that close
    [Theory]
    [InlineData("привте", false, "привет")]
    [InlineData("компютер", false, "компьютер")]
    [InlineData("привеет", false, "привет")]
    [InlineData("клавиаутра", false, "клавиатура")]
    [InlineData("widnows", true, "windows")]
    [InlineData("freind", true, "friend")]
    public void TyposAreFixed(string word, bool english, string expected) =>
        Assert.Equal(expected, LayoutSwitcher.FindTypoCorrection(word, english));

    // correct words, valid forms the dictionary bases lack, slang and
    // strong language are never "fixed" into something else
    [Theory]
    [InlineData("привет", false)]
    [InlineData("работу", false)]      // a valid form, not "работа" mistyped
    [InlineData("какая", false)]       // not "какао"
    [InlineData("такие", false)]
    [InlineData("хочешь", false)]
    [InlineData("мудак", false)]       // slang/strong language stays as written
    [InlineData("хуйня", false)]
    [InlineData("капец", false)]       // not "купец"
    [InlineData("фигня", false)]
    [InlineData("пацаны", false)]
    [InlineData("hello", true)]
    [InlineData("windows", true)]
    [InlineData("helo", true)]         // ambiguous: hero/help/hello/halo
    [InlineData("пк", false)]          // exceptions stay exceptions
    public void CorrectAndSlangWordsAreLeftAlone(string word, bool english) =>
        Assert.Null(LayoutSwitcher.FindTypoCorrection(word, english));

    [Fact]
    public void CorrectionKeepsTheCapitalLetter()
    {
        Assert.Equal("Привет", LayoutSwitcher.MatchCase("Привте", "привет"));
        Assert.Equal("привет", LayoutSwitcher.MatchCase("привте", "привет"));
    }

    [Fact]
    public void T9IsOffByDefault()
    {
        var settings = new Settings();
        Assert.False(settings.T9Enabled);
        Assert.True(settings.T9FixTypos);
        Assert.True(settings.T9Capitalize);
        Assert.True(settings.T9Period);
        Assert.True(settings.T9Spaces);
        Assert.True(settings.T9DoubleSpacePeriod);
        Assert.False(settings.T9Expanded);
    }
}
