using System;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>The real-time translator core: direction, cache and the segment model.</summary>
public class LiveTranslateTests
{
    [Theory]
    [InlineData("привет", "auto", "ru", "en")]
    [InlineData("hello", "auto", "en", "ru")]
    [InlineData("привет", "ru-en", "ru", "en")]
    [InlineData("hello", "en-ru", "en", "ru")]
    public void DirectionFollowsTheSetting(string word, string setting, string from, string to) =>
        Assert.Equal((from, to), LiveTranslate.DirectionFor(word, setting));

    [Theory]
    [InlineData("hello", "ru-en")]   // fixed direction: the other language is left alone
    [InlineData("привет", "en-ru")]
    [InlineData("123", "auto")]
    public void WrongLanguageWordsAreSkipped(string word, string setting) =>
        Assert.Null(LiveTranslate.DirectionFor(word, setting));

    [Theory]
    [InlineData("привет", true)]
    [InlineData("hello", true)]
    [InlineData("я", false)]
    [InlineData("iPhone", false)]
    [InlineData("hello,", false)]
    public void OnlyPlainWordsAreWorthTranslating(string word, bool worth) =>
        Assert.Equal(worth, LiveTranslate.WorthTranslating(word));

    [Theory]
    [InlineData("привет", "hello", "hello")]
    [InlineData("Привет", "hello", "Hello")]
    [InlineData("ПРИВЕТ", "hello", "HELLO")]
    public void CaseShapeIsKept(string typed, string translation, string shown) =>
        Assert.Equal(shown, LiveTranslate.MatchCase(typed, translation));

    [Fact]
    public void CacheHitsAndNegativeMissesExpire()
    {
        var now = new DateTime(2026, 12, 12, 23, 0, 0, DateTimeKind.Utc);
        var cache = new LiveTranslateCache(now: () => now);
        Assert.Null(cache.Get("ru", "en", "привет", out bool miss));
        Assert.False(miss);
        cache.Put("ru", "en", "привет", "hello");
        Assert.Equal("hello", cache.Get("ru", "en", "Привет", out _));
        cache.PutMiss("ru", "en", "пока");
        Assert.Null(cache.Get("ru", "en", "пока", out miss));
        Assert.True(miss);                       // offline: do not retry yet
        now = now.AddMinutes(2);
        Assert.Null(cache.Get("ru", "en", "пока", out miss));
        Assert.False(miss);                      // a minute later the network may be back
    }

    private static LiveTranslateSegment Typed(string text)
    {
        var segment = new LiveTranslateSegment();
        foreach (var c in text) segment.Append(c);
        return segment;
    }

    [Fact]
    public void AWordTypedWhileTranslatingIsRetypedAfterTheTranslation()
    {
        var segment = Typed("привет мир");
        // "привет" finished at the space; "мир" was typed while the network answered
        var job = segment.CompleteWord("привет", "ru", "en", boundaryLength: 4)!; // " мир" tail
        var edit = segment.Apply(job, "hello")!.Value;
        Assert.Equal(10, edit.Backspaces);              // "привет мир" whole tail
        Assert.Equal("hello мир", edit.Retype);
        Assert.Equal("hello мир", segment.Text);
    }

    [Fact]
    public void TwoWordsApplyInOrderWithoutMixing()
    {
        var segment = Typed("привет мир ");
        var first = segment.CompleteWord("привет", "ru", "en", boundaryLength: 5)!;  // " мир "
        var second = segment.CompleteWord("мир", "ru", "en", boundaryLength: 1)!;
        var edit1 = segment.Apply(first, "hello")!.Value;
        Assert.Equal("hello мир ", edit1.Retype);
        var edit2 = segment.Apply(second, "world")!.Value;
        Assert.Equal("world ", edit2.Retype);
        Assert.Equal("hello world ", segment.Text);
    }

    [Fact]
    public void BackspacingIntoAWordCancelsItsReplacement()
    {
        var segment = Typed("привет ");
        var job = segment.CompleteWord("привет", "ru", "en", boundaryLength: 1)!;
        segment.Backspace();   // the space
        segment.Backspace();   // into the word
        Assert.True(job.Cancelled);
        Assert.Null(segment.Apply(job, "hello"));
        Assert.Equal("приве", segment.Text);
    }

    [Fact]
    public void ResetCancelsEverythingPending()
    {
        var segment = Typed("привет ");
        var job = segment.CompleteWord("привет", "ru", "en", boundaryLength: 1)!;
        segment.Reset();
        Assert.Null(segment.Apply(job, "hello"));
        Assert.Equal("", segment.Text);
    }

    [Fact]
    public void PunctuationAfterTheWordSurvives()
    {
        var segment = Typed("hello, ");
        var job = segment.CompleteWord("hello", "en", "ru", boundaryLength: 2)!;   // ", "
        var edit = segment.Apply(job, "привет")!.Value;
        Assert.Equal("привет, ", edit.Retype);
    }
}
