using System.Text;

namespace Lagoon.Services;

/// <summary>
/// Real-time translator core: the pure logic behind "type and it translates as you go".
/// The keyboard hook (LayoutSwitcher) feeds typed characters into a
/// <see cref="LiveTranslateSegment"/>, completed words become jobs, a single worker
/// translates them in order (cache first, network second) and each finished job is
/// applied to the segment model, which says exactly how many backspaces and what
/// retype will put the screen text right — including anything typed while the
/// translation was in flight, so words never get mixed up.
/// </summary>
public static class LiveTranslate
{
    /// <summary>Direction setting values stored in Settings.LiveTranslateDirection.</summary>
    public const string Auto = "auto", RuToEn = "ru-en", EnToRu = "en-ru";

    /// <summary>
    /// Which way one word goes under the chosen setting. Auto judges by the word's
    /// script (Cyrillic → English, Latin → Russian), which is the reliable default:
    /// a fixed direction silently skips words typed in the other language, auto
    /// never does. Null = do not translate this word.
    /// </summary>
    public static (string From, string To)? DirectionFor(string word, string? setting)
    {
        var detected = TranslateDirection.Detect(word);
        if (detected == null) return null;
        return setting switch
        {
            RuToEn => detected.Value.From == "ru" ? ("ru", "en") : null,
            EnToRu => detected.Value.From == "en" ? ("en", "ru") : null,
            _ => detected,
        };
    }

    /// <summary>Words worth a network round trip: at least two letters, no mixed case (names, camelCase).</summary>
    public static bool WorthTranslating(string word)
    {
        if (word.Length < 2) return false;
        if (LayoutSwitcher.HasMixedCase(word)) return false;
        return word.All(char.IsLetter);
    }

    /// <summary>Keep the typed word's case shape on its translation: Word → Word, WORD → WORD.</summary>
    public static string MatchCase(string typed, string translation)
    {
        if (translation.Length == 0) return translation;
        if (LayoutSwitcher.IsAllCaps(typed)) return translation.ToUpperInvariant();
        return LayoutSwitcher.MatchCase(typed, translation);
    }
}

/// <summary>
/// Word translation cache with a negative side: a word the network failed on is
/// not retried for a minute, so a dead connection never spams requests or toasts —
/// the text simply stays as typed.
/// </summary>
public sealed class LiveTranslateCache
{
    private readonly Dictionary<string, string> _hits = new();
    private readonly Dictionary<string, DateTime> _misses = new();
    private readonly int _capacity;
    private readonly Func<DateTime> _now;

    public LiveTranslateCache(int capacity = 2000, Func<DateTime>? now = null)
    {
        _capacity = capacity;
        _now = now ?? (() => DateTime.UtcNow);
    }

    private static string Key(string from, string to, string word) =>
        from + ">" + to + ":" + word.ToLowerInvariant();

    /// <summary>The cached translation, or null. <paramref name="knownMiss"/> = recently failed, skip the network.</summary>
    public string? Get(string from, string to, string word, out bool knownMiss)
    {
        var key = Key(from, to, word);
        knownMiss = _misses.TryGetValue(key, out var until) && until > _now();
        return _hits.TryGetValue(key, out var hit) ? hit : null;
    }

    public void Put(string from, string to, string word, string translation)
    {
        if (_hits.Count >= _capacity) _hits.Clear();   // simple bound: start over, words re-cache fast
        _hits[Key(from, to, word)] = translation;
        _misses.Remove(Key(from, to, word));
    }

    public void PutMiss(string from, string to, string word) =>
        _misses[Key(from, to, word)] = _now().AddMinutes(1);
}

/// <summary>One completed word waiting for (or holding) its translation.</summary>
public sealed class LiveTranslateJob
{
    internal LiveTranslateJob(int start, string word, string from, string to)
    {
        Start = start;
        Word = word;
        From = from;
        To = to;
    }

    /// <summary>Where the word sits in the segment text; moves when an earlier job is applied.</summary>
    public int Start { get; internal set; }
    public string Word { get; }
    public string From { get; }
    public string To { get; }
    /// <summary>Set when the user backspaced into the word or the segment was reset: never apply.</summary>
    public bool Cancelled { get; internal set; }
}

/// <summary>
/// The replaceable tail of what the user typed since the segment started (focus
/// change, Enter, navigation…). The hook appends every typed character; jobs mark
/// completed words inside it. Applying a job rewrites the model and reports the
/// physical edit: backspace this many characters, then type this text — which
/// retypes the translation plus everything typed after it, in order.
/// </summary>
public sealed class LiveTranslateSegment
{
    private readonly StringBuilder _text = new();
    private readonly List<LiveTranslateJob> _jobs = new();

    public string Text => _text.ToString();
    public IReadOnlyList<LiveTranslateJob> Jobs => _jobs;
    public bool HasPending => _jobs.Any(j => !j.Cancelled);

    public void Append(char c) => _text.Append(c);

    /// <summary>Mark the word that ends at the current end of the text (boundary already appended).</summary>
    public LiveTranslateJob? CompleteWord(string word, string from, string to, int boundaryLength)
    {
        int start = _text.Length - boundaryLength - word.Length;
        if (start < 0 || _text.ToString(start, word.Length) != word) return null;
        var job = new LiveTranslateJob(start, word, from, to);
        _jobs.Add(job);
        return job;
    }

    /// <summary>One backspace: shrink the model; jobs it eats into are cancelled.</summary>
    public void Backspace()
    {
        if (_text.Length == 0) return;
        _text.Length--;
        foreach (var job in _jobs)
            if (!job.Cancelled && _text.Length < job.Start + job.Word.Length)
                job.Cancelled = true;
    }

    /// <summary>Focus moved, Enter sent the text, navigation: nothing here may be replaced any more.</summary>
    public void Reset()
    {
        _text.Clear();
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
        if (job.Start + job.Word.Length > _text.Length) return null;
        if (_text.ToString(job.Start, job.Word.Length) != job.Word) return null;
        int backspaces = _text.Length - job.Start;
        _text.Remove(job.Start, job.Word.Length);
        _text.Insert(job.Start, translation);
        int delta = translation.Length - job.Word.Length;
        foreach (var other in _jobs)
            if (!ReferenceEquals(other, job) && other.Start > job.Start)
                other.Start += delta;
        job.Cancelled = true;   // applied: never again
        return (backspaces, _text.ToString(job.Start, _text.Length - job.Start));
    }
}
