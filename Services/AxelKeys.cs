namespace Lagoon.Services;

/// <summary>What an Axel Keys broadcast event means (wParam of "AxelKeys.Event.v1").</summary>
public enum AxelEvent
{
    Unknown,
    /// <summary>1: a typo was fixed.</summary>
    Typo,
    /// <summary>2: the layout was fixed.</summary>
    Layout,
    /// <summary>3: spacing was fixed.</summary>
    Spaces,
    /// <summary>4: something else was fixed.</summary>
    Other,
    /// <summary>10: Axel Keys is on (also the answer to a query while it works).</summary>
    On,
    /// <summary>11: Axel Keys is paused.</summary>
    Paused,
    /// <summary>12: Axel Keys is closing.</summary>
    Closing,
}

/// <summary>
/// The Axel Keys integration protocol (3.1.0): Axel Keys broadcasts a registered window
/// message when it fixes something — only the kind of fix travels, never the text — and
/// answers a broadcast query with its state. This file is the pure mapping and the state
/// the island keeps from those signals; the window plumbing lives in MainWindow.AxelKeys.
/// </summary>
public static class AxelKeys
{
    public const string EventMessageName = "AxelKeys.Event.v1";
    public const string QueryMessageName = "AxelKeys.Query.v1";

    public const string DownloadUrl = "https://github.com/axelsadovv/Axel-Keys/releases/latest/download/AxelKeysSetup.exe";
    public const string SiteUrl = "https://axelsadovv.github.io/axelkeys/";
    public const string TelegramUrl = "https://t.me/AxelTech9";
    public const string TikTokUrl = "https://www.tiktok.com/@axelsadov";

    public static AxelEvent Map(long wParam) => wParam switch
    {
        1 => AxelEvent.Typo,
        2 => AxelEvent.Layout,
        3 => AxelEvent.Spaces,
        4 => AxelEvent.Other,
        10 => AxelEvent.On,
        11 => AxelEvent.Paused,
        12 => AxelEvent.Closing,
        _ => AxelEvent.Unknown,
    };

    public static bool IsCorrection(AxelEvent e) =>
        e is AxelEvent.Typo or AxelEvent.Layout or AxelEvent.Spaces or AxelEvent.Other;

    /// <summary>The island's short label for a correction — the kind only, never the text.</summary>
    public static string CorrectionLabel(AxelEvent e) => e switch
    {
        AxelEvent.Typo => L.T("Axel Keys исправила опечатку"),
        AxelEvent.Layout => L.T("Axel Keys исправила раскладку"),
        AxelEvent.Spaces => L.T("Axel Keys поправила пробелы"),
        _ => L.T("Axel Keys внесла исправление"),
    };
}

/// <summary>
/// What the signals have told us so far. A correction also proves Axel Keys is running
/// and on; silence after a query (about a second) means it is not running. Pure and
/// clock-injected so the transitions are unit-tested.
/// </summary>
public sealed class AxelState
{
    /// <summary>True once any signal arrived; before that the process check is the fallback.</summary>
    public bool Known { get; private set; }
    public bool Running { get; private set; }
    public bool Paused { get; private set; }
    public DateTime LastSignal { get; private set; } = DateTime.MinValue;
    private DateTime _queryAt = DateTime.MinValue;

    /// <summary>Axel Keys is fixing right now: running and not paused.</summary>
    public bool Fixing => Running && !Paused;

    public void OnEvent(AxelEvent e, DateTime now)
    {
        if (e == AxelEvent.Unknown) return;
        Known = true;
        LastSignal = now;
        switch (e)
        {
            case AxelEvent.On: Running = true; Paused = false; break;
            case AxelEvent.Paused: Running = true; Paused = true; break;
            case AxelEvent.Closing: Running = false; Paused = false; break;
            default: Running = true; Paused = false; break;   // a correction: it is on
        }
    }

    /// <summary>A query went out; if nothing answers within a second, it is not running.</summary>
    public void OnQuery(DateTime now) => _queryAt = now;

    /// <summary>Call a little after a query: silence means not running. True when that changed the state.</summary>
    public bool OnQuerySilence(DateTime now)
    {
        if (_queryAt == DateTime.MinValue || LastSignal >= _queryAt) return false;
        if ((now - _queryAt).TotalSeconds < 1) return false;
        bool was = Running;
        Known = true;
        Running = false;
        Paused = false;
        return was;
    }
}
