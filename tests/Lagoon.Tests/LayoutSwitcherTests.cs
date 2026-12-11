using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class LayoutSwitcherTests
{
    // typed in the English layout, meant Russian
    [Theory]
    [InlineData("ghbdtn", "привет")]
    [InlineData("cgfcb,j", "спасибо")]
    [InlineData("gj;fkeqcnf", "пожалуйста")]
    [InlineData("rybuf", "книга")]       // not in the word list: the plausibility check catches it
    [InlineData("cnjk", "стол")]
    [InlineData("jryj", "окно")]
    public void RussianTypedInEnglishIsFixed(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: true));

    // typed in the Russian layout, meant English
    [Theory]
    [InlineData("руддщ", "hello")]
    [InlineData("еру", "the")]
    [InlineData("ерфтлы", "thanks")]
    [InlineData("сщьзгеук", "computer")]
    public void EnglishTypedInRussianIsFixed(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: false));

    // correct text is left alone
    [Theory]
    [InlineData("hello", "руддщ", true)]
    [InlineData("привет", "ghbdtn", false)]
    [InlineData("privet", "зкшмуе", true)]    // transliteration is not a layout mistake
    [InlineData("spasibo", "ызфышищ", true)]
    [InlineData("wasd", "цфыв", true)]        // game keys
    [InlineData("try", "екн", true)]
    [InlineData("fly", "адн", true)]
    [InlineData("rhythm", "крнерь", true)]
    [InlineData("туче", "next", false)]       // a real Russian word, not "next" mistyped
    [InlineData("работа", "hf,jnf", false)]
    [InlineData("work", "цщкл", true)]
    [InlineData("gg", "пп", true)]            // too short to judge
    public void CorrectTextIsLeftAlone(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));
}
