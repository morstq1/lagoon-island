using System.Text;

namespace Lagoon.Services;

/// <summary>
/// Real-time translator core: the pure logic behind "type and it translates as you go".
/// Translation happens per SENTENCE, never per word — word-by-word gave word salad with
/// the direction flipping inside one sentence. The keyboard hook (LayoutSwitcher) feeds
/// typed characters into a <see cref="LiveTranslateSegment"/>; a finished sentence
/// (terminal punctuation + space, a short pause in typing, or a long chunk) becomes a
/// job, a single worker translates jobs in order (cache first, network second) and each
/// finished job is applied to the segment model, which says exactly how many backspaces
/// and what retype will put the screen text right — including anything typed while the
/// translation was in flight, so sentences never get mixed up.
/// </summary>
public static class LiveTranslate
{
    /// <summary>Legacy direction setting values (Settings.LiveTranslateDirection), migrated
    /// to the From/To pair by <see cref="EffectivePair"/>.</summary>
    public const string Auto = "auto", RuToEn = "ru-en", EnToRu = "en-ru";

    /// <summary>One language the translator can be set to. Name is the Russian UI string,
    /// localised through the usual language files.</summary>
    public sealed record Lang(string Code, string Name);

    /// <summary>Languages offered in the card — all supported by the translation endpoint.</summary>
    public static readonly IReadOnlyList<Lang> Languages =
    [
        new("ru", "Русский"), new("en", "Английский"), new("uk", "Украинский"),
        new("de", "Немецкий"), new("fr", "Французский"), new("es", "Испанский"),
        new("pt", "Португальский"), new("it", "Итальянский"), new("zh-CN", "Китайский"),
        new("ja", "Японский"), new("ko", "Корейский"), new("ar", "Арабский"),
        new("tr", "Турецкий"), new("pl", "Польский"), new("nl", "Нидерландский"),
        new("hi", "Хинди"),
    ];

    public static bool IsLanguage(string? code) => Languages.Any(l => l.Code == code);

    /// <summary>
    /// The configured pair, migrating the old three-way direction setting: a stored
    /// From/To wins, otherwise "ru-en"/"en-ru" map directly and old "auto" becomes
    /// auto-detect into English (with the flip in <see cref="ResolvePair"/> keeping
    /// English text going to Russian, as before).
    /// </summary>
    public static (string From, string To) EffectivePair(string? legacyDirection, string? from, string? to)
    {
        if ((from == Auto || IsLanguage(from)) && IsLanguage(to)) return (from!, to!);
        return legacyDirection switch
        {
            RuToEn => ("ru", "en"),
            EnToRu => ("en", "ru"),
            _ => (Auto, "en"),
        };
    }

    /// <summary>
    /// Which way one sentence goes under the chosen pair. A fixed source is trusted as
    /// chosen. Auto lets the endpoint detect the language ("auto" is passed through),
    /// except when the sentence is plainly already in the target language by script —
    /// then it flips to the other side of the old RU↔EN pair instead of coming back
    /// unchanged. Null = do not translate.
    /// </summary>
    public static (string From, string To)? ResolvePair(string sentence, string fromSetting, string toSetting)
    {
        string to = IsLanguage(toSetting) ? toSetting : "en";
        if (fromSetting != Auto)
        {
            if (!IsLanguage(fromSetting) || fromSetting == to) return null;
            return (fromSetting, to);
        }
        var detected = DetectScriptLanguage(sentence);
        if (detected == null) return null;
        if (detected == to) return (detected, to == "en" ? "ru" : "en");
        return (Auto, to);
    }

    /// <summary>Coarse language guess by script, only for the auto flip above and tests.
    /// Latin text counts as English here; the endpoint does the real detection.</summary>
    public static string? DetectScriptLanguage(string? text)
    {
        var counts = new Dictionary<string, int>();
        void Bump(string code) => counts[code] = counts.GetValueOrDefault(code) + 1;
        foreach (var c in text ?? "")
        {
            if (c is 'і' or 'ї' or 'є' or 'ґ' or 'І' or 'Ї' or 'Є' or 'Ґ') Bump("uk");
            else if (c is >= 'А' and <= 'я' or 'Ё' or 'ё') Bump("ru");
            else if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z') Bump("en");
            else if (c is >= '一' and <= '鿿') Bump("zh-CN");
            else if (c is >= '぀' and <= 'ヿ') Bump("ja");
            else if (c is >= '가' and <= '힣') Bump("ko");
            else if (c is >= '؀' and <= 'ۿ') Bump("ar");
            else if (c is >= 'ऀ' and <= 'ॿ') Bump("hi");
        }
        if (counts.Count == 0) return null;
        // Ukrainian letters are decisive even inside mostly-Russian-looking text
        if (counts.ContainsKey("uk")) return "uk";
        return counts.MaxBy(kv => kv.Value).Key;
    }

