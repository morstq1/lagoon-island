using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace LagoonLauncher;

/// <summary>Russian source strings and six embedded dictionaries. Platform ids remain invariant.</summary>
public static class S
{
    private static Dictionary<string, string> _table = [];
    public static string Lang { get; private set; } = "ru";
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("ru-RU");

    public static void Init(string? setting)
    {
        string lang = string.IsNullOrEmpty(setting) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : setting;
        if (lang == "be") lang = "ru";
        Lang = lang is "ru" or "en" or "uk" or "de" or "es" or "pt" or "zh" ? lang : "en";
        Culture = CultureInfo.GetCultureInfo(Lang switch
        {
            "en" => "en-US", "uk" => "uk-UA", "de" => "de-DE", "es" => "es-ES",
            "pt" => "pt-BR", "zh" => "zh-CN", _ => "ru-RU",
        });
        _table = [];
        if (Lang == "ru") return;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"LagoonLauncher.Assets.lang.{Lang}.json");
            if (stream != null) _table = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        }
        catch (Exception ex) { Lagoon.Services.Log.Write("launcher: language " + ex.GetType().Name); }
    }

    public static string T(string ru) => _table.TryGetValue(ru, out var value) && !string.IsNullOrEmpty(value) ? value : ru;
    private static string F(string ru, params object?[] values) => string.Format(Culture, T(ru), values);
    public static string SourceName(string source) => source switch
    {
        Lagoon.Services.GameLibrary.SourceManual => SectionManual,
        Lagoon.Services.GameLibrary.SourceShortcut => SectionShortcut,
        _ => source,
    };
    public const string AppTitle = "Lagoon Launcher";
    public static string LibraryTitle => T("Библиотека игр");

    // top navigation (Epic-style) and sidebar sections (Steam-style list)
    public static string NavLibrary => T("Библиотека");
    public static string NavRecent => T("Недавние");
    public static string NavFavorites => T("Избранное");
    public static string SectionAll => T("Все игры");
    public static string SectionRecent => T("Недавние");
    public static string SectionFavorites => T("Избранное");
    public static string SectionManual => T("Вручную");
    public static string SectionShortcut => T("Ярлык");
    public static string ListSearchHint => T("Поиск в списке");
    public static string BackToLibrary => T("Библиотека");
    public static string LastPlayedLabel => T("Последний запуск");
    public static string PlayTimeLabel => T("Время в игре");
    public static string PlatformLabel => T("Платформа");
    public static string NeverPlayed => T("ещё не запускалась из Lagoon");
    public static string NoPlayTime => T("не считалось");
    public static string AddFavorite => T("В избранное");
    public static string RemoveFavorite => T("Убрать из избранного");
    public static string EmptyFavorites => T("В избранном пока пусто: звёздочка на карточке или странице игры добавит её сюда.");
    // Steam / Epic / Xbox / GOG keep their own names in the sidebar

    // top bar
    public static string SearchHint => T("Поиск по играм");
    public static string AddGame => T("Добавить игру…");
    public static string Refresh => T("Обновить");
    public static string SortRecent => T("Сначала недавние");
    public static string SortName => T("По имени");
    public static string SortPlayed => T("По времени в игре");

    // states
    public static string Searching => T("Ищу игры на этом ПК…");
    public static string EmptyLibrary => T("Игр не нашлось. Steam, Epic, GOG и установленные игры Xbox лаунчер ищет сам, а любую другую игру можно добавить кнопкой «Добавить игру…».");
    public static string EmptySearch => T("По этому запросу игр нет.");
    public static string EmptyRecent => T("Пока пусто: здесь появятся игры, которые запускали из Lagoon или из этого лаунчера.");
    public static string EmptyXbox => T("Установленных игр Xbox на этом ПК не нашлось. Библиотека Game Pass из облака недоступна — видны только игры, уже установленные локально.");
    public static string EmptySection => T("В этом разделе игр нет.");
    public static string EmptyEpic => T("Игр Epic на этом ПК не нашлось.");
    public static string EpicPickFolder => T("Указать папку Epic вручную");
    public static string EpicPickFolderTitle => T("Папка Epic Games или манифестов Epic");
    public static string EpicForgetFolder => T("Забыть указанную папку");
    public static string EmptyManual => T("Игр, добавленных вручную, пока нет. Кнопка «Добавить игру…» выше добавит любую игру по её .exe.");

    // cards and actions
    public static string Play => T("Играть");
    public static string RemoveFromLibrary => T("Убрать из библиотеки");
    public static string OpenFolder => T("Открыть папку игры");
    public static string AddGameDialogTitle => T("Добавить игру");
    public static string AddGameDialogFilter => T("Игра (*.exe)") + "|*.exe";
    public static string LaunchFailed => T("Не удалось запустить игру");

    public static string PlayTimeNote => T("Время в игре считается только для сессий, запущенных из Lagoon или из этого лаунчера и дождавшихся конца игры.");

    public static string Minimize => T("Свернуть");
    public static string Maximize => T("Развернуть");
    public static string Restore => T("Восстановить размер");
    public static string CloseWindow => T("Закрыть");
    public static string CoverUnavailable => T("Обложка недоступна");
    public static string ScanFailed => T("Не удалось обновить библиотеку. Показаны предыдущие данные.");
    public static string ErrorMessage(bool fatal) => fatal ? T("Lagoon Launcher столкнулся с ошибкой и закроется.") : T("Lagoon Launcher столкнулся с ошибкой.");
    public static string ErrorDetails(string path) => F("Подробности: {0}", path);

    /// <summary>The honest Epic search report shown when the Epic section is empty:
    /// where we looked, how many manifests there were, and why games were skipped.</summary>
    public static string EpicReport(Lagoon.Services.EpicDiagnostics d)
    {
        var lines = new List<string> { EmptyEpic };
        lines.Add(d.SearchedDirs.Count > 0
            ? T("Искал манифесты Epic здесь:") + "\n" + string.Join("\n", d.SearchedDirs.Select(p => "• " + p))
            : T("Папок с манифестами Epic на этом ПК нет."));
        lines.Add(F("Манифестов найдено: {0}, игр показано: {1}.", d.Manifests, d.Listed));
        var skipped = new List<string>();
        if (d.Incomplete > 0) skipped.Add(F("ещё скачиваются: {0}", d.Incomplete));
        if (d.Plugins > 0) skipped.Add(F("плагины движка: {0}", d.Plugins));
        if (d.Unnamed > 0) skipped.Add(F("без названия: {0}", d.Unnamed));
        if (d.NoTarget > 0) skipped.Add(F("нечем запустить: {0}", d.NoTarget));
        if (skipped.Count > 0) lines.Add(F("Пропущено — {0}.", string.Join(", ", skipped)));
        if (!string.IsNullOrWhiteSpace(d.ManualFolder)) lines.Add(F("Указанная вручную папка: {0}", d.ManualFolder));
        lines.Add(T("Если Epic стоит в необычном месте, укажи его папку кнопкой ниже — подойдёт папка Epic Games, EpicGamesLauncher или Manifests."));
        return string.Join("\n\n", lines);
    }

    public static string GamesCount(int count)
    {
        if (count <= 0) return T("игр нет");
        bool slavic = Lang is "ru" or "uk";
        if (slavic ? count % 10 == 1 && count % 100 != 11 : count == 1) return F("{0} игра", count);
        if (slavic && count % 10 is >= 2 and <= 4 && (count % 100 is < 12 or > 14)) return F("{0} игры", count);
        return F("{0} игр", count);
    }

    public static string PlayedFor(double minutes) => minutes switch
    {
        >= 60 => F("{0:0.#} ч в игре", minutes / 60),
        >= 1 => F("{0:0} мин в игре", minutes),
        _ => "",
    };

    public static string LastPlayed(double unixSeconds)
    {
        if (!double.IsFinite(unixSeconds) || unixSeconds <= 0 || unixSeconds > 253402300799) return NeverPlayed;
        var when = DateTimeOffset.FromUnixTimeSeconds((long)unixSeconds).LocalDateTime;
        var days = (DateTime.Today - when.Date).Days;
        return days switch
        {
            <= 0 => T("сегодня"),
            1 => T("вчера"),
            < 7 => F("{0} дн. назад", days),
            _ => when.ToString("d", Culture),
        };
    }
}
