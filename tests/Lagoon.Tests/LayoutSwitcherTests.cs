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
    [InlineData("gecnm", "пусть")]
    [InlineData("ns", "ты")]             // two-letter words convert too
    [InlineData("rfr", "как")]
    [InlineData("xnj", "что")]
    // dictionary words: the typed form looks plausible, only the built-in
    // Russian dictionary (~146k words) knows the other reading is real
    [InlineData(",b,kbjntrf", "библиотека")]
    [InlineData("rkfdbfnehf", "клавиатура")]
    [InlineData("vjybnjh", "монитор")]
    [InlineData("fcnhjyjvbz", "астрономия")]
    [InlineData("[jkjlbkmybr", "холодильник")]
    public void RussianTypedInEnglishIsFixed(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: true));

    // typed in the Russian layout, meant English
    [Theory]
    [InlineData("руддщ", "hello")]
    [InlineData("еру", "the")]
    [InlineData("ерфтлы", "thanks")]
    [InlineData("сщьзгеук", "computer")]
    [InlineData("пп", "gg")]
    // dictionary words from the built-in English list (~86k with affix forms)
    [InlineData("цштвщцы", "windows")]
    [InlineData("лунищфкв", "keyboard")]
    [InlineData("вшсешщтфкн", "dictionary")]
    [InlineData("фыекщтщьн", "astronomy")]
    [InlineData("ше", "it")]             // two letters, known only via the dictionary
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
    [InlineData("acne", "фсту", true)]    // rare letter pair, but a real English word
    [InlineData("vs", "мы", true)]        // versus stays versus
    [InlineData("gg", "пп", true)]        // typed in English, stays English
    [InlineData("her", "рук", true)]      // both readings are real words: typed one wins
    [InlineData("bob", "ищи", true)]
    [InlineData("рук", "her", false)]
    [InlineData("ок", "jr", false)]       // slang, not "jr" mistyped
    [InlineData("ща", "of", false)]
    [InlineData("мда", "vlf", false)]
    [InlineData("dj", "во", true)]        // DJ stays DJ
    [InlineData("lol", "дщд", true)]
    [InlineData("keyboard", "лунищфкв", true)]
    [InlineData("библиотека", ",b,kbjntrf", false)]
    public void CorrectTextIsLeftAlone(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    [Fact]
    public void BuiltInDictionaryIsLoaded() =>
        // ~146k Russian + ~86k English words in the embedded resource
        Assert.True(LayoutSwitcher.DictionaryWordCount > 200_000,
            $"dictionary has only {LayoutSwitcher.DictionaryWordCount} words");
}