    /// <summary>Sentences worth a network round trip: real letters, and not code, a URL
    /// or an email — those stay exactly as typed.</summary>
    public static bool WorthTranslatingSentence(string sentence)
    {
        if (sentence.Count(char.IsLetter) < 2) return false;
        if (sentence.Contains("://") || sentence.Contains("www.", StringComparison.OrdinalIgnoreCase)
            || sentence.Contains('\\') || sentence.Contains('@'))
            return false;
        return true;
    }

    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "mr", "mrs", "ms", "dr", "prof", "etc", "vs", "т", "д", "п", "г", "стр", "рис",
        "см", "им", "ул", "пер", "обл", "руб", "коп", "др", "пр",
    };

    /// <summary>Does this chunk end a sentence? Terminal punctuation, optionally followed
    /// by a closing quote/bracket; abbreviations ("т. д.", "Mr.") do not end one.</summary>
    public static bool EndsSentence(string chunk)
    {
        var text = chunk.TrimEnd();
        while (text.Length > 0 && text[^1] is '"' or '»' or ')' or ']') text = text[..^1].TrimEnd();
        if (text.Length == 0 || text[^1] is not ('.' or '!' or '?' or '…')) return false;
        if (text[^1] == '.')
        {
            int i = text.Length - 2;
            while (i >= 0 && char.IsLetter(text[i])) i--;
            string lastWord = text[(i + 1)..^1];
            if (lastWord.Length <= 1 || Abbreviations.Contains(lastWord)) return false;
            if (i >= 0 && char.IsDigit(text[i])) return false;   // "3." in a list, a decimal tail
        }
        return true;
    }

    /// <summary>Keep the typed sentence's case shape: ALL CAPS stays caps, a capital
    /// first letter stays capital (the endpoint usually preserves both already).</summary>
    public static string MatchSentenceCase(string typed, string translation)
    {
        if (translation.Length == 0) return translation;
        var letters = typed.Where(char.IsLetter).ToArray();
        if (letters.Length > 1 && letters.All(char.IsUpper)) return translation.ToUpperInvariant();
        if (typed.Length > 0 && char.IsUpper(typed[0]) && char.IsLower(translation[0]))
            return char.ToUpperInvariant(translation[0]) + translation[1..];
        return translation;
    }
}

/// <summary>
/// Sentence translation cache with a negative side: a sentence the network failed on is
/// not retried for a minute, so a dead connection never spams requests or toasts —
/// the text simply stays as typed.
/// </summary>
public sealed class LiveTranslateCache
{
    private readonly Dictionary<string, string> _hits = new();
    private readonly Dictionary<string, DateTime> _misses = new();
    private readonly int _capacity;
    private readonly Func<DateTime> _now;

    public LiveTranslateCache(int capacity = 500, Func<DateTime>? now = null)
    {
        _capacity = capacity;
        _now = now ?? (() => DateTime.UtcNow);
    }

    private static string Key(string from, string to, string text) =>
        from + ">" + to + ":" + text.ToLowerInvariant();

    /// <summary>The cached translation, or null. <paramref name="knownMiss"/> = recently failed, skip the network.</summary>
    public string? Get(string from, string to, string text, out bool knownMiss)
    {
        var key = Key(from, to, text);
        knownMiss = _misses.TryGetValue(key, out var until) && until > _now();
        return _hits.TryGetValue(key, out var hit) ? hit : null;
    }

    public void Put(string from, string to, string text, string translation)
    {
        if (_hits.Count >= _capacity) _hits.Clear();   // simple bound: start over, sentences re-cache fast
        _hits[Key(from, to, text)] = translation;
        _misses.Remove(Key(from, to, text));
    }

    public void PutMiss(string from, string to, string text) =>
        _misses[Key(from, to, text)] = _now().AddMinutes(1);
}

