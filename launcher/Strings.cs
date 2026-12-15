namespace LagoonLauncher;

/// <summary>Every user-visible string of the launcher, in one place. Russian UI, no emoji.</summary>
public static class S
{
    public const string AppTitle = "Lagoon Launcher";
    public const string LibraryTitle = "Библиотека игр";

    // top navigation (Epic-style) and sidebar sections (Steam-style list)
    public const string NavLibrary = "Библиотека";
    public const string NavRecent = "Недавние";
    public const string NavFavorites = "Избранное";
    public const string SectionAll = "Все игры";
    public const string SectionRecent = "Недавние";
    public const string SectionFavorites = "Избранное";
    public const string SectionManual = "Вручную";
    public const string ListSearchHint = "Поиск в списке";
    public const string BackToLibrary = "Библиотека";
    public const string LastPlayedLabel = "Последний запуск";
    public const string PlayTimeLabel = "Время в игре";
    public const string PlatformLabel = "Платформа";
    public const string NeverPlayed = "ещё не запускалась из Lagoon";
    public const string NoPlayTime = "не считалось";
    public const string AddFavorite = "В избранное";
    public const string RemoveFavorite = "Убрать из избранного";
    public const string EmptyFavorites = "В избранном пока пусто: звёздочка на карточке или странице игры добавит её сюда.";
    // Steam / Epic / Xbox / GOG keep their own names in the sidebar

    // top bar
    public const string SearchHint = "Поиск по играм";
    public const string AddGame = "Добавить игру…";
    public const string Refresh = "Обновить";
    public const string SortRecent = "Сначала недавние";
    public const string SortName = "По имени";
    public const string SortPlayed = "По времени в игре";

    // states
    public const string Searching = "Ищу игры на этом ПК…";
    public const string EmptyLibrary = "Игр не нашлось. Steam, Epic, GOG и установленные игры Xbox лаунчер ищет сам, а любую другую игру можно добавить кнопкой «Добавить игру…».";
    public const string EmptySearch = "По этому запросу игр нет.";
    public const string EmptyRecent = "Пока пусто: здесь появятся игры, которые запускали из Lagoon или из этого лаунчера.";
    public const string EmptyXbox = "Установленных игр Xbox на этом ПК не нашлось. Библиотека Game Pass из облака недоступна — видны только игры, уже установленные локально.";
    public const string EmptySection = "В этом разделе игр нет.";
    public const string EmptyEpic = "Игр Epic на этом ПК не нашлось.";
    public const string EpicPickFolder = "Указать папку Epic вручную";
    public const string EpicPickFolderTitle = "Папка Epic Games или манифестов Epic";
    public const string EpicForgetFolder = "Забыть указанную папку";
    public const string EmptyManual = "Игр, добавленных вручную, пока нет. Кнопка «Добавить игру…» выше добавит любую игру по её .exe.";

    // cards and actions
    public const string Play = "Играть";
    public const string RemoveFromLibrary = "Убрать из библиотеки";
    public const string OpenFolder = "Открыть папку игры";
    public const string AddGameDialogTitle = "Добавить игру";
    public const string AddGameDialogFilter = "Игра (*.exe)|*.exe";
    public const string LaunchFailed = "Не удалось запустить игру";

    public const string PlayTimeNote = "Время в игре считается только для сессий, запущенных из Lagoon или из этого лаунчера и дождавшихся конца игры.";

    /// <summary>The honest Epic search report shown when the Epic section is empty:
    /// where we looked, how many manifests there were, and why games were skipped.</summary>
    public static string EpicReport(Lagoon.Services.EpicDiagnostics d)
    {
        var lines = new List<string> { EmptyEpic };
        lines.Add(d.SearchedDirs.Count > 0
            ? "Искал манифесты Epic здесь:\n" + string.Join("\n", d.SearchedDirs.Select(p => "• " + p))
            : "Папок с манифестами Epic на этом ПК нет.");
        lines.Add($"Манифестов найдено: {d.Manifests}, игр показано: {d.Listed}.");
        var skipped = new List<string>();
        if (d.Incomplete > 0) skipped.Add($"ещё скачиваются: {d.Incomplete}");
        if (d.Plugins > 0) skipped.Add($"плагины движка: {d.Plugins}");
        if (d.Unnamed > 0) skipped.Add($"без названия: {d.Unnamed}");
        if (d.NoTarget > 0) skipped.Add($"нечем запустить: {d.NoTarget}");
        if (skipped.Count > 0) lines.Add("Пропущено — " + string.Join(", ", skipped) + ".");
        if (!string.IsNullOrWhiteSpace(d.ManualFolder))
            lines.Add("Указанная вручную папка: " + d.ManualFolder);
        lines.Add("Если Epic стоит в необычном месте, укажи его папку кнопкой ниже — " +
                  "подойдёт папка Epic Games, EpicGamesLauncher или Manifests.");
        return string.Join("\n\n", lines);
    }

    public static string GamesCount(int count) => count switch
    {
        0 => "игр нет",
        1 => "1 игра",
        _ when count % 10 is >= 2 and <= 4 && count % 100 is < 12 or > 14 => $"{count} игры",
        _ => $"{count} игр",
    };

    public static string PlayedFor(double minutes) => minutes switch
    {
        >= 60 => $"{minutes / 60:0.#} ч в игре",
        >= 1 => $"{minutes:0} мин в игре",
        _ => "",
    };

    public static string LastPlayed(double unixSeconds)
    {
        if (unixSeconds <= 0) return "";
        var when = DateTimeOffset.FromUnixTimeSeconds((long)unixSeconds).LocalDateTime;
        var days = (DateTime.Today - when.Date).Days;
        return days switch
        {
            <= 0 => "сегодня",
            1 => "вчера",
            < 7 => $"{days} дн. назад",
            _ => when.ToString("d MMMM yyyy"),
        };
    }
}
