using Lagoon.Services;
using Xunit;

namespace Lagoon.Linux.Tests;

// Linux parity port of the Windows LayoutSwitcher dictionary tests for the
// classes morstq actually reported (Windows 2.20.5: "руку"; earlier:
// "почему"/"кик", "ок"/"оке", abbreviations). The full Windows theory set
// lives in ~/workspace/lagoon/tests; here the reported classes and their
// reverse directions are pinned so a Linux dictionary edit cannot regress
// them, and ordinary mistypings still convert.
public class LayoutSwitcherTests
{
    // "руку" reported 2026-12-15: inflected forms missing from the Russian
    // dictionary whose readings are English words really converted
    // ("руку" -> "here", "руки" -> "herb"); the whole рука/ручка paradigm
    // stays Russian and the reverse readings stay English.
    [Theory]
    [InlineData("рука", "herf")]
    [InlineData("руки", "herb")]
    [InlineData("руке", "hert")]
    [InlineData("руку", "here")]
    [InlineData("рукой", "herjq")]
    [InlineData("рукою", "herj.")]
    [InlineData("рукам", "herfv")]
    [InlineData("руками", "herfvb")]
    [InlineData("руках", "herf[")]
    [InlineData("ручка", "hexrf")]
    [InlineData("ручки", "hexrb")]
    [InlineData("ручке", "hexrt")]
    [InlineData("ручку", "hexre")]
    [InlineData("ручкой", "hexrjq")]
    [InlineData("ручкою", "hexrj.")]
    [InlineData("ручек", "hextr")]
    [InlineData("ручкам", "hexrfv")]
    [InlineData("ручками", "hexrfvb")]
    [InlineData("ручках", "hexrf[")]
    public void RukaParadigmStaysRussian(string typed, string candidate) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: false));

    // The reverse readings are English words typed correctly, never
    // "руку"/"руки" mistyped.
    [Theory]
    [InlineData("here", "руку")]
    [InlineData("herb", "руки")]
    public void HereAndHerbStayEnglish(string typed, string candidate) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: true));

    // Previously reported classes must not regress.
    [Theory]
    [InlineData("тгк", "nur", false)]
    [InlineData("нфт", "nat", false)]
    [InlineData("ещё", "tot", false)]
    [InlineData("ctrl", "секд", true)]   // key names stay as written
    [InlineData("почему", "gjxtve", false)]
    [InlineData("кик", "rbr", false)]
    [InlineData("ок", "jr", false)]
    [InlineData("оке", "jrt", false)]
    public void PreviouslyReportedWordsStayAsTyped(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    // The exception classes must not swallow real layout mistakes in the
    // reverse direction, and ordinary mistypings still convert both ways.
    [Theory]
    [InlineData("gjxtve", "почему", true)]
    [InlineData("rbr", "кик", true)]
    [InlineData("jrt", "оке", true)]
    [InlineData("ghbdtn", "привет", true)]
    [InlineData("руддщ", "hello", false)]
    public void RealMistypingsStillConvert(string typed, string candidate, bool typedEnglish) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    // 2.21.4: the shipped dictionary is the Windows ×4.26 list — 899,063
    // Russian forms + 87,950 English = 987,013, embedded and loadable.
    [Fact]
    public void DictionaryIsTheFullWindowsList()
    {
        Assert.Equal(987_013, LayoutSwitcher.DictionaryWordCount);
        Assert.True(LayoutSwitcher.IsDictionaryWord("руку", english: false));
        Assert.True(LayoutSwitcher.IsDictionaryWord("here", english: true));
    }
}