/// <summary>One finished sentence waiting for (or holding) its translation.</summary>
public sealed class LiveTranslateJob
{
    internal LiveTranslateJob(int start, string text, string from, string to)
    {
        Start = start;
        Text = text;
        From = from;
        To = to;
    }

    /// <summary>Where the sentence sits in the segment text; moves when an earlier job is applied.</summary>
    public int Start { get; internal set; }
    public string Text { get; }
    public string From { get; }
    public string To { get; }
    /// <summary>Set when the user backspaced into the sentence or the segment was reset: never apply.</summary>
    public bool Cancelled { get; internal set; }
}

/// <summary>
/// The replaceable tail of what the user typed since the segment started (focus
/// change, Enter, navigation…). The hook appends every typed character; the chunk
/// from <see cref="ChunkStart"/> is the sentence still being typed. Completing a
/// chunk marks it as a job; applying a job rewrites the model and reports the
/// physical edit: backspace this many characters, then type this text — which
/// retypes the translation plus everything typed after it, in order.
/// </summary>
public sealed class LiveTranslateSegment
{
    private readonly StringBuilder _text = new();
    private readonly List<LiveTranslateJob> _jobs = new();
    private int _chunkStart;

    public string Text => _text.ToString();
    public int Length => _text.Length;
    public IReadOnlyList<LiveTranslateJob> Jobs => _jobs;
    public bool HasPending => _jobs.Any(j => !j.Cancelled);

    /// <summary>The sentence still being typed (everything after the last completed chunk).</summary>
    public string ChunkText => _text.ToString(_chunkStart, _text.Length - _chunkStart);

    public void Append(char c) => _text.Append(c);

    /// <summary>
    /// Mark the chunk up to <paramref name="endExclusive"/> as a finished sentence.
    /// Surrounding spaces stay outside the job, so they survive the replacement.
    /// </summary>
    public LiveTranslateJob? CompleteChunk(string from, string to, int endExclusive)
    {
        endExclusive = Math.Clamp(endExclusive, _chunkStart, _text.Length);
        int start = _chunkStart;
        while (start < endExclusive && _text[start] == ' ') start++;
        int end = endExclusive;
        while (end > start && _text[end - 1] == ' ') end--;
        _chunkStart = endExclusive;
        if (end <= start) return null;
        var job = new LiveTranslateJob(start, _text.ToString(start, end - start), from, to);
        _jobs.Add(job);
        return job;
    }

    /// <summary>Move past a chunk without translating it (code, a URL, nothing to translate).</summary>
    public void SkipChunk(int endExclusive) =>
        _chunkStart = Math.Clamp(endExclusive, _chunkStart, _text.Length);

    /// <summary>One backspace: shrink the model; jobs it eats into are cancelled.</summary>
    public void Backspace()
    {
        if (_text.Length == 0) return;
        _text.Length--;
        if (_chunkStart > _text.Length) _chunkStart = _text.Length;
        foreach (var job in _jobs)
            if (!job.Cancelled && _text.Length < job.Start + job.Text.Length)
                job.Cancelled = true;
    }

    /// <summary>Focus moved, Enter sent the text, navigation: nothing here may be replaced any more.</summary>
    public void Reset()
    {
        _text.Clear();
        _chunkStart = 0;
        foreach (var job in _jobs) job.Cancelled = true;
        _jobs.Clear();
    }

    /// <summary>
    /// Put a finished translation into the model. Returns the physical edit
    /// (backspaces from the caret, text to retype), or null when the job was
    /// cancelled or the text no longer matches — the screen stays as typed.
    /// </summary>
    public (int Backspaces, string Retype)? Apply(LiveTranslateJob job, string translation)
    {
        if (job.Cancelled) return null;
        if (job.Start + job.Text.Length > _text.Length) return null;
        if (_text.ToString(job.Start, job.Text.Length) != job.Text) return null;
        int backspaces = _text.Length - job.Start;
        _text.Remove(job.Start, job.Text.Length);
        _text.Insert(job.Start, translation);
        int delta = translation.Length - job.Text.Length;
        foreach (var other in _jobs)
            if (!ReferenceEquals(other, job) && other.Start > job.Start)
                other.Start += delta;
        if (_chunkStart > job.Start) _chunkStart += delta;
        job.Cancelled = true;   // applied: never again
        return (backspaces, _text.ToString(job.Start, _text.Length - job.Start));
    }
}
