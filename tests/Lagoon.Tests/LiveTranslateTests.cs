using System;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>
/// The real-time translator core: sentence boundaries, language-pair choice,
/// cache and the segment model. Translation is per sentence, never per word.
/// </summary>
public class LiveTranslateTests
{
    [Theory]
    [InlineData("Привет, я хочу продать тебе эту ручку.", true)]
    [InlineData("Hello, I want to sell you this pen!", true)]
    [InlineData("Ты правда?", true)]
    [InlineData("Подожди…", true)]
    [InlineData("Привет, я хочу продать тебе эту ручку", false)]   // no full stop yet: the pause finishes it
    [InlineData("т. д.", false)]                                    // abbreviation, not a sentence end
    [InlineData("Mr.", false)]
    [InlineData("Встреча в 18.", false)]                            // a number with a dot is not an ending
    [InlineData("", false)]
    public void SentenceEndsAreRecognised(string chunk, bool ends) =>
        Assert.Equal(ends, LiveTranslate.EndsSentence(chunk));

    [Theory]
    // fixed pair is trusted as chosen
    [InlineData("Привет, как дела?", "ru", "de", "ru", "de")]
    [InlineData("Guten Tag, wie geht es?", "de", "ru", "de", "ru")]
    // auto: the endpoint detects, we pass "auto" through
    [InlineData("Привет, как дела?", "auto", "en", "auto", "en")]
    [InlineData("Привет, как дела?", "auto", "ja", "auto", "ja")]
    // auto but plainly already in the target language: flip across RU↔EN
    [InlineData("Hello, how are you?", "auto", "en", "en", "ru")]
    [InlineData("Привет, как дела?", "auto", "ru", "ru", "en")]
    public void PairResolutionFollowsTheChoice(string sentence, string from, string to,
                                                string wantFrom, string wantTo) =>
        Assert.Equal((wantFrom, wantTo), LiveTranslate.ResolvePair(sentence, from, to));

    [Theory]
    [InlineData("Привет.", "ru", "ru")]      // same language both sides
    [InlineData("12345", "auto", "en")]     // nothing to judge by
    [InlineData("Привет.", "xx", "en")]     // unknown source code
    public void UnusablePairsAreSkipped(string sentence, string from, string to) =>
        Assert.Null(LiveTranslate.ResolvePair(sentence, from, to));

    [Theory]
    [InlineData("auto", "", "", "auto", "en")]        // old auto migrates, flip keeps EN→RU
    [InlineData("ru-en", "", "", "ru", "en")]
    [InlineData("en-ru", "", "", "en", "ru")]
    [InlineData("auto", "de", "ja", "de", "ja")]      // a stored pair wins over the legacy value
    [InlineData("ru-en", "auto", "ko", "auto", "ko")]
    public void LegacyDirectionMigratesToAPair(string legacy, string from, string to,
                                               string wantFrom, string wantTo) =>
        Assert.Equal((wantFrom, wantTo), LiveTranslate.EffectivePair(legacy, from, to));

    [Theory]
    [InlineData("Привет, как дела?", "ru")]
    [InlineData("Привіт, як справи?", "uk")]
    [InlineData("Hello there", "en")]
    [InlineData("こんにちは", "ja")]
    [InlineData("안녕하세요", "ko")]
    [InlineData("123", null)]
    public void ScriptDetection(string text, string? code) =>
        Assert.Equal(code, LiveTranslate.DetectScriptLanguage(text));

    [Theory]
    [InlineData("Привет, я хочу продать тебе эту ручку.", true)]
    [InlineData("Да.", true)]
    [InlineData("Смотри https://example.com/page", false)]   // URLs stay as typed
    [InlineData("Пиши на user@example.com", false)]           // emails too
    [InlineData("C:\\Users\\me\\file.txt", false)]            // paths too
    [InlineData("123 456", false)]
    public void OnlyRealSentencesAreWorthTranslating(string sentence, bool worth) =>
        Assert.Equal(worth, LiveTranslate.WorthTranslatingSentence(sentence));

