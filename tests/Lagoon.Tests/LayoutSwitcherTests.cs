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
    [InlineData("xt", "че")]             // morstq's live examples: short words,
    [InlineData("nfv", "там")]           // words with ; (ж) inside, and пусть
    [InlineData("nj;t", "тоже")]
    [InlineData("ofc", "щас")]
    [InlineData(",ele", "буду")]         // frequent forms the dictionary lacks
    [InlineData("vjuen", "могут")]
    [InlineData("vt;le", "между")]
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
    // strong language and slang: the dictionaries do not carry them, and the
    // typed forms contain layout punctuation ([ , . ;) that used to score 0
    [InlineData(",kz", "бля")]
    [InlineData("yf[eq", "нахуй")]
    [InlineData("gj[eq", "похуй")]
    [InlineData("[eqyz", "хуйня")]
    [InlineData("gbpltw", "пиздец")]
    [InlineData("t,fnm", "ебать")]
    [InlineData("cerf", "сука")]
    [InlineData("velfr", "мудак")]
    [InlineData("pft,bcm", "заебись")]
    [InlineData("j[etyyj", "охуенно")]
    // everyday forms missing from the dictionary bases
    [InlineData("xj", "чо")]
    [InlineData("dfot", "ваще")]
    [InlineData("rfgtw", "капец")]
    [InlineData("nfrbt", "такие")]
    [InlineData("cnfhfz", "старая")]
    [InlineData("[jxtim", "хочешь")]
    // unknown word with layout punctuation inside: the punctuation penalty
    // alone (no dictionary, no mapped list) now catches it
    [InlineData("lj[jlbim", "доходишь")]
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
    [InlineData("агсл", "fuck")]         // strong language converts both ways
    [InlineData("ыер", "shit")]
    [InlineData("ишеср", "bitch")]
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
    [InlineData("don't", "вщтэе", true)]   // apostrophe is not a layout mistake
    [InlineData("o'clock", "щэсдщсл", true)]
    [InlineData("can't", "сфтэе", true)]
    public void CorrectTextIsLeftAlone(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    // abbreviations and slang written as-is: the other-layout reading is a
    // dictionary word ("пк" -> "gr", "тг" -> "nu", "вк" -> "dr") or the typed
    // form looks like gibberish ("впн", "pls"), but they must stay untouched
    [Theory]
    [InlineData("пк", "gr", false)]
    [InlineData("тг", "nu", false)]
    [InlineData("вк", "dr", false)]
    [InlineData("гг", "uu", false)]
    [InlineData("лол", "kjk", false)]
    [InlineData("кек", "rtr", false)]
    [InlineData("имхо", "bv[j", false)]
    [InlineData("дс", "lc", false)]
    [InlineData("впн", "dgy", false)]
    [InlineData("ии", "bb", false)]
    [InlineData("афк", "far", false)]
    [InlineData("vk", "мл", true)]
    [InlineData("pc", "зс", true)]
    [InlineData("tg", "еп", true)]
    [InlineData("pls", "зды", true)]
    [InlineData("wtf", "цеа", true)]
    [InlineData("afk", "фал", true)]
    [InlineData("dns", "вты", true)]
    public void AbbreviationsAreLeftAlone(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    // ...but "ds"/"yt" typed in English are "вы"/"не" in the wrong layout far
    // more often than Discord/YouTube, so those conversions still win
    [Theory]
    [InlineData("ds", "вы")]
    [InlineData("yt", "не")]
    [InlineData("tt", "ее")]
    public void CommonRussianWordsStillConvertFromEnglish(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: true));

    [Fact]
    public void UserExceptionWordsAreLeftAloneInBothLayouts()
    {
        try
        {
            // stored messy on purpose: normalisation trims, lower-cases, dedupes
            LayoutSwitcher.SetUserNeverConvert(new[] { "  DS ", "ds", "", "руддщ" });
            Assert.False(LayoutSwitcher.ShouldConvert("ds", "вы", typedEnglish: true));
            Assert.False(LayoutSwitcher.ShouldConvert("руддщ", "hello", typedEnglish: false));
            // ordinary conversion around the exceptions is untouched
            Assert.True(LayoutSwitcher.ShouldConvert("ghbdtn", "привет", typedEnglish: true));
        }
        finally
        {
            LayoutSwitcher.SetUserNeverConvert(Array.Empty<string>());
        }
        // and with the list cleared the same words convert again
        Assert.True(LayoutSwitcher.ShouldConvert("ds", "вы", typedEnglish: true));
    }

    [Fact]
    public void ExceptionWordNormalisation() =>
        Assert.Equal("пк", LayoutSwitcher.NormalizeNeverConvertWord("  ПК "));

    [Fact]
    public void BuiltInExceptionsCoverAbbreviations() =>
        Assert.True(LayoutSwitcher.BuiltInNeverConvertCount > 50,
            $"only {LayoutSwitcher.BuiltInNeverConvertCount} built-in exceptions");

    [Fact]
    public void BuiltInDictionaryIsLoaded() =>
        // ~146k Russian + ~86k English words in the embedded resource
        Assert.True(LayoutSwitcher.DictionaryWordCount > 200_000,
            $"dictionary has only {LayoutSwitcher.DictionaryWordCount} words");

    [Theory]
    // the packed (front-coded, sparse-index) dictionary answers exactly like
    // the unpacked word lists did: real words in, gibberish and the other
    // language's words out, including the very first and last entries
    [InlineData("клавиатура", false, true)]
    [InlineData("работа", false, true)]
    [InlineData("абажур", false, true)]       // first Russian entry
    [InlineData("ёршик", false, true)]        // last Russian entry
    [InlineData("ркф", false, false)]
    [InlineData("windows", false, false)]
    [InlineData("windows", true, true)]
    [InlineData("hello", true, true)]
    [InlineData("aa", true, true)]            // first English entry
    [InlineData("zzz", true, true)]           // last English entry
    [InlineData("qwertyuiop", true, false)]
    [InlineData("привет", true, false)]
    [InlineData("", true, false)]
    [InlineData("", false, false)]
    public void PackedDictionaryMembership(string word, bool english, bool expected) =>
        Assert.Equal(expected, LayoutSwitcher.IsDictionaryWord(word, english));
}
