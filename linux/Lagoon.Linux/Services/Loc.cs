using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;

namespace Lagoon.Services;

/// <summary>
/// Translations. The app is written in Russian; every other language is a table
/// "Russian text → translation" (Assets/lang/&lt;code&gt;.json, embedded). Code calls <see cref="T"/> / <see cref="F"/>,
/// and the XAML is translated once after it loads by walking the element tree (<see cref="TranslateTree"/>).
/// Anything missing from a table simply stays in Russian, so a half-done translation never breaks the UI.
/// </summary>
public static class Loc
{
    public static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"), ("ru", "Русский"), ("uk", "Українська"), ("es", "Español"),
        ("de", "Deutsch"), ("pt", "Português"), ("zh", "中文"),
    ];

    public static string Lang { get; private set; } = "ru";
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("ru-RU");
    private static Dictionary<string, string> _table = [];
    private sealed record PreloadedTable(string Lang, Dictionary<string, string> Table);
    private static volatile PreloadedTable? _preloaded;

    /// <summary>"" = follow the system language (falls back to English for languages we don't have).</summary>
    public static string Resolve(string setting)
    {
        if (Languages.Any(l => l.Code == setting)) return setting;
        var os = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (os is "" or "iv")
        {
            // .NET can report the invariant culture when the locale is not
            // generated; the desktop session still names it in LANG/LANGUAGE
            var env = Environment.GetEnvironmentVariable("LANGUAGE")
                      ?? Environment.GetEnvironmentVariable("LANG") ?? "";
            var first = env.Split(':', '.')[0].Replace('-', '_');
            if (first.Length >= 2) os = first[..2].ToLowerInvariant();
        }
        if (os == "be") os = "ru";
        return Languages.Any(l => l.Code == os) ? os : "en";
    }

    /// <summary>Parse the language table ahead of time (background thread at startup); Init picks it up.</summary>
    public static void Preload(string setting)
    {
        var lang = Resolve(setting);
        if (lang == "ru" || _preloaded?.Lang == lang) return;
        try
        {
            using var s = OpenTable(lang);
            if (s != null)
                _preloaded = new PreloadedTable(lang, JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? []);
        }
        catch { /* Init retries on the UI thread and logs there */ }
    }

    public static void Init(string setting)
    {
        Lang = Resolve(setting);
        Culture = CultureInfo.GetCultureInfo(Lang switch
        {
            "en" => "en-US", "uk" => "uk-UA", "es" => "es-ES", "de" => "de-DE", "pt" => "pt-BR", "zh" => "zh-CN", _ => "ru-RU",
        });
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        Thread.CurrentThread.CurrentCulture = Culture;
        Thread.CurrentThread.CurrentUICulture = Culture;

        _table = [];
        if (Lang == "ru") return;
        if (_preloaded is { } pre && pre.Lang == Lang) { _table = pre.Table; return; }
        try
        {
            using var s = OpenTable(Lang);
            if (s == null) return;
            _table = JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? [];
        }
        catch (Exception e) { Log.Write("lang: " + e.Message); }
    }

    private static Stream? OpenTable(string lang)
    {
        var asm = Assembly.GetExecutingAssembly();
        foreach (var name in new[] { $"Lagoon.Assets.lang.{lang}.json", $"Lagoon.lang.{lang}.json" })
            if (asm.GetManifestResourceStream(name) is { } s) return s;
        foreach (var dir in new[] { AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "Assets") })
        {
            var file = Path.Combine(dir, "lang", lang + ".json");
            if (File.Exists(file)) return File.OpenRead(file);
            file = Path.Combine(dir, lang + ".json");
            if (File.Exists(file)) return File.OpenRead(file);
        }
        return null;
    }

    /// <summary>Translate a Russian UI string.</summary>
    public static string T(string ru) =>
        ru.Length > 0 && _table.TryGetValue(ru, out var t) && t.Length > 0 ? t : ru;

    /// <summary>Translate a Russian format string ("{0} мин") and fill it in.</summary>
    public static string F(string ru, params object?[] args) => string.Format(Culture, T(ru), args);

    private static bool HasCyrillic(string s) => s.Any(c => c is >= 'А' and <= 'я' or 'Ё' or 'ё');

    /// <summary>Translate every text the XAML declared under <paramref name="root"/>: texts, button captions, tool tips.</summary>
    public static void TranslateTree(AvaloniaObject root)
    {
        if (Lang == "ru") return;
        var seen = new HashSet<AvaloniaObject>();
        void Walk(AvaloniaObject d)
        {
            if (!seen.Add(d)) return;
            switch (d)
            {
                case TextBlock tb when tb.Inlines is not { Count: > 1 } && tb.Text is { } text && HasCyrillic(text):
                    tb.Text = T(text);
                    break;
                case ContentControl cc when cc.Content is string s && HasCyrillic(s):
                    cc.Content = T(s);
                    break;
                case TextBox tb when tb.Watermark is { } mark && HasCyrillic(mark):
                    tb.Watermark = T(mark);
                    break;
            }
            if (d is HeaderedContentControl { Header: string h } hc && HasCyrillic(h))
                hc.Header = T(h);
            if (d is HeaderedItemsControl { Header: string ih } hi && HasCyrillic(ih))
                hi.Header = T(ih);
            if (d is Control fe)
            {
                var accessibleName = AutomationProperties.GetName(fe);
                if (accessibleName is { } name && HasCyrillic(name)) AutomationProperties.SetName(fe, T(name));
                if (fe.ContextMenu != null) Walk(fe.ContextMenu);
                if (ToolTip.GetTip(fe) is string tip && HasCyrillic(tip)) ToolTip.SetTip(fe, T(tip));
                // "Name|glyph" tags (settings sections) and placeholder tags
                if (fe.Tag is string tag && HasCyrillic(tag))
                {
                    var bar = tag.IndexOf('|');
                    fe.Tag = bar < 0 ? T(tag) : T(tag[..bar]) + tag[bar..];
                }
            }
            if (d is TextBlock { Inlines: { Count: > 1 } } multi)
                foreach (var run in multi.Inlines!.OfType<Avalonia.Controls.Documents.Run>())
                    if (run.Text is { } rt && HasCyrillic(rt)) run.Text = T(rt);

            if (d is ILogical logical)
                foreach (var child in logical.LogicalChildren)
                    if (child is AvaloniaObject ao) Walk(ao);
        }
        Walk(root);
    }
}