    [Theory]
    [InlineData("привет, как дела?", "hello, how are you?", "hello, how are you?")]
    [InlineData("Привет, как дела?", "hello, how are you?", "Hello, how are you?")]
    [InlineData("ПРИВЕТ!", "hello!", "HELLO!")]
    public void SentenceCaseShapeIsKept(string typed, string translation, string shown) =>
        Assert.Equal(shown, LiveTranslate.MatchSentenceCase(typed, translation));

    [Fact]
    public void CacheHitsAndNegativeMissesExpire()
    {
        var now = new DateTime(2026, 12, 12, 23, 0, 0, DateTimeKind.Utc);
        var cache = new LiveTranslateCache(now: () => now);
        Assert.Null(cache.Get("ru", "en", "Привет.", out bool miss));
        Assert.False(miss);
        cache.Put("ru", "en", "Привет.", "Hello.");
        Assert.Equal("Hello.", cache.Get("ru", "en", "привет.", out _));
        cache.PutMiss("ru", "en", "Пока.");
        Assert.Null(cache.Get("ru", "en", "Пока.", out miss));
        Assert.True(miss);                       // offline: do not retry yet
        now = now.AddMinutes(2);
        Assert.Null(cache.Get("ru", "en", "Пока.", out miss));
        Assert.False(miss);                      // a minute later the network may be back
    }

    private static LiveTranslateSegment Typed(string text)
    {
        var segment = new LiveTranslateSegment();
        foreach (var c in text) segment.Append(c);
        return segment;
    }

    [Fact]
    public void ASentenceTypedWhileTranslatingIsRetypedAfterTheTranslation()
    {
        var segment = Typed("Привет, я Питер. И я хочу");
        // the first sentence finished at ". "; the next one was being typed meanwhile
        var job = segment.CompleteChunk("ru", "en", endExclusive: 16)!;   // "Привет, я Питер."
        Assert.Equal("Привет, я Питер.", job.Text);
        var edit = segment.Apply(job, "Hello, I am Peter.")!.Value;
        Assert.Equal("Hello, I am Peter. И я хочу", segment.Text);
        Assert.Equal("Hello, I am Peter. И я хочу", edit.Retype);
        // the chunk still being typed moved with the replacement
        Assert.Equal(" И я хочу", segment.ChunkText);
    }

    [Fact]
    public void TwoSentencesApplyInOrderWithoutMixing()
    {
        var segment = Typed("Привет. Как дела? ");
        var first = segment.CompleteChunk("ru", "en", endExclusive: 7)!;
        var second = segment.CompleteChunk("ru", "en", endExclusive: 17)!;
        Assert.Equal("Привет.", first.Text);
        Assert.Equal("Как дела?", second.Text);
        segment.Apply(first, "Hello.");
        var edit = segment.Apply(second, "How are you?")!.Value;
        Assert.Equal("How are you? ", edit.Retype);
        Assert.Equal("Hello. How are you? ", segment.Text);
    }

    [Fact]
    public void BackspacingIntoASentenceCancelsItsReplacement()
    {
        var segment = Typed("Привет. ");
        var job = segment.CompleteChunk("ru", "en", endExclusive: 7)!;
        segment.Backspace();   // the space
        segment.Backspace();   // into the sentence
        Assert.True(job.Cancelled);
        Assert.Null(segment.Apply(job, "Hello."));
        Assert.Equal("Привет", segment.Text);
    }

    [Fact]
    public void ResetCancelsEverythingPending()
    {
        var segment = Typed("Привет. ");
        var job = segment.CompleteChunk("ru", "en", endExclusive: 7)!;
        segment.Reset();
        Assert.Null(segment.Apply(job, "Hello."));
        Assert.Equal("", segment.Text);
        Assert.Equal("", segment.ChunkText);
    }

    [Fact]
    public void SkippedChunksAreNotRetried()
    {
        var segment = Typed("https://example.com Привет. ");
        segment.SkipChunk(19);
        Assert.Equal(" Привет. ", segment.ChunkText);
        var job = segment.CompleteChunk("ru", "en", segment.Length - 1)!;
        Assert.Equal("Привет.", job.Text);
    }
}
