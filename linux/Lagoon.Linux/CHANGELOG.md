# Changelog

All notable changes to Lagoon. Русская версия каждого пункта — ниже английской.

## 3.1.0 — 2026-12-29

- **Look profiles («образы»):** Normal / Work / Game / Evening cards in Settings set theme, clock font, island shape, cover shape, frame and character in one tap. Auto-switching (can be turned off): a fullscreen program is Game, weekday 9–18 is Work, after 19 is Evening.
- **Alt+click a part:** Alt+click the clock, cover, character or weather in the folded pill opens that part's settings. New there: a separate clock font, cover shape (rounded / circle / disc), island shape (capsule / soft / strict) and a frame colour with thickness.
- **Glass, four sliders:** Lens / Depth / Rainbow / Matte are separate now; old settings migrate so the look does not change.
- **CLI commands for desktop hotkeys:** a second launch hands the command to the running island over a socket in the runtime dir — `lagoon --toggle`, `--command`, `--screenshot`, `--timer 10`, `--settings` and more (`lagoon --help`). This is how hotkeys work on GNOME Wayland: bind the command in system settings.
- **Timer beside the music:** while music plays, a running timer sits in its own side pill instead of fighting for the main one.
- **Hide message text:** message toasts can show only the app and sender.
- **Desktop snow:** optional snow over the whole desktop in a transparent click-through window (exact on X11; on Wayland the compositor decides position and click-through, and the settings say so). Lite graphics keeps it still.
- **Widgets:** Alt+click a widget, or a click in edit mode, cycles its size; list widgets gained the small size.
- **Script line:** scripts from your folder run in turn (async, with a timeout); the first stdout line shows on the island and in Settings → Script.
- **Brightness control:** a slider in the control centre via brightnessctl or logind, with an honest reason when neither can.
- **Axel Keys section:** its own settings page with the official icon, author credit, download/site/Telegram/TikTok buttons and an honest status — the correction signal exists only on Windows, so on Linux the show-corrections switch is labelled unavailable instead of pretending.
- **Honest screenshot caption:** hiding the island from screenshots is labelled unavailable on Linux instead of silently doing nothing.
- **Fixed:** shell commands from the command bar and Settings ran `cmd.exe`; they now run through `/bin/sh` (in a terminal window for the command bar).

### По-русски

- **Образы:** карточки Обычный / Работа / Игра / Вечер в настройках ставят одним нажатием тему, шрифт часов, форму острова и обложки, рамку и персонажа. Автопереключение (выключается): полноэкранная программа — Игра, будни 9–18 — Работа, после 19 — Вечер.
- **Alt+клик по части:** Alt+клик по часам, обложке, персонажу или погоде в свёрнутой пилюле открывает настройки именно этой части. Новое там: отдельный шрифт часов, форма обложки (скруглённая / круг / пластинка), форма острова (капсула / мягкая / строгая) и рамка — цвет и толщина.
- **Стекло, четыре слайдера:** Линза / Глубина / Радуга / Матовость теперь отдельно; старые настройки переезжают так, что вид не меняется.
- **CLI-команды для горячих клавиш окружения:** второй запуск передаёт команду живому острову через сокет в runtime-каталоге — `lagoon --toggle`, `--command`, `--screenshot`, `--timer 10`, `--settings` и другие (`lagoon --help`). Так горячие клавиши работают на GNOME Wayland: повесьте команду в системных настройках.
- **Таймер рядом с музыкой:** пока играет музыка, идущий таймер сидит в своей боковой пилюле и не спорит за главную.
- **Скрывать текст сообщений:** всплывающие уведомления могут показывать только приложение и отправителя.
- **Снег на рабочий стол:** по желанию — снег поверх всего рабочего стола в прозрачном окне, клики сквозь него (точно на X11; на Wayland положение и клики решает композитор, и в настройках это честно написано). В облегчённой графике снег неподвижен.
- **Виджеты:** Alt+клик по виджету или клик в режиме редактирования листает его размер по кругу; у списковых виджетов появился маленький размер.
- **Скрипт-строка:** скрипты из вашей папки запускаются по очереди (асинхронно, с таймаутом); первая строка вывода показывается на острове и в Настройки → Скрипт.
- **Яркость:** слайдер в пункте управления через brightnessctl или logind, с честной причиной, если ни то ни другое не может.
- **Раздел Axel Keys:** своя страница настроек с официальным значком, автором, кнопками Скачать .deb / Сайт / Telegram / TikTok и честным статусом — сигнал исправлений есть только на Windows, поэтому на Linux переключатель показа честно помечен недоступным, а не притворяется рабочим.
- **Честная подпись про скриншоты:** скрытие острова от скриншотов помечено недоступным на Linux вместо молчаливого бездействия.
- **Исправлено:** shell-команды из командной строки и настроек запускали `cmd.exe`; теперь они идут через `/bin/sh` (в командной строке — в окне терминала).

## 3.0.2 — 2026-12-29

- **The curtain swipes like on Windows:** grab the island anywhere — pill or expanded — and swipe sideways with a natural fast motion; it tucks behind the edge card wherever the hand lets go. Before, the island had to be dragged to the very screen edge and only the compact pill could be grabbed, so a normal swipe just sprang back. A failed flick still springs home, and a slow short drag is still ordinary repositioning.

### По-русски

- **Шторка смахивается как на Windows:** хватай остров где угодно — пилюлю или развёрнутый — и смахивай вбок обычным быстрым движением; остров уйдёт за карточку у края, где бы рука ни отпустила. Раньше остров надо было дотащить до самого края экрана, а хватать можно было только свёрнутую пилюлю, поэтому обычное смахивание просто отпружинивало обратно. Неудавшийся взмах по-прежнему возвращается домой, а медленное короткое перетаскивание — обычное перемещение.

## 3.0.1 — 2026-12-29

- **The island no longer freezes on GNOME:** media (playerctl), volume (pactl), portal and gsettings probes all run in the background now — none of them can hold the UI thread, so the clock, hover and the right-click menu keep answering even when D-Bus or PipeWire is slow.
- **Stall watchdog:** if the UI thread ever stops answering for 15 seconds, the island restarts itself once (and exits instead of looping if it just restarted), instead of sitting frozen with no way to close it. Ctrl+Q always quits.
- **Text like on Windows:** the embedded Inter (the closest open analogue of Segoe UI) is now first in the font stack — before, a missing Segoe made the island fall back to a default serif, and the pill clock was bold serif. Sizes and weights already matched Windows.
- **App Center page:** the .deb and AppImage now ship AppStream metainfo — name Lagoon, icon, MIT licence, developer morstq and a readable Russian description instead of "????".

### По-русски

- **Остров больше не зависает на GNOME:** опросы музыки (playerctl), громкости (pactl), порталов и gsettings теперь все в фоне — ни один не может держать UI-поток, поэтому часы, наведение и меню по правой кнопке отвечают, даже когда D-Bus или PipeWire тормозят.
- **Сторож зависаний:** если UI-поток всё же перестанет отвечать на 15 секунд, остров сам перезапустится один раз (а если только что перезапускался — закроется вместо цикла), а не будет висеть замороженным без возможности закрыть. Ctrl+Q всегда выходит.
- **Текст как на Windows:** встроенный Inter (ближайший открытый аналог Segoe UI) теперь первый в стеке шрифтов — раньше без Segoe остров падал в шрифт по умолчанию с засечками, и часы пилюли были жирным serif. Размеры и веса уже совпадали с Windows.
- **Страница в Центре приложений:** .deb и AppImage теперь несут AppStream metainfo — имя Lagoon, иконка, лицензия MIT, разработчик morstq и читаемое русское описание вместо «????».

## 3.0.0 — 2026-12-29

- **New shell:** the expanded island is a header (section name, character, clock, weather, gear) over one equal row of 13 tabs with a blue rubber selection pill (#006ED1) and a white active icon. No bottom dock, no burger, tooltips on every tab.
- **Edge curtain:** swipe the pill sideways out through the screen edge and it tucks away behind a translucent edge card (character, clock, unread badge). Pull the card back, click it, or press Ctrl+Alt+H; the state is remembered, clicks beside the card pass through, and the card never covers a full-screen program. Edge, size and opacity live in Settings → Behavior.
- **Supported programs:** a new settings page; Axel Keys is first, with a link to its releases. While Axel Keys runs, Lagoon's own auto-layout pauses so the two never fight. Lagoon reads no text and talks to nothing over the network — it only notices the process.
- **What's new:** a real page in settings, parsed from this changelog, with the Lagoon channel and support links.
- **Settings search:** type above the section list; sections filter live and the first match opens.
- **Atelier Alt+click:** Alt+click a theme to load it into the editor without applying; Alt+click an accent dot to set the island colour instead.
- **Smart input:** layout and typo fixes show a small "typed → fixed" hint by the pill; Pause right after a fix puts the typed word back. Terminals, password managers and Lagoon itself are never touched; on Wayland the limit is stated honestly in the UI.
- **Real global shortcuts:** X11 grabs keys properly (XGrabKey, conflicts reported); on Wayland the GlobalShortcuts portal is used where the desktop offers it, otherwise the settings say so plainly instead of claiming the combination is taken.
- **Portals:** explicit screenshots on Wayland go through the desktop portal first, with grim/X11 fallbacks; ScreenCast availability is reported in Settings → Check.
- **Secret Service:** the seal key now lives in the system keyring (gnome-keyring/KWallet) when available, migrating the old key; the AES-256-GCM file fallback (0600) stays, with a warning in Settings → Check.
- **Updater:** v3.0.0 and v3.0.0-linux tags parse, only strict Linux assets are picked (AppImage/.deb/linux zip, never Windows), SHA-256 verified, and a .deb install updates through the package manager.
- **Honest platform state:** Settings → Check reports the hotkey backend, edge placement (layer-shell is not reachable from Avalonia — the best real fallback is used and named), portals, keyring and smart input instead of faking any of it.

### По-русски

- **Новая оболочка:** развёрнутый остров — шапка (название раздела, персонаж, время, погода, шестерёнка) и под ней один равный ряд из 13 вкладок с синей резиновой пилюлей (#006ED1) и белой активной иконкой. Нижнего дока и бургера нет, тултипы у каждой вкладки.
- **Шторка у края:** смахните пилюлю вбок за край экрана — остров уберётся, а у края останется полупрозрачная карточка (персонаж, время, бейдж непрочитанных). Потяните карточку обратно, нажмите на неё или Ctrl+Alt+H; состояние запоминается, клики рядом с карточкой проходят в программу под ней, поверх полноэкранных программ карточка не показывается. Край, размер и прозрачность — в настройках, раздел «Поведение».
- **Поддерживаемые программы:** новая страница настроек; Axel Keys — первой, со ссылкой на её релизы. Пока Axel Keys запущен, своя автораскладка острова на паузе, чтобы они не спорили. Lagoon не читает текст и ни с кем не общается по сети — только замечает процесс.
- **Что нового:** настоящая страница в настройках из этого списка изменений, со ссылками на канал Lagoon и поддержку.
- **Поиск настроек:** поле над списком разделов; разделы фильтруются на лету, первое совпадение открывается.
- **Alt+клик в Ателье:** Alt+клик по теме загружает её в редактор без применения; Alt+клик по точке цвета задаёт цвет острова.
- **Умный ввод:** исправления раскладки и опечаток показывают подсказку «было → стало» у пилюли; Pause сразу после исправления возвращает набранное. Терминалы, менеджеры паролей и сам остров не трогаются; на Wayland ограничение честно написано в интерфейсе.
- **Настоящие глобальные сочетания:** на X11 клавиши перехватываются по-настоящему (XGrabKey, конфликты сообщаются); на Wayland — портал GlobalShortcuts, где рабочее окружение его предлагает, иначе настройки честно говорят об этом вместо «сочетание занято».
- **Порталы:** явные скриншоты на Wayland сначала идут через портал рабочего стола, с фолбэком на grim/X11; доступность ScreenCast видна в разделе «Проверка».
- **Хранилище секретов:** ключ шифрования теперь живёт в системном хранилище (gnome-keyring/KWallet), когда оно доступно, старый ключ переезжает; AES-256-GCM фолбэк в файле (0600) сохранён, с предупреждением в разделе «Проверка».
- **Обновления:** теги v3.0.0 и v3.0.0-linux понимаются, выбираются только строгие Linux-ассеты (AppImage/.deb/linux-zip, никогда Windows), SHA-256 проверяется, установка из .deb обновляется через пакетный менеджер.
- **Честное состояние платформы:** раздел «Проверка» показывает бэкенд сочетаний, положение у края (layer-shell из Avalonia недостижим — используется лучший настоящий фолбэк, и он назван), порталы, хранилище и умный ввод, ничего не изображая.

## 2.22.0 — 2026-12-17

- **Minimalist redesign (Linux parity):** version aligned with Windows 2.22.0; mail stays removed, AudD stays. Full dock-at-bottom shell port is Windows-first this release; Linux keeps its classic shell until it can be visually verified.
- **Минималистичный редизайн (паритет Linux):** версия выровнена с Windows 2.22.0; почты по-прежнему нет, AudD на месте. Полный перенос оболочки с доком внизу в этом релизе сначала Windows; Linux сохраняет классическую оболочку до визуальной проверки.

## 2.21.6 — 2026-12-17

- **Mail tab removed:** the Mail page, its tab, the unread badge, the Alt+Space «mail» command and the whole IMAP/SMTP client are gone; old mail settings are ignored and the saved mail password is erased on first start. (Linux parity port of Windows 2.21.6.)
- **Вкладка «Почта» удалена:** страница почты, её вкладка, счётчик непрочитанных, команда Alt+Space «почта» и весь IMAP/SMTP-клиент убраны; старые настройки почты игнорируются, сохранённый пароль стирается при первом запуске. (Паритетный перенос Windows 2.21.6.)

- **Song recognition like Shazam (AudD):** «Распознать» in Music, Home action, Alt+Space «шазам»; five seconds via parec (PulseAudio/PipeWire) on the explicit press only, your own AudD key from Settings. (Linux parity port of Windows 2.21.6.)
- **Распознавание музыки как Shazam (AudD):** «Распознать» в Музыке, действие на Главной, Alt+Space «шазам»; 5 секунд через parec (PulseAudio/PipeWire) только по явному нажатию, свой ключ AudD из настроек. (Паритетный перенос Windows 2.21.6.)

## 2.21.5 — 2026-12-17

- **Navigation, final form:** one centered row of 14 tabs 29×30 with a 2-DIP gap, vector icons and a single rubber selection; Settings is a visible gear; no dots, title, burger or overflow. Both garland strings hide while the island is expanded. (Linux parity port of Windows 2.21.5.)
- **Навигация в финальном виде:** один центральный ряд из 14 вкладок 29×30 с зазором 2, векторные иконки и единая резиновая подсветка; настройки — видимая шестерёнка; без точек, заголовка, бургера и «Ещё». Обе гирлянды скрываются в развёрнутом острове. (Паритетный перенос Windows 2.21.5.)

## 2.21.4 — 2026-12-17

- **Navigation reverted:** the tab strip is back to the 2.20.5 look — all 14 tabs equal 29×30 with a 2px gap, the rubber pill under the active tab, the name in the tooltip, dots and page name at rest, icons under the cursor, no burger header, no separate strip and no «More» button hiding the secondary tabs. Everything else from 2.21.x stays: microphone, Telegram, notch, Essentials, message sound and display choice. (Linux parity port of Windows 2.21.4.)
- **Auto-layout dictionary ×4.26:** 987,013 word forms instead of 231,956 (899,063 Russian full paradigms + 87,950 English, from the same BSD-3 Hunspell source), still under a megabyte packed — the same `layout-words.gz` as Windows. (Linux parity port of Windows 2.21.3, which the 2.21.3 Linux build had missed.)
- **Навигация возвращена:** полоса вкладок как в 2.20.5 — все 14 вкладок одинаковые 29×30 с зазором 2, резиновая пилюля под активной, название в тултипе, точки и название страницы в покое, иконки под курсором, без бургер-заголовка, отдельной полосы и кнопки «Ещё» со спрятанными второстепенными вкладками. Остальное из 2.21.x на месте: микрофон, Telegram, чёлка, «Важно», звук и выбор показа сообщений. (Паритетный перенос Windows 2.21.4.)
- **Словарь автораскладки ×4,26:** 987 013 словоформ вместо 231 956 (899 063 русских полных парадигм + 87 950 английских, тот же BSD-3 источник Hunspell), в упакованном виде меньше мегабайта — тот же `layout-words.gz`, что и в Windows. (Паритетный перенос Windows 2.21.3, которого в Linux-сборке 2.21.3 не было.)

## 2.21.3 — 2026-12-17

- **Messages arrive: In the island / System** (Settings → Essentials): in System mode the island shows no message toast, flash or sound — only the unread counter and history; the desktop environment's own notifications do the showing, and the setting says so honestly. The island stays the default for everyone. (Linux parity port of Windows 2.21.3.)
- **Сообщения приходят: В острове / Системно** (Настройки → «Важно»): в системном режиме остров не показывает тост, вспышку и звук сообщения — только счётчик непрочитанных и историю; показывают сами уведомления рабочего окружения, и настройка честно так и подписана. По умолчанию у всех — остров. (Паритетный перенос Windows 2.21.3.)

## 2.21.2 — 2026-12-17

- **Notch:** hangs a little below the screen edge (a 6 DIP gap from the physical edge in every place) with a visible smooth gradient from bezel black into the island colour (35% at 0.22, 78% at 0.48) and wider soft shoulders (ear up to 14) — the melt reads instead of a hard cut.
- **Message sound:** a new soft synthesized «Drop» (1046.5→784 Hz, then 1318.5 Hz) instead of the old tone; it is the Notification event's default and sits in the event-sound picker (Settings → event sounds can still pick any other, or none). (Linux parity port of Windows 2.21.2.)
- **Чёлка:** висит чуть ниже края экрана (зазор 6 DIP от физического края во всех положениях), видимый плавный градиент от чёрной рамки к цвету острова (35% на 0.22, 78% на 0.48), плечи шире и мягче (ушки до 14) — слияние читается, резкого обрыва нет.
- **Звук сообщений:** новый мягкий синтезированный «Капля» (1046,5→784 Гц, затем 1318,5 Гц) вместо прежнего тона; это дефолт события «Уведомление», и он есть в списке звуков событий (в настройках можно выбрать другой или выключить). (Паритетный перенос Windows 2.21.2.)

## 2.21.1 — 2026-12-17

- **Settings → Essentials:** island style (notch/classic), position, dark theme, theme and character shortcuts, open on hover, make way for the cursor, start at sign-in (XDG autostart), interface language and update checks — the settings people actually reach for, first in the list. Every control drives the same setting as its full section. (Linux parity port of Windows 2.21.1.)
- **Tab strip:** eight main tabs stay visible with bigger icons; clipboard, notes, passwords, calendar, widgets and mail wait behind the «More» grid button, and the open secondary tab shows itself in the strip. Tabs hidden in the layout settings stay hidden.
- **Настройки → «Важно»:** вид острова (чёлка/классический), положение, тёмная тема, переходы к теме и персонажу, раскрытие при наведении, уступать курсору, запуск при входе в систему (XDG-автозапуск), язык интерфейса и проверка обновлений — самое нужное первым разделом. Каждый контрол пишет ту же настройку, что и полный раздел. (Паритетный перенос Windows 2.21.1.)
- **Полоса вкладок:** восемь главных вкладок видны с иконками крупнее; буфер, заметки, пароли, календарь, виджеты и почта — за кнопкой «Ещё», открытая второстепенная вкладка показывает себя в полосе. Скрытые в раскладке вкладки не воскресают.

## 2.21.0 — 2026-12-17

- **Navigation rework:** a permanent header row with the page title (it no longer vanishes under the cursor), a section menu (☰) listing every tab by name, the tab icons in their own strip below the header and visible by default (a saved "on hover" choice is kept), a visible scrollbar on long pages, and a strict height budget — the open island never exceeds 82% of the work area, header included, with no minimum pushing past it on small screens. On Home, music and weather come first, quick actions below.
- **Vector tab icons:** tab icons are drawn as stroked vector paths (the glyph id is data, not a font character). "System" is a chip, not a gamepad; "Smart home" is a house with signal arcs, not the same house as "Home".
- **Lagoon Files:** the dead baked-in relay address is gone and the two retired temporary tunnels are ignored even when saved in settings; with no relay address the island honestly says the file server is unavailable and where to enter the address.
- **Telegram queue:** deferred notices now show one at a time, five seconds apart (queue up to 100) — a burst of messages no longer overwrites itself in a single tick.
- **Notch/winter:** the New Year layer is clipped to the island outline like the season layer already was. The Linux notch geometry (wide soft cubic ears, rounder droplet corners, black gradient at the edge) was already softer than the Windows candidate's, so it is kept as is, with its three style cards.
- **Microphone:** audited — in peace nothing opens a capture: the visualiser's monitor capture starts only for a real on-screen widget while music plays, decoration dances on a synthetic level, Discord/privacy microphone enumeration is opt-in only, screen recording still defaults to no microphone. (Linux parity port of Windows 2.21.0.)
- **Навигация переработана:** постоянная строка заголовка с названием раздела (больше не исчезает под курсором), меню разделов (☰) со всеми вкладками по именам, иконки вкладок — отдельной полосой под заголовком и по умолчанию видимы (сохранённый выбор «при наведении» сохраняется), видимая полоса прокрутки на длинных страницах и строгий бюджет высоты — открытый остров никогда не превышает 82% рабочей области, заголовок включён, без минимума, вылезающего за бюджет на маленьких экранах. На «Главной» музыка и погода первыми, быстрые действия ниже.
- **Векторные иконки вкладок:** иконки рисуются штриховыми векторными путями (идентификатор глифа — данные, а не шрифтовой символ). «Система» — чип, а не геймпад; «Умный дом» — домик с дугами сигнала, а не тот же домик, что «Главная».
- **Lagoon Files:** мёртвый зашитый адрес реле убран, два отставных временных туннеля игнорируются, даже если сохранены в настройках; без адреса реле остров честно говорит, что сервер файлов недоступен, и где ввести адрес.
- **Очередь Telegram:** отложенные уведомления теперь показываются по одному, с интервалом пять секунд (очередь до 100) — пачка сообщений больше не перезаписывает сама себя за один тик.
- **Чёлка/зима:** новогодний слой клиппится по контуру острова, как сезонный уже клиппился. Геометрия чёлки на Linux (широкие мягкие кубические «ушки», более закруглённые каплевидные углы, чёрный градиент у края) уже была мягче кандидатской Windows, поэтому сохранена как есть, со своими тремя карточками стиля.
- **Микрофон:** проверено — в покое захват ничто не открывает: захват монитора визуализатора стартует только для настоящего виджета на экране при играющей музыке, декор танцует по синтетическому уровню, перечисление микрофона для Discord/приватности — только по явному включению, запись экрана по-прежнему по умолчанию без микрофона. (Паритетный перенос Windows 2.21.0.)

## 2.20.6 — 2026-12-17

- **Microphone left alone:** the pill equaliser no longer opens the monitor capture (parec) when music plays — only a real visualiser widget on screen may; the bars, waves and the character's beat dance on the real level while such a capture already runs and on a gentle synthetic level otherwise (Linux has no render-meter peak without a capture stream). Screen recording no longer records the microphone by default.
- **Telegram messages reach the pill:** Telegram's own popups never enter the desktop notification daemon, and the title watch used to be off while the dbus listener was up — now it always watches the Telegram family, growth of a never-empty unread counter counts too (throttled), a message already shown from a real notification is not shown twice, and a listener that appears later is picked up without a restart.
- **Notch style, like a MacBook but smoother:** a third style card — pure bezel black at the screen edge melting by gradient into the island's colour, wide soft ears, rounder droplet bottom corners; the island grows out of the notch. At a side or on the taskbar the black gradient follows that edge.
- **Optimisation:** live-activity dots, privacy dots, the unread badge and the progress ring are no longer rebuilt 4× a second; the clock and music progress only touch the UI when they change or are visible; the gaze timer sleeps while the island is hidden or behind a full-screen app; the still season picture in light graphics is drawn once, not 30× a second; brightness is polled half as often. (Linux parity port of Windows 2.20.6.)
- **Микрофон не трогается:** эквалайзер пилюли больше не открывает захват монитора (parec), когда играет музыка, — это может только настоящий виджет-визуализатор на экране; столбики, волны и бит персонажа танцуют по настоящему уровню, пока такой захват уже идёт, и по мягкому синтетическому в остальное время (на Linux нет пика render-метра без потока захвата). Запись экрана по умолчанию без микрофона.
- **Сообщения Telegram доходят до пилюли:** собственные попапы Telegram не попадают в демон уведомлений, а слежение за заголовком было выключено при живом dbus-слушателе — теперь оно всегда следит за семейством Telegram, рост вечно ненулевого счётчика тоже считается (с ограничением частоты), сообщение, уже показанное из настоящего уведомления, не показывается дважды, а слушатель, появившийся позже, подхватывается без перезапуска.
- **Стиль «Чёлка», как у MacBook, только сглаженней:** третья карточка стиля — чисто чёрный цвет рамки у края экрана, градиентом переливающийся в цвет острова, широкие мягкие «ушки», более закруглённые каплевидные нижние углы; остров растёт из чёлки вниз. Сбоку и на панели задач чёрный градиент следует за своим краем.
- **Оптимизация:** точки живых активностей, точки микрофона/камеры, бейдж непрочитанных и кольцо прогресса больше не пересобираются 4 раза в секунду; часы и прогресс музыки трогают интерфейс только при изменении или когда видны; gaze-таймер спит, пока остров скрыт или за полноэкранным приложением; неподвижная сезонная картинка в облегчённой графике рисуется один раз, а не 30 раз в секунду; яркость опрашивается вдвое реже. (Паритетный перенос Windows 2.20.6.)

## 2.20.5 — 2026-12-16

- **Auto-layout dictionary:** "руку" and the whole рука/ручка paradigm (руки, рукой, ручку, ручкой and the rest) are never "fixed" into English — "руку" no longer becomes "here" and "руки" no longer becomes "herb", while "here"/"herb" typed in English stay English. (Linux parity port of Windows 2.20.5, with dictionary regression tests.)
- **Словарь автораскладки:** «руку» и вся парадигма рука/ручка (руки, рукой, ручку, ручкой и остальные формы) больше не «исправляются» в английский — «руку» не превращается в "here", а «руки» в "herb", а набранные по-английски "here"/"herb" остаются английскими. (Паритетный перенос Windows 2.20.5, с регрессионными тестами словаря.)

## 2.20.4 — 2026-12-15

- **Hardening from an outside review:** Lagoon Files downloads go through a size-limited verified receiver, external processes are pumped asynchronously so a chatty child cannot deadlock the island, private files are written atomically through an unpredictable 0600 temp file, and the password vault caps KDF iterations and commits an import only after the imported bytes verify. This code was already in the 15 December AppImage; the version number catches up here. (Linux counterpart of Windows 2.20.4; the shared-settings mutex has nothing to apply to on Linux.)
- **Усиления по внешнему ревью:** загрузки Lagoon Files идут через проверяемый приёмник с лимитом размера, внешние процессы качаются асинхронно, чтобы болтливый дочерний процесс не вешал остров, приватные файлы пишутся атомарно через непредсказуемый временный файл 0600, а хранилище паролей ограничивает число итераций KDF и коммитит импорт только после проверки импортированных байтов. Этот код уже был в AppImage от 15 декабря; номер версии догоняет его здесь. (Linux-аналог Windows 2.20.4; mutex общих настроек на Linux применять не к чему.)

## 2.20.3 — 2026-12-15

- **Faster start, pill first:** the published build is ReadyToRun (no JIT-compiling the whole island before the first frame), settings and the language table are read in parallel with Avalonia startup, WebKitGTK starts only at the first web control, and hotkeys/page dots/captions/extras moved after the pill; log.txt now breaks the start down stage by stage ("start: pill ready …", "start: first frame …", "start: deferred done …").
- **Быстрый старт, пилюля первой:** опубликованная сборка — ReadyToRun (без JIT-компиляции всего острова до первого кадра), настройки и таблица языка читаются параллельно со стартом Avalonia, WebKitGTK запускается только при первом веб-контроле, а хоткеи/точки страниц/заголовки/extras уехали после пилюли; log.txt теперь раскладывает старт по этапам («start: pill ready …», «start: first frame …», «start: deferred done …»).

## 2.20.2 — 2026-12-15

- **Island is more compact and neater:** tighter tokens everywhere, the System page is about 15% shorter, the winter scene no longer covers text, and the doubled garland is gone. (Linux parity port of Windows 2.20.0.)
- **Остров компактнее и аккуратнее:** плотнее токены везде, страница «Система» примерно на 15% ниже, зимняя сцена не перекрывает текст, дубль гирлянды убран. (Паритетный перенос Windows 2.20.0.)

## 2.19.0 — 2026-12-15


## 2.18.0 — 2026-12-15

- **Neat garland, smooth edges, more frost:** the New Year garland is smaller and no longer climbs over the tabs, pill and island edges are anti-aliased and clipped to the rounding, and the frost on the pill and island edges is stronger — a proper icy rim, without covering text.
- **Base theme "Winter":** a deep blue night theme with warm yellow light and falling snow, from morstq's picture — now a built-in base theme of the island.
- **Аккуратная гирлянда, сглаженные края, больше инея:** новогодняя гирлянда мельче и больше не налезает на вкладки, края пилюли и острова сглажены и обрезаны по скруглению, а иней по краям пилюли и острова усилен — настоящая морозная кромка, текст не перекрывает.
- **Базовая тема «Зима»:** глубокая синяя ночь, тёплый жёлтый свет и падающий снег, по картинке morstq — теперь встроенная базовая тема острова.

## 2.17.0 — 2026-12-15

- **Mail tab:** sign in to your own mailbox (IMAP/SMTP, app password stored DPAPI-encrypted on your PC), read and reply right inside the island, in the island's own interface. No middleman servers.
- **Your sounds and animations for events:** charging full, download ready, call, notification, timer done, update ready and more — pick a sound and a pill animation per event, or turn it off.
- **Ping monitor:** a live ping graph right in the pill, handy in games, with your own host setting.
- **Вкладка «Почта»:** вход в свою почту (IMAP/SMTP, пароль приложения хранится зашифрованным DPAPI на твоём ПК), чтение и ответы прямо в острове, в интерфейсе острова. Никаких серверов-посредников.
- **Свои звуки и анимации на события:** зарядка полная, загрузка готова, звонок, уведомление, таймер закончился, обновление готово и другие — на каждое событие свой звук и анимация пилюли, можно выключить.
- **Монитор пинга:** живой график пинга прямо в пилюле, удобно в играх, хост настраивается.

## 2.16.0 — 2026-12-15

Everything promised for December 16 and 18, out early.

- **Island position:** top center (as before), left edge, right edge or on the taskbar — pick in Behavior settings.
- **Audio output in one click:** switch speakers/headphones right from the island.
- **Folder widget and six widget sizes:** a folder with your files as a widget, and every widget in six sizes.
- **Temperatures and fans, honestly:** GPU temperature and fan, ACPI zone where Windows exposes them; what Windows does not expose without admin/drivers is labelled as such, never faked.
- **New Year mode:** garland on the island, snow that settles on the pill and shakes off, frost on the edges, fireworks on January 1, a Tree widget. Seasonal, with a toggle.
- **Morning/evening:** the island greets the day with weather and plan, and sums up the evening. With a toggle.
- **Notification rules:** quiet hours, a muted-apps list, and the island edge flashes in the app's color.
- **Положение острова:** сверху по центру (как раньше), у левого края, у правого края или на панели задач — выбор в настройках поведения.
- **Вывод звука в один клик:** переключение колонки/наушники прямо из острова.
- **Виджет «Папка» и шесть размеров виджетов:** папка с файлами виджетом, все виджеты в шести размерах.
- **Температуры и вентиляторы честно:** температура и вентилятор GPU, зона ACPI, где Windows отдаёт; что без админа/драйверов не отдаётся — так и подписано, без фейков.
- **Новогодний режим:** гирлянда на острове, снег оседает на пилюле и осыпается, иней по краям, салют 1 января, виджет «Ёлка». Сезонно, с переключателем.
- **Утро/вечер:** остров встречает день погодой и планом, вечером подводит итог. С переключателем.
- **Правила уведомлений:** тихие часы, список заглушённых приложений, вспышка края острова цветом приложения.

## 2.15.2 — 2026-12-15

- **Clawd's hat sits straight now:** the seasonal hat is anchored to the character frame, its brim rests on the top edge and it follows the walk and the hop. The same fit applies to Claude, the fish and the weather winter hat.
- **Шапка Clawd теперь сидит ровно:** сезонная шапка привязана к кадру персонажа, оправа лежит на верхней кромке и следует за прогулкой и прыжком. Та же посадка у Claude, рыбки и зимней шапки от погоды.

## 2.15.1 — 2026-12-14

- **Faster autostart:** the pill now appears first and heavy initialization is deferred until after it is on screen, and published builds are ReadyToRun pre-compiled instead of JIT-compiling the whole island on every Windows login.
- **Manual update check always answers:** pressing "Check for updates" (settings or Alt+Space) now says "No updates — you have the latest version" out loud when there is nothing new, instead of staying silent. The automatic check stays quiet.
- **Быстрый автозапуск:** пилюля теперь появляется первой, тяжёлая инициализация отложена на после её появления, а публикуемые сборки прекомпилированы ReadyToRun вместо JIT-компиляции всего острова при каждом входе в Windows.
- **Ручная проверка обновлений всегда отвечает:** кнопка «Проверить обновления» (настройки или Alt+Space) теперь вслух говорит «Обновлений нет — у тебя последняя версия», когда нового нет, вместо молчания. Автоматическая проверка по-прежнему тихая.

## 2.15.0 — 2026-12-14

- **The island truly no longer touches the microphone at rest.** Discord call detection is now off by default for everyone and only works if you turn on "Detect Discord calls (microphone check)" yourself in Behavior settings. Before, a stale "microphone in use" registry entry could make the island poll capture devices every few seconds forever — antivirus prompts and lag included. Mic mute state is a pure cache now: reading it never opens the microphone.
- **Lagoon AI provider** in the chat menu, first in the list, no key needed from you — it talks to the Lagoon server. Honest note: the server side is still being set up, so until then Lagoon AI answers that it is not configured yet. "Your own AI" is untouched.
- **Остров теперь по-настоящему не трогает микрофон в покое.** Определение звонков Discord выключено по умолчанию для всех и работает, только если сам включишь «Определять звонки Discord (проверка микрофона)» в настройках поведения. Раньше устаревшая запись «микрофон занят» в реестре могла заставить остров вечно опрашивать устройства каждые несколько секунд — отсюда ругань антивируса и лаги. Состояние mute теперь чистый кэш: его чтение микрофон не открывает вообще.
- **Провайдер Lagoon AI** в меню чатов, первым в списке, ключ от тебя не нужен — он ходит на сервер Lagoon. Честно: серверная часть ещё настраивается, до этого Lagoon AI отвечает, что ещё не настроен. «Свой ИИ» не тронут.

## 2.14.2 — 2026-12-13

- Layout dictionary swept across the whole internet: 364 more chat words and abbreviations in both directions — оке, окей, ладно, поняла, прив, спасиб, хаха, щас, лайк, стрим, скрин, дз, зп, brb, gtg, pog, sus, tldr and hundreds more are never converted away, while typing them in the wrong layout still converts.
- Словарь автораскладки прошёлся по всему интернету: ещё 364 чат-слова и сокращения в обе стороны — оке, окей, ладно, поняла, прив, спасиб, хаха, щас, лайк, стрим, скрин, дз, зп, brb, gtg, pog, sus, tldr и сотни других никогда не конвертируются, а набранные в неверной раскладке по-прежнему исправляются.

## 2.14.1 — 2026-12-13

- Layout switcher dictionary swept by class: question and function words (почему, какая, нужно, будет and friends) and gaming slang (кик, бан, мут, лут, катка, имба, ульт and 50+ more) are never converted away, while gjxtve still becomes почему and rbr becomes кик.
- Словарь автораскладки вычищен по классам: вопросительные и служебные слова (почему, какая, нужно, будет и компания) и игровой сленг (кик, бан, мут, лут, катка, имба, ульт и ещё 50+) никогда не конвертируются, а gjxtve по-прежнему становится «почему» и rbr — «кик».

## 2.14.0 — 2026-12-13

- **Lagoon's own Task Manager:** System tab → "Processes" menu (Alt+Space "task manager"). Apps and background processes grouped like in Windows, same-name processes folded into one group with totals, sorting by name/CPU/memory, search, pause. CPU and memory are honest numbers; mini graphs of CPU, memory and network on top.
- End task with confirmation (critical system processes cannot be ended at all), open file location, process priority, pin the app's window on top. Updates only while the menu is open — zero load at rest.
- **Download video from TikTok and YouTube with quality choice:** Files tab → "Download video" (Alt+Space too). Paste a link, see the title, preview and real qualities with sizes up to 2160p plus audio-only MP3; TikTok without a watermark when it serves a clean format. Progress in the pill, cancel button, files land in Downloads\Lagoon.
- **Свой диспетчер задач:** вкладка «Система» → меню «Процессы» (Alt+Space «диспетчер задач»). Приложения и фоновые процессы сгруппированы как в Windows, одноимённые свёрнуты в группу с суммами, сортировка по имени/процессору/памяти, поиск, пауза. Цифры процессора и памяти честные; сверху мини-графики процессора, памяти и сети.
- Завершение задачи с подтверждением (критичные системные завершить нельзя вообще), открыть расположение файла, приоритет процесса, окно приложения поверх всех. Обновляется только пока меню открыто — в покое ноль нагрузки.
- **Скачивание видео с TikTok и YouTube с выбором качества:** вкладка «Файлы» → «Скачать видео» (и Alt+Space). Вставляешь ссылку — название, превью и реальные качества с размерами до 2160p плюс только аудио MP3; TikTok без водяного знака, когда отдаёт чистый формат. Прогресс в пилюле, кнопка отмены, файлы в Загрузки\Lagoon.

## 2.13.2 — 2026-12-13

- **Smart home sign-in fixed:** the island now captures the Yandex token from the verification page itself — sign in and your devices appear, nothing to copy by hand. A paste field with instructions remains as a fallback.
- **Вход в умный дом починен:** остров теперь сам забирает токен со страницы подтверждения Яндекса — вошёл, и устройства появились, копировать руками ничего не нужно. Поле вставки с инструкцией осталось запасным вариантом.

## 2.13.1 — 2026-12-13

- **"Restart drivers" button** (Win+Ctrl+Shift+B) in Maintenance next to explorer/sound/internet fixes, plus Alt+Space "drivers". The screen blinks for a second.
- **The island no longer touches the microphone at rest:** call detection only polls capture devices when the microphone is already in use, and mic mute state is cached and refreshed in the background — antivirus prompts and UI freezes from slow audio drivers are gone by construction.
- Layout switcher leaves ctrl, alt, shift, esc, tab, del and enter alone.
- **Кнопка «Перезапустить драйверы»** (Win+Ctrl+Shift+B) в «Обслуживании» рядом с проводником/звуком/интернетом, плюс Alt+Space «драйверы». Экран мигнёт на секунду.
- **Остров больше не трогает микрофон в покое:** звонок определяется опросом устройств только когда микрофон уже занят, состояние mute кэшируется и обновляется в фоне — ругани антивируса и зависаний от тормозных аудиодрайверов больше нет по построению.
- Автораскладка не трогает ctrl, alt, shift, esc, tab, del и enter.

## 2.13.0 — 2026-12-13

- **The island comes alive:** spring physics for opening, closing and resizing (same on 60 and 144 Hz), liquid-glass edge with refraction, a rainbow fringe on fast movement and a highlight that follows the cursor. Lens depth, rainbow and frost sliders in Appearance. Launch from a point, notifications drop in like a droplet, countdown digits roll like a drum.
- **Second timer** as a bubble next to the pill; click swaps the timers.
- **Player choice:** tap the player name on the Music tab to pick which player to follow, plus "Open player".
- **Motion setting** — Expressive / Restrained / Off, respecting Windows animation settings; glass simplifies on battery.
- **Hidden panel Ctrl+Alt+Shift+D:** island FPS, frame time, CPU/GPU/RAM, live spring and glass sliders.
- **Smart home sign-in is one button now** — no ClientID to paste; your own access app stays as an optional collapsed section.
- **No more white input fields:** every text field in the island follows the theme.
- **Остров ожил:** пружинная физика раскрытия, сворачивания и смены размера (одинаково на 60 и 144 Гц), жидкое стекло по краю с преломлением, радуга на быстром движении и блик за курсором. Слайдеры глубины линзы, радуги и матовости во «Внешнем виде». Запуск из точки, уведомления падают каплей, цифры отсчёта крутятся барабаном.
- **Второй таймер** пузырём рядом с пилюлей; клик меняет таймеры местами.
- **Выбор плеера:** нажми на название плеера на вкладке «Музыка», чтобы выбрать, за каким следить, плюс кнопка «Открыть плеер».
- **Настройка «Движение»** — Выразительно / Сдержанно / Выкл, с уважением к отключению анимаций в Windows; от батареи стекло упрощается.
- **Скрытая панель Ctrl+Alt+Shift+D:** FPS острова, время кадра, процессор/видеокарта/память, живые слайдеры пружин и стекла.
- **Вход в умный дом теперь одной кнопкой** — ClientID вставлять не нужно; своё приложение доступа осталось необязательным свёрнутым разделом.
- **Больше никаких белых полей ввода:** каждое поле в острове следует теме.

## 2.12.1 — 2026-12-13

- **Compact island.** The expanded island no longer stretches over the whole screen: it stops at 82% of the work area and long pages scroll inside. Cards are denser and sit in two columns.
- **System page split into menus:** System (control center, PC state), Maintenance (autostart, backup, screen time, Windows notifications, explorer/sound/internet fixes) and Network & files (network, Zapret, saved Wi-Fi passwords, disk cleanup, duplicates). The smart home keeps its own tab.
- **Tab bar laid out evenly:** every tab button the same size with equal gaps, the active tab highlighted by a pill background, names in tooltips.
- **Компактный остров.** Развёрнутый остров больше не растягивается на весь экран: останавливается на 82% рабочей области, длинные страницы прокручиваются внутри. Карточки плотнее и в две колонки.
- **Страница «Система» разнесена по меню:** «Система» (пункт управления и состояние компьютера), «Обслуживание» (автозагрузка, бэкап, экранное время, уведомления Windows, починка проводника/звука/интернета) и «Сеть и файлы» (сеть, Zapret, сохранённые пароли Wi-Fi, очистка диска, дубли). У умного дома своя отдельная вкладка.
- **Панель вкладок уложена ровно:** все кнопки вкладок одинаковые с равными промежутками, активная выделяется пилюлей-фоном, названия — в подсказках.

## 2.12.0 — 2026-12-13

- **Smart home tab (Yandex).** A dedicated "Smart home" tab: sign in on Yandex's own page inside the island, your devices appear by room — on/off, brightness, lamp colors with a palette, temperature, modes, sensors and scenarios, like the Yandex app. Honestly signed in the tab: factory reset and adding devices stay in the Yandex app, the official API cannot do them.
- **Lock screen.** A beautiful island-themed lock screen on all monitors with your own code (strong hash, recovery code, attempt pauses, one-time code option). Honestly signed: light protection from curious eyes, the real system lock is Win+L.
- **Living pill:** optional color matched to your wallpaper, the pet walks along the pill and reacts to music and weather, seasonal hats with a toggle.
- **Game mode with a toggle,** AI summary of clipboard text through your own AI, file converter (images, audio, PDF to text), QR codes and QR reading from the screen, Wi-Fi QR for guests and saved Wi-Fi passwords.
- **Android phone screen on the PC** (scrcpy, USB and Wi-Fi), autostart control, duplicate file finder, password leak check (only a hash prefix leaves the PC), OCR from a clipboard image, "Fix the internet" button, explorer/sound restart.
- **Who uses the microphone/camera** by app name, backup reminder with one-click copy, reading mode that dims everything except the active window (Ctrl+Alt+J).
- **Вкладка «Умный дом» (Яндекс).** Отдельная вкладка: вход на собственной странице Яндекса внутри острова, устройства по комнатам — включение, яркость, цвета ламп палитрой, температура, режимы, датчики и сценарии, как в приложении Яндекса. Честно подписано во вкладке: сброс к заводским и добавление устройств остаются в приложении Яндекса, официальный API этого не умеет.
- **Экран блокировки.** Красивый экран в тему острова на все мониторы со своим кодом (сильный хэш, код восстановления, паузы после ошибок, код на один раз). Честно подписано: лёгкая защита от случайных глаз, настоящая блокировка — Win+L.
- **Живая пилюля:** цвет под обои по желанию, питомец гуляет по пилюле и реагирует на музыку и погоду, сезонные шапки с переключателем.
- **Игровой режим с переключателем,** ИИ-пересказ текста из буфера через свой ИИ, конвертер файлов (картинки, аудио, PDF в текст), QR-коды и чтение QR с экрана, QR Wi-Fi гостям и сохранённые пароли Wi-Fi.
- **Экран Android-телефона на компьютере** (scrcpy, USB и Wi-Fi), контроль автозагрузки, поиск дублей файлов, проверка утечек паролей (с компьютера уходит только кусочек хэша), текст с картинки из буфера, кнопка «Починить интернет», перезапуск проводника и звука.
- **Кто использует микрофон и камеру** по имени приложения, напоминание о бэкапе с копией в один клик, режим чтения с затемнением вокруг активного окна (Ctrl+Alt+J).

## 2.11.0 — 2026-12-13

- **Updates are now tiny.** Instead of downloading the whole 87 MB package, the island fetches only the files that actually changed — about 1 MB for a typical update. If anything about the delta does not check out, it honestly falls back to the full download.
- **Cancel button right in the update pill** — stop the download with one click without opening the island.
- **Real-time translator fixed and grown up:** it now translates whole sentences instead of word-by-word mush, and you can pick from 16 languages for both source (or Auto) and target, with a swap button.
- **Music:** radio stations with favorites, your own audio files and playlists, built-in web players for YouTube Music, YouTube, Spotify, SoundCloud, Deezer, Apple Music, Yandex Music and VK Music (sign-in happens on the services themselves), sleep timer, alarm snooze for 9 minutes, a real visualizer in the pill driven by the system sound, and a "What's playing?" button.
- **Weather:** hourly chart for 24 hours and rain warnings ("rain starts in ~N min").
- **System cards:** Windows notification history, network monitor (overall speed and programs with open connections), disk cleanup finder for large files (deletion only to the Recycle Bin after confirmation).
- **Download by link:** paste a link on the Files tab and get the video or audio (mp3) into Downloads\Lagoon.
- **Translate a screen area:** select an area, OCR plus translation, result in the island.
- **Pinned window fixed:** the glowing frame is now thin strips that actually show, follow the window without lag, and the island no longer opens and closes by itself; if Windows refuses to pin, the toast honestly says why.
- More never-convert words: ещё, еще and friends.
- **Обновления стали крошечными.** Вместо всего пакета на 87 МБ остров скачивает только изменившиеся файлы — около 1 МБ на обычное обновление. Если с дельтой что-то не сходится, честно откатывается к полной загрузке.
- **Кнопка «Отмена» прямо в пилюле обновления** — остановить загрузку одним кликом, не открывая остров.
- **Переводчик в реальном времени починен и повзрослел:** теперь переводит предложения целиком вместо пословной каши, а языков — 16 на выбор для исходного (или «Авто») и целевого, с кнопкой смены местами.
- **Музыка:** радиостанции с избранным, свои аудиофайлы и плейлисты, встроенные веб-плееры YouTube Music, YouTube, Spotify, SoundCloud, Deezer, Apple Music, Яндекс Музыки и VK Музыки (вход — на самих сервисах), таймер сна, будильник с «Отложить» на 9 минут, настоящий визуализатор в пилюле от системного звука и кнопка «Что играет?».
- **Погода:** почасовой график на 24 часа и предупреждение о дожде («дождь начнётся через ~N мин»).
- **Карточки системы:** история уведомлений Windows, монитор сети (общая скорость и программы с открытыми соединениями), поиск больших файлов для очистки диска (удаление только в Корзину после подтверждения).
- **Скачивание по ссылке:** вставьте ссылку на вкладке «Файлы» и получите видео или аудио (mp3) в Загрузки\Lagoon.
- **Перевод области экрана:** выделение области, OCR и перевод, результат в острове.
- **Закрепление окна починено:** светящаяся рамка теперь тонкими полосами, реально видна, ходит за окном без лагов, а остров больше не открывается и не закрывается сам; если Windows откажет закрепить, тост честно скажет почему.
- Ещё слова-исключения: ещё, еще и друзья.

## 2.10.0 — 2026-12-12

- **Updates without the installer, and the island does not disappear.** Clicking Update now downloads the new version while the island stays on screen showing an "Updating Lagoon" pill with a progress bar and percent, then swaps its own files in place and the new version takes the old one's place. Works for installed and portable copies alike; the silent installer remains only as a fallback if the in-place swap cannot be done. Downloads are still verified against the SHA-256 digest GitHub publishes.
- **Real-time text translator.** A toggle in Settings › Behavior, an action on Home and the Ctrl+Alt+Y hotkey; off by default. Turn it on and type in any program: finish a word with a space or punctuation and it is replaced by its translation, direction detected from the word itself (fixed RU→EN or EN→RU can be chosen), case and punctuation preserved, a RU→EN badge sits in the pill while it is on. Turn it off and nothing is touched. Passwords and the island itself are never touched; with no network your text stays exactly as typed.
- **More never-convert words** for the layout switcher: тгк, нфт, смм, сео, айти, гпт, промпт, крипта, ютуб, дискорд, гитхаб, докер, линукс, фронт, бэк, девопс, стартап, дедлайн, баг, фича, релиз, бэкап, хостинг and their English pairs.
- **Обновление без установщика, и остров не пропадает.** Клик «Обновить» теперь скачивает новую версию, пока остров остаётся на экране с пилюлей «Обновление Lagoon», полосой прогресса и процентами, затем меняет свои файлы на месте, и новая версия занимает место старой. Работает и для установленной копии, и для portable; тихий установщик остался только запасным вариантом, если свап на месте не удался. Скачанное по-прежнему проверяется по SHA-256, который публикует GitHub.
- **Переводчик текста в реальном времени.** Тумблер в Настройки › Поведение, действие на Главной и горячая клавиша Ctrl+Alt+Y; по умолчанию выключен. Включите и печатайте в любой программе: закончили слово пробелом или пунктуацией — оно заменяется переводом, направление определяется по самому слову (можно выбрать фиксированное RU→EN или EN→RU), регистр и пунктуация сохраняются, в пилюле висит бейдж RU→EN, пока переводчик включён. Выключили — ничего не трогается. Пароли и сам остров не трогаются никогда; без сети текст остаётся ровно как набран.
- **Ещё слова-исключения** автораскладки: тгк, нфт, смм, сео, айти, гпт, промпт, крипта, ютуб, дискорд, гитхаб, докер, линукс, фронт, бэк, девопс, стартап, дедлайн, баг, фича, релиз, бэкап, хостинг и их английские пары.

## 2.9.0 — 2026-12-12

- **Password manager.** A new "Passwords" tab: all your logins in one place with search, one-click copy and a strong-password generator. The vault lives only on your computer, encrypted with AES-256-GCM; the key comes from your master password (PBKDF2, 600,000 iterations) and is never stored or sent anywhere — without the master password nobody can open the vault, not even us. Copied passwords clear themselves from the clipboard after 30 seconds, the vault auto-locks when idle, and export/import is encrypted-only.
- **Layout switching: bigger dictionary, no accidental switches, no phantom Caps.** About 660 more everyday word forms both ways. Code, URLs, emails, camelCase, abbreviations and words with digits are never touched now. And the root cause of "the island turns Caps on by itself" is fixed: it lost track of the real CapsLock state when the key was held and misread Shift+CapsLock, so converted words came out in caps you never typed. Letter case is now preserved exactly as typed.
- **Updates are checked every 30 minutes** instead of every 6 hours, so a new version is offered soon after it comes out.
- **Менеджер паролей.** Новая вкладка «Пароли»: все логины в одном месте с поиском, копированием в один клик и генератором надёжных паролей. Хранилище лежит только на вашем компьютере и зашифровано AES-256-GCM; ключ делается из мастер-пароля (PBKDF2, 600 000 итераций), нигде не хранится и никуда не отправляется — без мастер-пароля хранилище не открыть никому, даже нам. Скопированный пароль сам очищается из буфера через 30 секунд, хранилище блокируется по простою, экспорт и импорт — только зашифрованные.
- **Автораскладка: словарь больше, случайных переключений и фантомного капса нет.** Ещё около 660 повседневных форм слов в обе стороны. Код, URL, email, camelCase, аббревиатуры и слова с цифрами теперь не трогаются. И починен корень «остров сам включает капс»: он терял счёт реальному CapsLock при удержании клавиши и неправильно считал Shift+CapsLock, поэтому сконвертированные слова выходили капсом, которого вы не набирали. Регистр букв теперь сохраняется ровно как набран.
- **Обновления проверяются каждые 30 минут** вместо раза в 6 часов — новая версия предлагается вскоре после выхода.

## 2.8.0 — 2026-12-12

- **Translate selected text — Ctrl+Alt+L.** Select text in any program, press the hotkey (changeable in Settings › Behavior › Hotkeys), and the translation appears in the island with a Copy button. Russian↔English direction is detected by itself, your clipboard is restored untouched. Also on Home and in Alt+Space: "перевести" or "перевести hello world".
- **Quick reminders in one line.** "через 20 минут позвонить", "в 18:30 созвон", "завтра в 9:00 к врачу" — type it on the Timer tab or in Alt+Space. Active reminders are listed with how long is left, can be cancelled, survive restarts, and ring with the island pill and a chime.
- **Pin a window on top — Ctrl+Alt+P.** One window stays above all others: clicking other windows no longer covers it. The pinned window is outlined with a glowing frame in the island theme colour (light blue by default) that follows it as it moves and never blocks clicks. Press again on the same window to unpin, on another to move the pin. Status lives on the System page.
- **Screen time.** A folded "Screen time" card on the System page: today and the week by application, with bars. Counted only while the island runs, idle time and the desktop shell are not counted.
- **Internet speed test.** A "Speed" tile in the Control Center: ping, download and upload measured against Cloudflare, no account needed, honest error when unreachable.
- **Notes and clipboard to your phone.** On the Files tab: send the clipboard or your latest note to your phone through @LagoonFiles_bot, and a paper-plane button on every note. Back the other way: send the bot a lagoon-note*.txt file and it becomes a note in the island; lagoon-clip*.txt lands in your clipboard.
- **Перевод выделенного текста — Ctrl+Alt+L.** Выделите текст в любой программе, нажмите горячую клавишу (меняется в Настройки › Поведение › Горячие клавиши) — перевод появится в острове с кнопкой «Копировать». Направление русский↔английский определяется само, буфер обмена восстанавливается как был. Также на Главной и в Alt+Space: «перевести» или «перевести hello world».
- **Быстрые напоминания одной строкой.** «через 20 минут позвонить», «в 18:30 созвон», «завтра в 9:00 к врачу» — на вкладке Таймер или в Alt+Space. Активные напоминания видны списком с оставшимся временем, отменяются крестиком, переживают перезапуск и звонят пилюлей и звуком.
- **Закрепить окно поверх других — Ctrl+Alt+P.** Одно окно остаётся поверх всех: клики по другим окнам его больше не перекрывают. Закреплённое окно подсвечивается светящейся рамкой в цвете темы острова (по умолчанию светло-синяя), рамка ходит за окном и не мешает кликам. Повторное нажатие на том же окне открепляет, на другом — переносит закрепление. Статус — на странице Система.
- **Экранное время.** Свёрнутая карточка «Экранное время» на странице Система: сегодня и неделя по приложениям, с полосками. Считается только пока остров запущен, простой и рабочий стол не считаются.
- **Проверка скорости интернета.** Плитка «Скорость» в Пункте управления: пинг, загрузка и отдача замеряются по Cloudflare, без аккаунтов, с честной ошибкой при недоступности.
- **Заметки и буфер на телефон.** На вкладке Файлы: отправить буфер обмена или последнюю заметку на телефон через @LagoonFiles_bot, плюс кнопка-самолётик у каждой заметки. Обратно: пришлите боту файл lagoon-note*.txt — он станет заметкой в острове; lagoon-clip*.txt попадёт в буфер обмена.

## 2.7.0 — 2026-12-11

- **T9, like on a phone — off by default.** Settings › Behavior now has a folded T9 card: turn it on and the island fixes your text by itself in other programs — typos (cautiously: only when one obvious correction exists, slang is never "fixed" into polite words), a capital letter at the start of a sentence, a full stop at the end, spaces after punctuation, and a double space becomes a full stop. Each of those has its own switch inside the card. Passwords are never touched.
- **Layout switching now fixes every word, in both directions, slang included.** The built-in list grew by about 300 everyday and colloquial forms the dictionaries do not carry, and a whole class of misses is closed at the root: Russian words with х, б, ю, ж, э, ё or ъ typed in the English layout come out with layout punctuation inside ("yf[eq"), which used to look perfectly plausible to the checker — now it is recognised as a layout mistake. Correct English, abbreviations (пк, тг, вк) and your own exception words are still left alone.
- **Alt+F4 no longer closes the island** — it folds into its pill instead. Quitting is still the tray/menu Exit, as before.
- **Memory, third pass.** Clipboard-history pictures now live as files on disk instead of PNG bytes in RAM, an extra copy of the glass wallpaper is gone, and freed memory returns to Windows more eagerly. Same functions, same look.
- **Т9, как на телефоне, — по умолчанию выключен.** В Настройки › Поведение появилась свёрнутая карточка «Т9»: включите — и остров сам исправляет текст в других программах: опечатки (осторожно: только когда исправление одно и очевидное, сленг в приличные слова не «исправляется»), заглавную букву в начале предложения, точку в конце, пробелы после знаков препинания, а двойной пробел становится точкой. У каждого пункта свой переключатель внутри карточки. Пароли не трогаются.
- **Автопереключение раскладки теперь исправляет все слова в обе стороны, включая сленг.** Встроенный список вырос примерно на 300 повседневных и разговорных форм, которых нет в словарях, а целый класс пропусков закрыт в корне: русские слова с х, б, ю, ж, э, ё или ъ, набранные в английской раскладке, выходят с пунктуацией внутри («yf[eq») и раньше казались проверяльщику вполне правдоподобными — теперь это распознаётся как ошибка раскладки. Правильный английский, сокращения (пк, тг, вк) и ваши слова-исключения по-прежнему не трогаются.
- **Alt+F4 больше не закрывает остров** — он сворачивается в пилюлю. Выход по-прежнему через «Выход» в трее/меню.
- **Память, третий заход.** Картинки в истории буфера обмена теперь лежат файлами на диске, а не PNG-байтами в оперативной памяти, лишняя копия обоев стекла убрана, освободившаяся память возвращается Windows охотнее. Функции и вид — те же.

## 2.6.4 — 2026-12-11

- **Memory, second pass — the number in Task Manager should actually go down now.** The 2.6.2 diet was real (packed dictionary, PNG clipboard), but Windows keeps counting every memory peak in the working set until the system needs the RAM — so the island could look heavier, not lighter. Now, when the island has sat folded as a pill for half a minute, it hands the freed pages back to Windows; the pages the pill itself touches come straight back, everything else stops being counted. The dictionary warmup and clipboard screenshots also release their peak right after finishing, and the icon/lyrics caches are bounded. Same functions, same look, same behavior.
- **Память, второй заход — цифра в диспетчере задач теперь должна реально падать.** Диета 2.6.2 была настоящей (упакованный словарь, буфер в PNG), но Windows продолжает считать каждый пик памяти в рабочем наборе, пока системе не понадобится оперативка, — поэтому остров мог выглядеть тяжелее, а не легче. Теперь, когда остров полминуты сидит свёрнутой пилюлей, он отдаёт освободившиеся страницы Windows: страницы, которые нужны самой пилюле, возвращаются сразу, остальные перестают считаться. Прогрев словаря и скриншоты в буфере тоже отпускают свой пик сразу после работы, а кэши иконок и текстов песен ограничены. Функции, вид и поведение — те же.

## 2.6.3 — 2026-12-11

- **Layout switching fixed for real this time.** Short and everyday words were slipping through — «xt» did not become «че», «nfv» did not become «там», «nj;t» did not become «тоже», «gecnm» did not become «пусть». The root cause: the first word check unpacked the whole 232k-word dictionary inside the keyboard hook itself, and Windows silently drops a hook whose callback runs too long — after that the switcher never fired again. The dictionary now warms up in the background at start, and the frequent words the dictionaries do not carry (че, щас, буду, могут…) joined the built-in list.
- **Choose the island's main page.** Settings › Behavior now has "The island's main page": pick any tab and the island opens on it at launch and when unfolded. Home is the default, as before.
- **Автопереключение раскладки починено по-настоящему.** Короткие и повседневные слова проскакивали: «xt» не становилось «че», «nfv» — «там», «nj;t» — «тоже», «gecnm» — «пусть». Причина была в корне: первая проверка слова распаковывала весь словарь на 232 тысячи слов прямо внутри клавиатурного хука, а Windows молча отключает хук, чей обработчик работает слишком долго, — и переключатель больше не срабатывал вообще. Теперь словарь прогревается в фоне при запуске, а частые слова, которых нет в словарях (че, щас, буду, могут…), добавлены во встроенный список.
- **Выбор главной страницы острова.** В Настройки › Поведение появилась «Главная страница острова»: выберите любую вкладку — остров будет открываться на ней при запуске и при разворачивании. По умолчанию, как раньше, Главная.

## 2.6.2 — 2026-12-11

- **The island eats less RAM — nothing else changed.** The layout switcher's 232k-word dictionary is no longer unpacked into strings in memory (that alone was about 11 MB; it now stays in its packed form, about 2 MB, with the same answers). Pictures in the clipboard history are kept as PNG instead of raw pixels — a full-screen screenshot drops from ~15 MB to the 1-3 MB it takes as a file, and pasting still gives back the exact same picture. And the island now hands freed memory back to Windows eagerly instead of holding it. Same functions, same look, same behavior.
- **Остров ест меньше оперативной памяти — больше ничего не изменилось.** Словарь автораскладки на 232 тысячи слов больше не распаковывается в строки в памяти (это было около 11 МБ; теперь он лежит в упакованном виде, около 2 МБ, ответы те же). Картинки в истории буфера обмена хранятся как PNG, а не сырыми пикселями: скриншот во весь экран — не ~15 МБ, а 1-3 МБ, как файл, а вставка возвращает ровно ту же картинку. И остров теперь сразу отдаёт освободившуюся память Windows, а не держит её про запас. Функции, вид и поведение — те же.

## 2.6.1 — 2026-12-11

- **The Zapret card now starts folded.** On the System page it is a compact row — the title, the service status and an "Expand" button; one click opens the strategies, filters and the rest, another folds it back. The island remembers if you left it expanded.
- **Карточка Zapret теперь свёрнута по умолчанию.** На странице «Система» это компактная строка — заголовок, статус службы и кнопка «Развернуть»; один клик открывает стратегии, фильтры и всё остальное, второй сворачивает обратно. Остров запоминает, если вы оставили её развёрнутой.

## 2.6.0 — 2026-12-11

- **Zapret menu in the island.** The System page now has a Zapret card (Flowseal/zapret-discord-youtube). If Zapret is not on the computer, one button downloads the official release from GitHub and unpacks it. If it is, the island finds your folder and lists every strategy really in it — general, general (ALT), ALT2 and so on up to the last ALT — with the installed one ticked; picking a strategy installs it as the Windows service exactly like service.bat does (Windows asks for administrator rights once). Beside it: remove services, check status, Game Filter (off / TCP / UDP / TCP+UDP), IPSet Filter (none / loaded / any), auto-update check, replace active fakes, update the IPSet list, update the hosts file, check Zapret updates and run the strategy tests. Diagnostics still lives in service.bat itself — the island opens your own file for it.
- **Меню Zapret в острове.** На странице «Система» появилась карточка Zapret (Flowseal/zapret-discord-youtube). Если Zapret на компьютере нет, одна кнопка скачивает официальный релиз с GitHub и распаковывает его. Если есть, остров сам находит вашу папку и показывает все стратегии, которые реально в ней лежат, — general, general (ALT), ALT2 и так далее до последнего ALT, установленная отмечена галочкой; выбор стратегии ставит её службой Windows ровно как service.bat (Windows один раз попросит права администратора). Рядом: убрать службы, проверить статус, Game Filter (выкл. / TCP / UDP / TCP+UDP), IPSet Filter (none / loaded / any), автопроверка обновлений, замена активных фейков, обновление списка IPSet, обновление файла hosts, проверка обновлений Zapret и тесты стратегий. Диагностика по-прежнему живёт в самом service.bat — остров открывает ваш файл.

## 2.5.1 — 2026-12-11

- **Big files through Lagoon Files — up to 500 MB both ways.** Telegram caps bot documents at 50 MB (PC → phone) and 20 MB (phone → PC), so bigger files now travel through the relay server itself: from the PC the bot sends you a one-time download link (valid 24 hours, the file is deleted after download), and to the PC you ask the bot for /upload and send the file through a browser page. Small files still go as plain Telegram documents.
- **Copy the pairing code in one click.** Next to the Lagoon Files pairing code on the Files tab there is now a "Copy the code" button — it puts the code on the clipboard and briefly turns into "Copied".
- **Большие файлы через Lagoon Files — до 500 МБ в обе стороны.** Telegram ограничивает документы ботов 50 МБ (ПК → телефон) и 20 МБ (телефон → ПК), поэтому файлы больше теперь идут через сам сервер-посредник: с компьютера бот пришлёт одноразовую ссылку на скачивание (действует 24 часа, после скачивания файл удаляется), а на компьютер — команда /upload боту и загрузка через страницу в браузере. Маленькие файлы по-прежнему идут обычным документом в Telegram.
- **Код привязки копируется в один клик.** Рядом с кодом привязки Lagoon Files во вкладке «Файлы» появилась кнопка «Копировать код» — кладёт код в буфер обмена и на секунду превращается в «Скопировано».

## 2.3.0 — 2026-12-11

- **Files through the shared @LagoonFiles_bot — no bot of your own needed.** Telegram file transfer no longer asks you to create a personal bot and paste its token. There is now one shared bot, @LagoonFiles_bot, with a small relay server: link this computer to your own chat once with a short code (or the t.me link), and files sent from the island arrive to you personally, while files you send to the bot land on this computer (Downloads\Lagoon, with a notification). Other people's files never reach you and yours never reach them. Limits are Telegram's: up to 50 MB from PC to phone, up to 20 MB from phone to PC. The Wi-Fi QR-code way works as before.
- **Layout switching learned words it must never touch.** Abbreviations and chat slang people write as-is — «пк», «тг», «вк», «впн», «лол», "pc", "vpn", "lol", "wtf" and 100+ more — are no longer "fixed" into gibberish. And Settings → Behavior now has your own exception list: add any word and the island will leave it exactly as typed.
- **Файлы через общий бот @LagoonFiles_bot — свой бот больше не нужен.** Перенос файлов через Telegram больше не просит создавать личного бота и вставлять его токен. Теперь есть один общий бот @LagoonFiles_bot с небольшим сервером-посредником: один раз привяжите компьютер к своему чату коротким кодом (или по ссылке t.me) — и файлы с острова будут приходить именно вам, а файлы, присланные боту, падать именно на этот компьютер (Загрузки\Lagoon, с уведомлением). Чужие файлы к вам не попадут, ваши — к чужим тоже. Лимиты — телеграмные: с ПК на телефон до 50 МБ, с телефона на ПК до 20 МБ. Способ по Wi-Fi с QR-кодом работает как раньше.
- **Автораскладка выучила слова, которые нельзя трогать.** Аббревиатуры и чат-сленг, которые пишут как есть, — «пк», «тг», «вк», «впн», «лол», pc, vpn, lol, wtf и ещё 100+ слов — больше не «исправляются» в абракадабру. А в Настройки → Поведение теперь есть свой список исключений: добавьте любое слово, и остров оставит его ровно как набрано.

## 2.2.2 — 2026-12-11

- **Home is the main page again.** The island used to open on the tab you use most (learned habits — for many people that meant Chats). Now it opens on Home, unless you folded it only seconds ago or something live needs attention (a running timer, a Discord call, something just copied).
- **Главная снова главная страница.** Остров раньше открывался на вкладке, которой пользуются чаще всего (выученные привычки — у многих это были Чаты). Теперь открывается на «Главной», если только вы не свернули его пару секунд назад или что-то живое не требует внимания (работающий таймер, звонок Discord, только что скопированное).
- **Neater tab bar.** With the new Files tab the header got cramped: tab pills are a little more compact now, so the tabs, character, clock and buttons fit inside the island with room to spare.
- **Аккуратная панель вкладок.** С новой вкладкой «Файлы» верхней панели стало тесно: пилюли вкладок теперь компактнее, и вкладки, персонаж, время и кнопки помещаются в остров с запасом, ничего не заходит за рамки.

## 2.2.1 — 2026-12-11

- **Choose your VPN app.** The VPN tile used to open the first app it found (Happ won over everything). Settings → Behavior → "VPN app" now lets you pick Auto, any installed VPN app found on the PC (Sota VPN is now recognised, alongside Happ, Hiddify, v2rayN, Amnezia and others), or your own .exe/.lnk file. The tile shows and opens exactly what you chose; if it disappears, the island honestly falls back to Auto and says so.
- **Choose the VPN server profile.** If Windows has VPN profiles, pick which server profile the tile connects to — in Settings or by right-clicking the VPN tile (connected profile is ticked, click again to disconnect). Inside third-party apps like Sota the server is still chosen in the app itself — the island opens the app and says so plainly.
- **Code signing policy** added to the README (SignPath Foundation application): free code signing provided by SignPath.io, certificate by SignPath Foundation; only GitHub Actions artifacts from tags will be signed.
- **Выбор VPN-приложения.** Плитка VPN раньше открывала первое найденное приложение (Happ побеждал всё). Теперь Настройки → Поведение → «VPN-приложение»: Авто, любое найденное установленное приложение (Sota VPN теперь распознаётся, рядом с Happ, Hiddify, v2rayN, Amnezia и другими) или свой файл .exe/.lnk. Плитка показывает и открывает именно выбранное; если оно пропало — остров честно откатывается на Авто и говорит об этом.
- **Выбор сервера-профиля VPN.** Если в Windows есть VPN-профили, выберите, к какому серверу-профилю подключает плитка, — в настройках или правым кликом по плитке VPN (подключённый отмечен галочкой, повторный клик отключает). Внутри сторонних приложений типа Sota сервер по-прежнему выбирается в самом приложении — остров открывает приложение и честно пишет об этом.
- **Code signing policy** добавлена в README (заявка в SignPath Foundation): бесплатная подпись кода от SignPath.io, сертификат SignPath Foundation; подписываться будут только артефакты GitHub Actions из тегов.

## 2.2.0 — 2026-12-11

- **Files to your phone, two ways.** A new "Files" tab moves files between the PC and the phone. Over Wi-Fi: the island shows a QR code, the phone (same network) opens a page to download shared files and upload its own — token-protected, only while the feature is on. Over Telegram: connect your own bot (token stored encrypted), confirm the chat once, then send files from the island and receive files sent to the bot. Received files land in Downloads\Lagoon. Dragging a file onto the collapsed island offers "To phone".
- **Customisable hotkeys.** Settings → Behavior → "Hotkeys": every shortcut (show/hide, open/collapse, screenshot, recording, theme, command line) can be re-bound by pressing the new combination, disabled, or reset to defaults. Conflicts with other island actions or other programs are reported instead of silently failing.
- **Your own command-line commands.** Settings → Actions → "Custom commands": name a shortcut to a program, website, folder or file, then launch it from the Alt+Space command line by typing its name.
- **Update banner on Home.** When a new version is out, the Home tab shows a banner with an "Update" button (and "Later" to dismiss that version).
- **German, Spanish, Portuguese and Chinese translations completed** — every interface string is now translated in all seven languages.
- **Файлы на телефон, двумя способами.** Новая вкладка «Файлы» переносит файлы между ПК и телефоном. По Wi-Fi: остров показывает QR-код, телефон (та же сеть) открывает страницу — скачать расшаренные файлы и загрузить свои; доступ по токену, только пока функция включена. Через Telegram: подключите своего бота (токен хранится зашифрованным), один раз подтвердите чат — и отправляйте файлы с острова и получайте файлы, присланные боту. Принятые файлы падают в Загрузки\Lagoon. Если перетащить файл на свёрнутый остров — появится действие «На телефон».
- **Настраиваемые горячие клавиши.** Настройки → Поведение → «Горячие клавиши»: каждое сочетание (показать/спрятать, открыть/свернуть, скриншот, запись, тема, командная строка) можно переназначить нажатием нового сочетания, выключить или сбросить к стандартным. Конфликты с другими действиями острова или программами показываются, а не молча не работают.
- **Свои команды в командной строке.** Настройки → Действия → «Свои команды»: дайте имя ярлыку на программу, сайт, папку или файл и запускайте из командной строки Alt+Space по имени.
- **Плашка обновления на Главной.** Когда выходит новая версия, на вкладке «Главная» появляется плашка с кнопкой «Обновить сейчас» (и «Позже», чтобы скрыть эту версию).
- **Немецкий, испанский, португальский и китайский переводы завершены** — теперь каждая строка интерфейса переведена на все семь языков.

## 2.1.7 — 2026-12-11

- **Automatic layout switching got a real dictionary.** Lagoon now carries built-in Russian (~146k words) and English (~86k words with forms) dictionaries — over 230k words in about 0.5 MB. A word typed in the wrong layout converts whenever the other reading is a real dictionary word ("rkfdbfnehf" → «клавиатура», "цштвщцы" → "windows"), and a word that exists in the typed language is never touched ("her" stays "her", not «рук»; «ок» stays «ок», not "jr").
- **Автопереключение раскладки получило настоящий словарь.** В Lagoon теперь встроены русский (~146 тыс. слов) и английский (~86 тыс. слов с формами) словари — больше 230 тыс. слов примерно в 0,5 МБ. Слово, набранное не в той раскладке, переводится, когда другое прочтение — настоящее словарное слово (rkfdbfnehf → «клавиатура», «цштвщцы» → windows), а слово, которое существует в набранном языке, никогда не трогается (her остаётся her, а не «рук»; «ок» остаётся «ок», а не jr).

## 2.1.6 — 2026-12-11

- **Automatic layout switching now converts (almost) everything.** Short words convert too ("ns" → «ты», "еру" → "the"), the built-in word list grew to 1100+ common Russian and English words ("gecnm" → «пусть», "xnj" → «что»), and the plausibility check learned which letter pairs never occur in real words. Correct text is still left alone ("hello", "privet", "wasd", "vs" stay as typed).
- The layout hook now lives on its own thread, so a busy island animation can never make Windows silently drop it.
- **Автопереключение раскладки теперь переводит (почти) всё.** Короткие слова тоже переводятся (ns → «ты», «еру» → the), встроенный список вырос до 1100+ частых русских и английских слов (gecnm → «пусть», xnj → «что»), а проверка правдоподобия выучила, каких сочетаний букв в настоящих словах не бывает. Правильный текст по-прежнему не трогается (hello, privet, wasd, vs остаются как есть).
- Хук раскладки теперь живёт в отдельном потоке: занятая анимация острова не сможет сделать так, что Windows молча его отключит.

## 2.1.5 — 2026-12-11

- **Automatic layout switching (like Punto Switcher).** A word typed in the wrong layout fixes itself when the word ends: "ghbdtn" becomes «привет» and the layout switches to Russian, "руддщ" becomes "hello" and the layout switches to English. Works in other programs; Lagoon itself and password fields are never touched, and correct text is left alone (a built-in list of common words plus a plausibility check). On by default; toggle in Settings → Behavior → "Automatic layout switching".
- **Settings → Behavior now explains the games switch**: turning "Hide in games and full-screen mode" off keeps the island over games instead of hiding it.
- **Автопереключение раскладки (как Punto Switcher).** Слово, набранное не в той раскладке, исправляется само, когда слово заканчивается: ghbdtn станет «привет», а раскладка переключится на русскую; «руддщ» станет hello с переключением на английскую. Работает в других программах; сам остров и поля паролей не трогаются, правильный текст не меняется (встроенный список частых слов плюс проверка правдоподобия). Включено по умолчанию; переключатель — Настройки → Поведение → «Автопереключение раскладки».
- **В Настройки → Поведение добавлено пояснение к кнопке про игры**: если выключить «Прятать в играх и полноэкранном режиме», остров не убирается в играх и остаётся поверх.

## 2.1.4 — 2026-12-11

- **Portable copy updates itself.** Until now only the installed copy could update in place; a portable copy just opened the release page and the island had to be closed by hand to swap the files. Now the portable copy downloads the new zip (verified against GitHub's SHA-256), unpacks it, exits, and the unpacked helper swaps the files and starts the new version. One click on "Update" — nothing to close, nothing to unpack by hand.
- **Portable-версия обновляется сама.** Раньше сама обновлялась только установленная копия; portable просто открывала страницу релиза, и остров приходилось выключать вручную, чтобы заменить файлы. Теперь portable сама скачивает новый архив (проверяется по SHA-256 от GitHub), распаковывает его, завершается, а распакованный помощник заменяет файлы и запускает новую версию. Один клик «Обновить» — ничего выключать и распаковывать вручную не нужно.

## 2.1.3 — 2026-12-11

- **Pin at the top centre.** A button in Settings → Behavior, next to the static-island switch: the island floats to the exact top centre of the screen and pins itself there — it cannot be dragged, does not float to per-program places and does not follow the mouse to another monitor until "Lock in place" is turned off.
- **Закрепить наверху по центру.** Кнопка в Настройки → Поведение, рядом со статичным островом: остров уезжает ровно наверх в середину экрана и закрепляется там — его нельзя перетащить, он не уезжает на места отдельных программ и не следует за курсором на другой монитор, пока не выключено «Закрепить на месте».

## 2.1.2 — 2026-12-11

- **Static island.** A new switch in Settings → Behavior, right under "Hide in games and full screen": the island stops moving — no waves, no swaying to the music, no reaching for the cursor. It just sits still. Off by default; the live edge, music waves and liquid waves keep their own switches and come back when static mode is off.
- **Статичный остров.** Новый переключатель в Настройки → Поведение, сразу под «Прятать в играх и полноэкранном режиме»: остров перестаёт двигаться — без волн, покачивания в такт музыке и тяги за курсором, просто стоит на месте. По умолчанию выключен; живой отклик, волны от музыки и живые волны сохраняют свои переключатели и возвращаются, когда статичный режим выключен.

## 2.1.1 — 2026-11-24

- **Clawd is the default character.** The orange pixel guy (Claude Code) now lives in the pill on a fresh install instead of the plain eyes; the full gallery of characters is still in Settings.
- **Мордочка по умолчанию — Clawd.** Оранжевый пиксельный человечек (Claude Code) теперь живёт в пилюле на свежей установке вместо обычных глазок; вся галерея персонажей по-прежнему в Настройки.
- **Release step fixed.** The workflow now has `contents: write` permission, so the Release step can create the GitHub release; without it the tag build failed with 403.

- **Less load in full-screen games.** In 2.1.0 the glass kept taking pictures of the screen 4–5 times a second over a game, and the island kept redrawing with the music and re-raising itself; this could show up as small freezes. With a full-screen game in front the island now takes no pictures (it turns solid), stops its waves, equaliser and pull to the cursor, re-raises itself only when the game has really covered it, and the FPS pill changes once a second and doesn't resize for every digit. Measured on a test window: pictures 4.6 → 0 a second, island redraws 84 → 0 a second, music playing. Everything comes back when you leave the game. Games in an ordinary window are not recognised.

- **Меньше нагрузки в полноэкранных играх.** В 2.1.0 стекло и поверх игры снимало экран 4–5 раз в секунду, а остров перерисовывался под музыку и постоянно поднимал себя наверх; это могло давать микрофризы. Теперь, когда впереди полноэкранная игра, остров не делает снимков (становится сплошным), не рисует волны, эквалайзер и притяжение к курсору, поднимает себя, только если игра его действительно закрыла, а пилюля с FPS меняется раз в секунду и не меняет ширину из-за каждой цифры. Замер на тестовом окне с музыкой: снимки 4,6 → 0 в секунду, перерисовки 84 → 0 в секунду. После выхода из игры всё возвращается. Игры в обычном окне не распознаются.

## 2.1.0 — 2026-11-24

- **Smooth glass.** The glass's picture of what's behind the island used to change about once a second (and every six seconds folded), and dropped out while you dragged the island. Now it is taken on a thread of its own up to 20 times a second while the island is open, 4–5 times folded, and under twice a second when nothing behind moves; a new picture fades in over the old one instead of jumping. Measured (liquid glass, Ryzen 7 2700): open over a moving picture 2–3 % CPU, folded about 1 %, the UI thread spends 0.2 ms per picture instead of 1.7 ms.
- **Liquid glass bends on the graphics card**: the lens at the rim was worked out pixel by pixel on the processor for every picture; now a shader does it, with the same look.
- **The glass stays on while you drag the island**: the picture stays where it was taken and slides back as the island moves, so what's behind stands still. Measured while dragging: glass on in 98 % of frames at a normal pace (it was off), at a very fast flick the glass fades to the solid colour for a moment.
- **Two new glass themes** in Settings → Appearance: "See-through" — what is behind the island shows as it is under a tint, with no pictures taken at all — and "Matte" — strongly frosted glass, the tint thick enough for the text over this backdrop. Each has its own "Glass density".
- **Music right in the island**: the Music tab has a row of sources — YouTube Music, YouTube, Spotify, SoundCloud, Deezer, Apple Music, internet radio and your own files — with one search and a Playlists button. A service opens as its own site inside the island, with your own sign-in, under a one-line player; folded, it plays on. Radio stations can be kept with ♥, folders of your files are playlists. Nothing is loaded until you open it; after five minutes without music the player closes and frees its memory.
- **Liquid glass is glass now, not a dark panel**: a clear tint (near-black 0.32 in the dark theme, white 0.14 in the light one), a soft blur, richer colours, a 1 px ring with a brighter line along the top, and a clear band at the rim that bends what is behind. Tiles, chips, buttons and notification cards are panes of the same glass over one picture. The tint follows the backdrop: over a bright page the dark glass gets only as dense as the text needs. "Glass density" in Settings → Appearance goes from clear to nearly opaque; other themes keep their own tint.
- **Yandex Music**: the app has its own name on the island and its own volume; lyrics of an artist written in Cyrillic are found under the Latin spelling too.

### По-русски
- Плавное стекло. Картинка того, что за островом, раньше обновлялась примерно раз в секунду (а в свёрнутом — раз в шесть секунд) и пропадала, пока остров перетаскивают. Теперь она снимается в отдельном потоке до 20 раз в секунду у раскрытого острова, 4–5 раз у свёрнутого и реже двух раз, когда за островом ничего не движется; новая картинка плавно проступает поверх старой, а не меняется скачком. Замер (жидкое стекло, Ryzen 7 2700): раскрытый остров над движущейся картинкой — 2–3 % процессора, свёрнутый — около 1 %, поток интерфейса тратит на картинку 0,2 мс вместо 1,7 мс.
- Жидкое стекло преломляет на видеокарте: линза по краю считалась на процессоре по пикселю для каждой картинки, теперь это делает шейдер, вид тот же.
- Стекло не пропадает, пока остров перетаскивают: картинка остаётся там, где её сняли, и сдвигается обратно вслед за островом, так что фон стоит на месте. Замер при перетаскивании: стекло видно в 98 % кадров при обычной скорости (раньше выключалось); при очень резком броске стекло на мгновение плавно переходит в сплошной цвет.
- Две новые стеклянные темы в Настройки → Внешний вид: «Полупрозрачная» — то, что за островом, видно как есть под тоном, без единого снимка экрана, — и «Матовая» — сильно размытое стекло, тон ровно такой плотный, чтобы читался текст. У каждой своя «Плотность стекла».
- Музыка прямо в островке: во вкладке «Музыка» — ряд источников (YouTube Music, YouTube, Spotify, SoundCloud, Deezer, Apple Music, интернет-радио и свои файлы), общий поиск и кнопка «Плейлисты». Сервис открывается своим сайтом внутри островка, с вашим собственным входом, под плеером в одну строку; свёрнутый остров продолжает играть. Станции сохраняются сердечком, папки ваших файлов — плейлисты. Пока вы ничего не открыли, ничего не загружается; через пять минут без музыки плеер закрывается и освобождает память.
- Жидкое стекло теперь стекло, а не тёмная панель: прозрачный тон (почти чёрный 0,32 в тёмной теме, белый 0,14 в светлой), мягкое размытие, цвета насыщеннее, кольцо в 1 px с более яркой линией сверху и прозрачная полоса у края, которая преломляет фон. Плитки, чипы, кнопки и карточки уведомлений — такое же стекло поверх одной картинки. Тон следит за фоном: над светлой страницей тёмное стекло становится плотнее ровно настолько, чтобы текст читался. «Плотность стекла» в Настройках → Внешний вид — от прозрачного до почти сплошного; у других тем тон свой, прежний.
- Яндекс Музыка: у приложения своё название на острове и своя громкость; слова исполнителя, записанного кириллицей, находятся и под латинским написанием.

## 2.0.1 — 2026-11-23

- **Fixed: memory kept growing past 1 GB.** Every second the island asked Windows for the sound devices anew (for the wave and for "is Discord in a call") and never let them go; each one kept a piece of memory Windows couldn't take back. Measured: in one minute 2.0.0 left 302 of them behind, 2.0.1 keeps one.
- **Fixed: karaoke in Chinese, Japanese and Korean lit up in random places**, and in any language the part before a dash lit up on its own. Now one edge of light runs across the whole line in every script, Chinese and Japanese commas and full stops are pauses, and a line sung twice in a row starts its light over instead of standing lit.
- **Fixed: closing notifications shook and folded the island.** Close cards one after another with × or a swipe: the island keeps its size while the pointer is on the cards and shrinks once when it leaves. New: "Clear all" next to "Show all".
- **Notices no longer fold the open island**: a message, Claude Code, "widget removed — undo", a liked track, repeat — while the island is open they come as a little island of their own beside it; a click does what the notice does.
- **Fixed: page dots drawn over the tab icons** after changing the tabs in Settings → Layout, and the highlight under the tabs sliding a quarter of a tab off the chosen one.
- **Fixed: the glass thinned at the tip of a drip** when the edge waves with the music. New: "Waves from the music" (Settings → Layout) turns the music's waves off and keeps the ones from touches.
- **Claude Code: "Connected" now means events arrive.** The status says whether the hooks are waiting for their first event (restart open sessions), working (with the time of the last event) or the port is busy; "Check" runs the installed hook the way Claude Code does and says what happened. The same for Codex. Problems go to `%USERPROFILE%\.lagoon\hook.log`.
- **No more hidden PowerShell** — antivirus programs complained about it: Claude Code's and Codex's hooks now run Lagoon itself (about 0.3 s per event instead of 1.6 s), and the two steps that need administrator rights (FPS access, the equaliser) start Lagoon through the usual Windows prompt.
- **The command bar's shortcut can be changed or turned off**: Settings → Behavior — Alt+Space (as before), Ctrl+Alt+Space, Ctrl+Shift+Space or off.
- **Screenshots**: File Explorer no longer opens after saving unless you turn it on; "After a screenshot" can save and copy it without any window, only a short notice. In a full-screen game a screenshot never opens a window, so the game keeps its focus.
- **Liked tracks open where they were playing**: a click in the liked list opens the track in Spotify, YouTube Music, Yandex Music, Apple Music, SoundCloud, VK or Deezer — wherever it was playing (as a search: Windows doesn't tell which track page it was).
- **Fixed: the island got in the way of games.** Throwing the mouse to the top of the screen in a game landed on the island: it swelled, opened, and a click took the game's focus away. Now the island makes way for the cursor (Settings → Behavior → "Make way for the cursor", on by default): a cursor flying across it over another window finds it see-through, and clicks go to the window under it; rest the cursor on it or push it to the top edge and it comes back. In full-screen games it stays out of the way the whole time the cursor is over it.
- **Its own place for each program** (Settings → Behavior, off by default): move the island while a program is in front, and it remembers that place — whenever that program is in front again, the island floats there, and back to its usual place for the others. "Align to center" in the island's menu gives that program back the usual place.
- **Smaller things**: sliders save their value once you let go instead of on every step; the Gemini key is stored encrypted for your Windows user and never written to the log; a start menu folder Windows doesn't let anyone read no longer stopped the search for programs; the privacy policy lists every service, in Russian too.

### По-русски
- Исправлено: память со временем вырастала больше 1 ГБ. Каждую секунду остров заново спрашивал у Windows звуковые устройства (для волны и для «идёт ли звонок в Discord») и не отпускал их; каждое держало кусочек памяти, который Windows не могла забрать. Замер: за минуту 2.0.0 оставлял 302 таких объекта, 2.0.1 держит один.
- Исправлено: караоке на китайском, японском и корейском заполнялось с произвольных мест, а на любом языке часть перед тире загоралась отдельно. Теперь один край света бежит по всей строке на любой письменности, китайские и японские запятые и точки — паузы, а строка, спетая два раза подряд, начинает свет заново, а не стоит залитой.
- Исправлено: при закрытии уведомлений остров дёргался и сворачивался. Закрывайте карточки подряд крестиком или свайпом — пока курсор на карточках, остров не меняет размер и уменьшается один раз, когда курсор ушёл. Новое: «Очистить все» рядом с «Показать все».
- Уведомления больше не сворачивают раскрытый остров: сообщение, Claude Code, «виджет убран — вернуть», избранное, повтор — пока остров раскрыт, они появляются отдельным маленьким островком сбоку; нажатие делает то же, что уведомление.
- Исправлено: точки страниц рисовались поверх иконок вкладок после изменения вкладок в Настройки → Раскладка, а подсветка под вкладками съезжала с выбранной на четверть вкладки.
- Исправлено: стекло становилось тоньше на кончике «капли», когда край качается в такт музыке. Новое: «Волны от музыки» (Настройки → Раскладка) — можно выключить волны от музыки и оставить волны от касаний.
- Claude Code: «Подключено» теперь значит, что события приходят. Статус говорит, ждут ли хуки первого события (перезапустите открытые сессии), работают ли (со временем последнего события) или занят порт; «Проверить» запускает установленный хук так же, как Claude Code, и сообщает, что получилось. То же для Codex. Ошибки пишутся в `%USERPROFILE%\.lagoon\hook.log`.
- Больше никакого скрытого PowerShell, на который жаловались антивирусы: хуки Claude Code и Codex теперь запускают сам Lagoon (около 0,3 с на событие вместо 1,6 с), а два шага с правами администратора (доступ к FPS и эквалайзер) запускают Lagoon через обычный запрос Windows.
- Сочетание командной строки можно сменить или выключить: Настройки → Поведение — Alt+Space (как было), Ctrl+Alt+Space, Ctrl+Shift+Space или «Выкл».
- Скриншоты: Проводник после сохранения больше не открывается, если его не включить; «После снимка» можно сохранять и копировать без окна, только с коротким уведомлением. В полноэкранной игре снимок никогда не открывает окно — игра не теряет фокус.
- Избранное открывается там, где играло: нажатие на песню в списке открывает её в Spotify, YouTube Music, Яндекс Музыке, Apple Music, SoundCloud, VK или Deezer — там, где она звучала (как поиск: Windows не сообщает, какая это была страница трека).
- Исправлено: остров мешал играм. Мышь, брошенная в игре к верху экрана, попадала на остров: он раздувался, раскрывался, а щелчок забирал у игры фокус. Теперь остров уступает курсору (Настройки → Поведение → «Уступать курсору», включено): курсор, пролетающий по нему над другим окном, находит его прозрачным, и щелчки уходят окну под ним; задержите курсор или упритесь в верхний край — и остров вернётся. В играх на весь экран он не мешает всё время, пока курсор над ним.
- Своё место для каждой программы (Настройки → Поведение, по умолчанию выключено): передвиньте остров, пока программа впереди, — он запомнит это место и, когда она снова впереди, сам уедет туда, а для остальных вернётся на обычное место. «Выровнять по центру» в меню острова возвращает этой программе обычное место.
- Мелочи: ползунки сохраняют значение, когда их отпустили, а не на каждом шаге; ключ Gemini хранится зашифрованным для вашего пользователя Windows и никогда не попадает в журнал; папка меню «Пуск», которую Windows никому не даёт читать, больше не обрывает поиск программ; политика конфиденциальности перечисляет все сервисы, теперь и по-русски.

## 2.0.0 — 2026-11-20

- **Desktop widgets — more than 30 of them**: music (with a live visualizer, synced lyrics and an equalizer through Equalizer APO), weather, clocks, world time, calendar and month, photos, notes you type right on the glass, to-do, reminders, countdown, timer, stopwatch, Do not disturb, calculator, volume, apps, clipboard, quick actions, system (2-minute graphs, the graphics card's temperature, a warning only on real overheating), processes, CPU, GPU, memory, disk, network, battery, water, breathing and the moon. Each comes in S, M or L, snaps to a grid and opens up when clicked; recolour it, pick its accent and how much glass it has — the glass blurs the wallpaper under it and bends it a little at the rim, live wallpapers included. Save a set and bring it back in one click. The "Widgets" tab of the island lists them all. Full-screen games and videos pause them, and a widget under windows does no work.
- **Settings numbers are scrubbers**: island size, corner roundness, idle transparency, wave strength, the AI assistant's volume, and the widgets' glass (refraction, blur, a widget's glass) are now one bar each with the name on the left and the value on the right — grab it anywhere and drag, or use the arrow keys; a thin capsule at the fill's edge wakes up while you hover or drag. Music and volume keep the jelly sliders. After SmoothUI's Scrubber, same timings.
- **Claude Code's plan on the Home page**: when Claude Code keeps a task list, the open island shows it live — a light streak runs under the step it is on, a finished step's box turns green and draws its check, the row dims, and "3/5" counts what is done. A finished plan goes away after 10 minutes. Lagoon adds one more Claude Code hook for this (PostToolUse, only for the task list tools, run in the background so Claude never waits). After SmoothUI's AI task list, same timings.
- **Notifications stay on the Home page**: messages, Claude Code, timers, alarms, downloads, calendar and updates the island has shown (or could not show while it was hidden) gather in a stack of cards on the open island's Home page. Folded, two more cards peek out under the newest; hover or "Show all" fans them out. Swipe a card sideways to dismiss it, or click it to open what the notification opened. Kept in memory only, up to 12. After Kokonut UI's Notification stack (MIT), same timing and springs.
- **Menus grow out of a pill**: every right-click menu (the island, the tray, widgets) springs open from a small pill at the pointer — width first, then height — and its items rise in one after another. New in Settings > Layout > "Shape and look": "Menu button ☰ in the island header" — the same island menu from a button whose lines turn into a cross while it is open. After designbookmark's Dynamic menu, same springs.
- **Copy buttons say it worked**: Copy in the Claude window and the text tools, the reports on the Check page and in Settings, and the notes' copy icon — the icon turns into a check, the word rolls up to "Copied" and the button springs to fit, then rolls back; no separate notice any more. After designbookmark's Copy button, same springs.
- **Dropping a file on the island comes alive**: the circle wakes up when a file comes near, gulps it on the drop, and making a ZIP or converting pictures now shows real progress on a ring around a percentage ("12 MB of 40 MB"), ending green with a check while the two lines roll over to the result. The work runs in the background (before, the island froze while it zipped) and the island stays open until it is done. After designbookmark's File drop, same springs.
- **A liquid "+" for apps**: the "+" in Home → Apps pours out bubbles — Find, File, Folder, Downloads — fused to it like liquid while close; a bubble can be pulled out on a rubber band; picking one pulls them back in and the "+" turns into a pill saying what was added. After designbookmark's Goo menu, same springs.
- **The song's name has weight**: in the Music tab the letters near the mouse grow bold, and while the music plays a swell of bold rolls through the name by itself; on pause it rests. After designbookmark's Weight wave, same springs.
- **A rubber pill under the tabs**: the island's tabs and the Settings menu have one highlight that travels to the chosen tab and stretches like rubber on the way (its leading edge is quick, the trailing one lazy), the chosen icon pops, and the pill can be dragged along the tabs. After designbookmark's Rubber dock, same springs.
- **Jelly sliders**: every slider (the song's seek bar in the Music tab, music and app volume, the music widget, the settings) now has a jelly thumb: it follows the mouse on a spring and stretches with its speed, a drop with the value rises out of it while you drag, leaning the way you pull, and past either end it meets rubber and springs back. On the seek bar the drop shows the time, and the song jumps when you let go. The music volume has a scale under it, the marks you passed light up. After designbookmark's Jelly slider, same springs.
- **The island morphs like Morph island**: width and height are separate springs (380/24 and 300/22, after designbookmark's Morph island), so every change lands sideways first and then drops into place; the width gives a little while the height moves fast, the folded pill dips to 0.96 when pressed and gets a small push on every change, and the content swaps with a soft blur. "Fast" keeps the feel, only quicker; with "springy" off or Windows' reduced animations it glides without overshoot.
- **The cover is a record**: in the Music tab and on the music widget (M and L) the cover turns like a vinyl record while the music plays and stops where it is on pause; the ring around it is how far the song is, the middle of the record plays and pauses, and thin bars beside the title pulse with the music. After SmoothUI's "Music toggle" (MIT); with Windows' "Animation effects" off it stays still.
- **FPS only in the games you choose**: Settings → Behavior, under "FPS and load in games" — turn on "Only in the programs I choose" and add your games: from the list of running programs, or any .exe or a whole folder on disk with "Program…" / "Folder…" (any game, even one without a shortcut; a folder covers everything started from inside it). The same buttons are under "Hide the island in front of programs". Other full-screen programs then hide the island instead of showing the FPS pill.
- **No FPS pill over browsers and File Explorer**: Chrome, Edge, Firefox, Opera, Brave, Vivaldi, Yandex Browser and Explorer in full screen never count as games; with "FPS and load in games" on, the island simply hides over them.

### По-русски
- Виджеты на рабочем столе — больше 30: музыка (с живой визуализацией, синхронным текстом и эквалайзером через Equalizer APO), погода, часы, мировое время, календарь и месяц, фото, заметка, которую пишешь прямо на стекле, список дел, напоминания, обратный отсчёт, таймер, секундомер, «Не беспокоить», калькулятор, громкость, приложения, буфер обмена, быстрые действия, система (графики за 2 минуты, температура видеокарты, предупреждение только при настоящем перегреве), процессы, процессор, видеокарта, память, диск, сеть, батарея, вода, дыхание и луна. У каждого размер S, M или L, он встаёт по сетке и раскрывается по нажатию; можно перекрасить, выбрать акцент и насыщенность стекла — стекло размывает обои под собой и чуть преломляет их по краю, живые обои тоже. Удачный набор сохраняется и возвращается одним нажатием. Все виджеты — во вкладке острова «Виджеты». В играх и видео на весь экран они на паузе, а виджет под окнами ничего не считает.
- Числа в настройках — скрабберы: размер острова, скругление, прозрачность в покое, сила волн, громкость ИИ-ассистента и стекло виджетов (преломление, размытие, насыщенность у виджета) стали полосой с названием слева и значением справа — тяните за любое место или жмите стрелки; тонкая палочка у края заливки оживает при наведении и перетаскивании. Музыка и громкость остаются «желейными». По мотивам Scrubber от SmoothUI, те же тайминги.
- План Claude Code на «Главной»: когда Claude Code ведёт список задач, раскрытый остров показывает его вживую — под текущим шагом бежит светлая полоска, у готового шага рамка зеленеет и рисуется галочка, строка бледнеет, а «3/5» считает сделанное. Законченный план уходит через 10 минут. Для этого Lagoon добавляет Claude Code ещё один хук (PostToolUse, только для инструментов списка задач, в фоне — Claude его не ждёт). По мотивам AI task list от SmoothUI, те же тайминги.
- Уведомления остаются на «Главной»: сообщения, Claude Code, таймеры, будильники, загрузки, календарь и обновления, которые показал остров (или не смог показать, пока был спрятан), складываются стопкой карточек на «Главной» раскрытого острова. Сложенная стопка показывает края ещё двух карточек под последней; наведите мышь или нажмите «Показать все» — раскроется. Карточку можно смахнуть в сторону или нажать — откроется то же, что открывало уведомление. Хранятся только в памяти, до 12 штук. По мотивам Notification stack от Kokonut UI (MIT), те же тайминги и пружины.
- Меню вырастают из «таблетки»: любое меню правой кнопки (остров, трей, виджеты) пружиной раскрывается из маленькой таблетки у курсора — сначала в ширину, потом в высоту, — а пункты появляются один за другим. Новое в Настройках > Раскладка > «Форма и вид»: «Кнопка меню ☰ в заголовке острова» — то же меню острова по кнопке, её полоски превращаются в крестик, пока меню открыто. По мотивам Dynamic menu от designbookmark, те же пружины.
- Кнопки копирования сами говорят, что сработало: «Копировать» в окне Claude и в инструментах текста, отчёты на странице «Проверка» и в Настройках, значок копирования у заметок — значок становится галочкой, слово перекатывается в «Скопировано», кнопка пружиной подстраивает ширину и потом возвращается; отдельное уведомление больше не всплывает. По мотивам Copy button от designbookmark, те же пружины.
- Бросок файла на остров ожил: кружок «просыпается», когда файл рядом, «глотает» его при броске, а сжатие в ZIP и конвертация картинок показывают настоящий прогресс кольцом с процентами («12 МБ из 40 МБ») и заканчиваются зелёной галочкой, пока строки перекатываются на результат. Работа идёт в фоне (раньше остров замирал на время сжатия), остров не сворачивается, пока она не закончится. По мотивам File drop от designbookmark, те же пружины.
- Жидкий «+» для приложений: «+» в «Приложениях» на Главной выпускает капли — «Найти», «Файл», «Папка», «Загрузки», — слитые с ним, как жидкость, пока рядом; каплю можно оттянуть на резинке; выбранная втягивает остальные обратно, а «+» перетекает в плашку с тем, что добавлено. По мотивам Goo menu от designbookmark, те же пружины.
- У названия песни есть «вес»: во вкладке «Музыка» буквы рядом с мышью становятся жирными, а пока играет музыка, по названию сама катится волна жирности; на паузе — затихает. По мотивам Weight wave от designbookmark, те же пружины.
- Резиновая подсветка вкладок: у вкладок острова и меню Настроек одна подсветка, которая переезжает к выбранной вкладке и по пути тянется как резина (передний край быстрый, задний ленивый), значок выбранной подпрыгивает, а саму подсветку можно протащить по вкладкам. По мотивам Rubber dock от designbookmark, те же пружины.
- Желейные ползунки: у всех ползунков (перемотка песни во вкладке «Музыка», громкость музыки и программ, виджет музыки, настройки) бегунок теперь как желе — тянется за мышью на пружине и вытягивается от скорости, при перетаскивании из него «выдувается» капля со значением и наклоняется туда, откуда тянут, а за краями встречает резину и отскакивает. На перемотке в капле — время, а песня перескакивает, когда отпускаете. Под громкостью музыки — шкала, пройденные риски подсвечиваются. По мотивам Jelly slider от designbookmark, те же пружины.
- Остров двигается как Morph island: ширина и высота — отдельные пружины (380/24 и 300/22), поэтому любое изменение сначала доезжает вбок, а потом опускается на место; пока высота быстро меняется, ширина чуть отдаёт, свёрнутая пилюля при нажатии сжимается до 0,96 и слегка вздрагивает при смене состояния, а содержимое сменяется с мягким размытием. «Быстрая» сохраняет характер, только быстрее; без «пружинистости» или с уменьшенной анимацией Windows — без перелёта.
- Обложка — пластинка: во вкладке «Музыка» и на виджете музыки (M и L) обложка крутится как винил, пока играет музыка, и замирает на паузе; кольцо вокруг — сколько песни прошло, середина пластинки — пауза и воспроизведение, а тонкие полоски у названия пульсируют в такт. По мотивам «Music toggle» от SmoothUI (MIT); при выключенных «Эффектах анимации» Windows всё неподвижно.
- FPS только в выбранных играх: Настройки → Поведение, под «FPS и нагрузка в играх» — включите «Только в выбранных программах» и добавьте свои игры: из списка запущенных программ или любой .exe либо целую папку с диска кнопками «Программа…» / «Папка…» (любая игра, даже без ярлыка; папка — всё, что запускается из неё). Те же кнопки есть у «Прятать остров поверх программ». Остальные полноэкранные программы тогда прячут остров, а не показывают пилюлю FPS.
- Нет пилюли FPS поверх браузеров и Проводника: Chrome, Edge, Firefox, Opera, Brave, Vivaldi, Яндекс Браузер и Проводник во весь экран никогда не считаются играми; при включённых «FPS и нагрузка в играх» остров над ними просто прячется.

## 1.8.1 — 2026-11-19

- **Fixed: heavy CPU load with the glass while the island stays visible to screen recording** (it does so on its own whenever NVIDIA's recorder runs). Every refresh of the glass copied the whole desktop — all monitors — on the interface thread; now it takes only the area behind the island, on a thread of its own. On several large monitors the glass also switched itself off quietly; it no longer does.
- **Fixed: on some PCs Lagoon did not open unless light graphics were on.** The screen picture for the glass (Windows' Magnification API) can crash inside Windows itself, where no error handler reaches. Lagoon now notices when a run died there and stops using it (the glass is solid while the island is visible to recording; Settings → Check → Try again). And if a start does not finish for any reason, the next one turns light graphics on by itself and says so.
- **Fixed: one broken feature closed the whole island.** An error now goes to the log with where it happened, and the island keeps working; if a feature fails to start, the rest still starts.
- **Less work on the interface thread**: screen brightness, the progress of other programs and messenger notifications are read in the background; the karaoke line only redraws while it moves; a sound-device object no longer piles up every few seconds.
- **Safe mode**: start Lagoon with `--safe` to switch off what 1.8.0 added (volume and brightness, program progress, karaoke, the voice assistant, glass while visible to recording, your own island look) for that run. Your settings stay as they are.
- **The report says where the time goes**: the reports from Settings (smoothness, and Check → Copy report) now end with the five things the island spent most time on and how much CPU it used.
- **Fixed: the Voice button in the Chat tab was hidden under the Claude Code character.** The voice controls now sit on the left, next to the chat choice.
- **Fixed: the System tab named a graphics card that was no longer in the PC** (after swapping cards it kept showing the old one). The name now comes from the cards Windows sees right now.
- **Any program or folder in the lists**: Home → Apps (+) can now add any file or folder from disk, not only what the Start menu knows; "Hide the island in front of programs" (Settings → Behavior) takes any .exe, even one that is not running, or a whole folder — everything started from it (a game's folder, a portable program).
- **Microsoft Store version**: Claude Code and Codex reach the island again (their hook and its key now live in `%USERPROFILE%\.lagoon`, a folder the Store version shares with other programs). Hooks set up earlier are moved there on their own.

### По-русски
- Исправлено: сильная нагрузка на процессор со стеклом, когда остров виден записи экрана (так бывает сам собой при запущенной записи NVIDIA). Каждое обновление стекла копировало весь рабочий стол со всех мониторов в потоке интерфейса; теперь берётся только область за островом, в отдельном потоке. На нескольких больших мониторах стекло больше не выключается само.
- Исправлено: на некоторых ПК Lagoon не открывался без облегчённой графики. Снимок экрана для стекла (Magnification API) может падать внутри самой Windows, где ошибку не поймать. Теперь Lagoon замечает, что прошлый запуск упал там, и больше его не использует (стекло сплошное, пока остров виден записи; Настройки → Проверка → «Попробовать снова»). А если запуск не дошёл до конца по любой причине, следующий сам включает облегчённую графику и сообщает об этом.
- Исправлено: сбой одной функции закрывал весь остров. Теперь ошибка пишется в журнал, а остров работает дальше; если функция не запустилась, остальные всё равно запускаются.
- Меньше работы в потоке интерфейса: яркость, прогресс программ и уведомления мессенджеров читаются в фоне; строка караоке перерисовывается, только пока движется; аудиоустройство теперь освобождается, а не копится.
- Безопасный режим: запуск с --safe выключает на этот раз новое из 1.8.0 (громкость и яркость, прогресс программ, караоке, голосовой ассистент, стекло при записи экрана, свой вид острова). Настройки не меняются.
- Отчёт показывает, куда уходит время: отчёты из настроек (плавность и «Проверка» → «Скопировать отчёт») теперь заканчиваются пятью самыми затратными делами острова и долей процессора.
- Исправлено: кнопку «Голос» на вкладке «Чат» закрывал персонаж Claude Code. Кнопки голоса теперь слева, рядом с выбором чата.
- Исправлено: вкладка «Система» показывала видеокарту, которой уже нет в ПК (после замены карты оставалось старое название). Теперь название берётся из карт, которые Windows видит сейчас.
- Любая программа или папка в списках: «Приложения» на Главной (+) теперь добавляют любой файл или папку с диска, а не только то, что есть в меню «Пуск»; «Прятать остров поверх программ» (Настройки → Поведение) принимает любой .exe, даже не запущенный, или целую папку — всё, что из неё запускается (папка с игрой, портативная программа).
- Версия из Microsoft Store: Claude Code и Codex снова достучатся до острова (хук и его ключ теперь лежат в %USERPROFILE%\.lagoon). Ранее настроенные хуки переносятся туда сами.

## 1.8.0 — 2026-11-16

- **Resize the island by hand**: right-click the island → Resize… (or Settings → Layout). Pull the folded pill's right edge to make it wider, its bottom edge to make it bigger; Reset puts it back.
- **Your layout**: Settings → Layout — drag the tabs and the Home buttons into your own order, click one to hide it or bring it back; choose what the idle pill shows in the middle (time, time and date, date) and on the right (weather, battery, nothing).
- **App volume**: the System tab now has a slider and a mute button for every program that makes sound.
- **Welcome steps**: on the very first start, three short steps — pick a look, choose what the island shows, see how to use it. People who already use Lagoon never get them.
- **Check page**: Settings → Check says in plain words what works, what doesn't and why (messages, music, weather, FPS, glass, start with Windows, updates, calendar), with a button that fixes it where a fix exists, and "Copy report" for asking for help.
- **Messages without the notification center**: where Windows keeps no notifications (the center is switched off, or access was refused), the island still says "new message" — from the unread counter in the messenger's window title. Without the text; the text needs the notification center.
- **Volume and brightness**: while either changes, a small level shows beside the island (brightness on laptops). Switch: Settings → Behavior.
- **Long jobs of other programs**: copying in Explorer, unpacking in 7-Zip or WinRAR, encoders and other programs that show a percentage in their window title appear in the pill with a ring, and "Done" when they finish.
- **Join a call from the calendar**: an event with a Zoom, Meet, Teams, Telemost… link shows it 10 minutes before and at the start — one click on the notice opens the call.
- **Glass while visible to recording**: frosted and liquid glass now also work when the island is not hidden from screenshots and screen recording (including while NVIDIA's recorder runs).
- **Your own theme**: Settings → Appearance → Your own theme — island colour, accent, scene; saved next to the built-in ones. A theme travels as one line of text: right-click yours to copy its code, paste a code to add one.
- **Follow the mouse to another monitor** (off by default): Settings → Behavior. Not yet tried on mixed-scaling setups.
- **What's new**: after an update, a notice opens the list of changes of that version, with the Telegram channel one click away. Also a button next to "Updates".
- **Voice assistant (Gemini Live)**: a live voice conversation from the Chat tab ("Voice" button; the voice is picked from the menu beside it). It can open websites, YouTube, Google, Steam, Roblox, Spotify, Telegram and Discord by voice. Needs your own Gemini API key: Settings → AI agents (or the GEMINI_API_KEY variable); its loudness is set there too.
- **Karaoke, redone**: the line being sung is shown whole and the island springs to its width the moment it changes (before, the line was cut to fit the island). Light runs across the words as they are sung, with the album's colour on its leading edge; a new line springs up from below while the old one lifts off.
- **More to make your own** (Settings → Layout): corner rounding from a pill to nearly square, see-through when idle (the folded island fades while the cursor is away and comes back as it comes near), the shadow on or off, a choice of font, a 12-hour clock and seconds, the delay before the island opens on hover, and the timer / reminder sound on or off.
- **22 new characters**: puppy, fox, panda, bear, frog, penguin, chick, piggy, koala, mouse, bee, octopus, mushroom, cactus, alien, bat, moon, sun, flame, droplet, heart and pumpkin — each watches the cursor, dances to the music and falls asleep like the first ones. And **"No character"**: the pill is just the clock.
- **A Discord call can be hidden**: Settings → Behavior → "Show a Discord call on the island". Off: it shows neither beside the island nor inside the pill.
- **A softer pull towards the cursor**: the point of the island nearest to the cursor reaches out first, and the rest of the island follows it a moment later, content and edges included. Before, the top and the far side stayed nailed in place, and with the liquid glass theme the rim stayed a plain pill while the body moved.
- **Fixed: FPS and load in games never appeared.** Since 1.6 the "FPS and load in games" switch turned off "hide in full screen", and the game was then never noticed. Now either switch notices a game.
- **Fixed: the Discord call island blinked** while the main island opened on a wide page (Settings). It now stays, or hides once when there is no room and comes back when the island folds.
- **Fixed: no more "fps: Value does not fall within the expected range" in the log** every time a game lost the front; if the FPS reading really stops, the helper's numbers are used.
- **Less to freeze on**: the Downloads folder and the Discord call check are read in the background, never on the interface thread. If the interface still stops answering for a few seconds, the log now says what it was doing.
- **Safer FPS helper**: the administrator helper refuses to write through a link placed in its folder.
- **Security hardening**: the updater refuses an installer that has no published checksum (before, it skipped the check); steps that run as administrator start Windows' own PowerShell by its full path; uninstalling leaves folders in place if their path could be misread by the command line.

### По-русски
- Голосовой ассистент (Gemini Live): живой голосовой диалог с вкладки «Чат» (кнопка «Голос»; голос выбирается в меню рядом). По голосу открывает сайты, YouTube, Google, Steam, Roblox, Spotify, Telegram и Discord. Нужен свой API-ключ Gemini: Настройки → ИИ-агенты (или переменная GEMINI_API_KEY); там же громкость.
- Караоке заново: строка показывается целиком, а остров пружиной подстраивается под её ширину в момент смены (раньше строка обрезалась под остров). По словам бежит свет в такт пению, с цветом обложки на переднем крае; новая строка выпрыгивает снизу, старая уходит вверх.
- Больше настроек под себя (Настройки → Раскладка): скругление углов от пилюли до почти квадрата, прозрачность в покое (свёрнутый остров бледнеет, пока курсор далеко, и возвращается, когда он рядом), тень вкл/выкл, выбор шрифта, 12-часовой формат и секунды, задержка раскрытия при наведении, звук таймера и напоминаний вкл/выкл.
- 22 новых персонажа: пёсик, лиса, панда, мишка, лягушка, пингвин, цыплёнок, хрюша, коала, мышка, пчёлка, осьминог, грибочек, кактус, пришелец, летучая мышь, луна, солнышко, огонёк, капелька, сердечко и тыква — каждый следит за курсором, танцует под музыку и засыпает, как первые. И «Без персонажа»: в пилюле остаются только часы.
- Звонок Discord можно скрыть: Настройки → Поведение → «Показывать звонок Discord на острове». Если выключить, звонок не показывается ни рядом с островом, ни в пилюле.
- Мягче тянется к курсору: ближайшая к курсору точка острова тянется первой, а остальной остров идёт за ней чуть позже — вместе с содержимым и краями. Раньше верх и дальний бок стояли на месте, а в теме «Жидкое стекло» кромка оставалась ровной пилюлей, пока тело двигалось.
- Исправлено: FPS и нагрузка в играх не показывались. С версии 1.6 переключатель «FPS и нагрузка в играх» выключал «прятать в полноэкранном режиме», и игра после этого не замечалась. Теперь игру замечает любой из двух переключателей.
- Исправлено: островок звонка Discord мигал, пока основной остров раскрывался на широкой странице (Настройки). Теперь он остаётся на месте либо один раз прячется, если места нет, и возвращается, когда остров сворачивается.
- Исправлено: в журнале больше нет «fps: Value does not fall within the expected range» при каждом выходе из игры; если счётчик FPS действительно остановился, берутся числа помощника.
- Меньше поводов зависнуть: папка «Загрузки» и проверка звонка Discord читаются в фоне, а не в потоке интерфейса. Если интерфейс всё же перестанет отвечать на несколько секунд, в журнале будет записано, чем он был занят.
- Безопаснее помощник FPS: помощник с правами администратора отказывается писать через ссылку, подложенную в его папку.
- Безопасность: обновление отказывается запускать установщик без опубликованной контрольной суммы (раньше проверка пропускалась); шаги с правами администратора запускают системный PowerShell по полному пути; удаление не трогает папки, если их путь может быть неверно прочитан командной строкой.
- Размер острова руками: правый клик по острову → «Изменить размер…» (или Настройки → Раскладка). Тяните свёрнутый остров за правый край — шире, за нижний — крупнее; «Сбросить» возвращает как было.
- Своя раскладка: Настройки → Раскладка — перетащите вкладки и кнопки Главной в свой порядок, нажмите, чтобы скрыть или вернуть; выберите, что пилюля показывает в центре (время, время и дата, дата) и справа (погода, батарея, ничего).
- Громкость программ: на вкладке «Система» — ползунок и кнопка «без звука» для каждой программы, которая издаёт звук.
- Первый запуск: три коротких шага — выбрать вид, что показывать на острове, как им пользоваться. Тем, кто уже пользуется Lagoon, они не показываются.
- Страница «Проверка»: Настройки → Проверка простыми словами говорит, что работает, что нет и почему (сообщения, музыка, погода, FPS, стекло, автозапуск, обновления, календарь), с кнопкой «исправить» там, где это возможно, и «Скопировать отчёт», если нужна помощь.
- Сообщения без центра уведомлений: если Windows не хранит уведомления (центр отключён или нет доступа), остров всё равно скажет «новое сообщение» — по счётчику непрочитанных в заголовке окна мессенджера. Без текста: для текста нужен центр уведомлений.
- Громкость и яркость: пока они меняются, рядом с островом показывается уровень (яркость — на ноутбуках). Переключатель: Настройки → Поведение.
- Долгие задачи других программ: копирование в Проводнике, распаковка в 7-Zip и WinRAR, кодировщики и другие программы, которые пишут проценты в заголовке окна, видны в пилюле с кольцом, а по завершении — «Готово».
- Звонок из календаря: событие со ссылкой Zoom, Meet, Teams, Телемост… показывает её за 10 минут и в начале — один клик по уведомлению открывает звонок.
- Стекло при записи экрана: матовое и жидкое стекло теперь работают и тогда, когда остров не скрыт от скриншотов и записи (в том числе пока работает запись NVIDIA).
- Своя тема: Настройки → Внешний вид → Своя тема — цвет острова, акцент, сцена; сохраняется рядом со встроенными. Тема передаётся одной строкой текста: правый клик по своей теме — скопировать код, вставьте код — добавится тема.
- Переход на монитор, где курсор (по умолчанию выключено): Настройки → Поведение. На экранах с разным масштабом пока не проверено.
- Что нового: после обновления уведомление открывает список изменений этой версии, рядом кнопка Telegram-канала. Кнопка есть и возле «Обновлений».

## 1.7.1 — 2026-11-15

- **Liquid glass theme** (Settings → Appearance → Themes, first in the list): the island is clear frosted glass over what's really behind it, and near its edge the glass works like a lens — the picture under it curls over the rounded rim, with a thin colour fringe (red bends a little more than blue) and a light rim on top. Glass tiles inside. Choosing the theme turns frosted glass on.
- **No grey flash when the island opens** with frosted glass: the backdrop for the open size is taken before the island moves (when the cursor reaches it), so the glass stays see-through from the first frame instead of turning solid for a moment.

### По-русски
- Тема «Жидкое стекло»: прозрачное матовое стекло над тем, что за островом, у краёв подворачивает картинку как линза, с тонкой радужной каймой.
- При открытии острова со стеклом больше нет серой вспышки.

## 1.7.0 — 2026-11-14

### Seasons
- **Four animated season themes** (Settings → Appearance → Themes): spring flowers along the bottom and drifting petals; a summer beach with waves, a low sun and an umbrella the wind blows away now and then; autumn leaves falling and settling, warm light and a steaming cup; a cosy winter window with snow outside and a flickering candle. Kept to the edges so the text stays readable, quieter in the folded pill, about 0.3 % CPU, a still picture with light graphics.

### Smart island
- **Opens on what matters now**: a running timer, a Discord call, something you just copied, the music — or the tab you usually open at this time of day (it learns this on its own; the counts stay on this PC; *Forget habits* resets them).
- **Keeps out of the way while you type**: it doesn't pop open under a resting cursor, and messenger notices wait for a pause.
- **Low battery** (laptop, 20 % or less, not charging): light graphics turn on by themselves until you plug in.

### Island
- **Discord call as its own little island** to the right of the main one: who's talking, the call's length, a microphone button; a click brings Discord forward. The main island keeps the music or the time. Can be switched back in Settings → Behavior.
- **Dragging follows the cursor directly**: the island sits where the cursor is each frame instead of trailing it on a spring (about 3× less lag; the throw after letting go stays soft).

### По-русски
- Четыре анимированные темы-сезона: весна, лето, осень, зима.
- Умный остров: открывается на важном сейчас или на привычной вкладке, не мешает, пока печатаете, бережёт батарею.
- Звонок Discord — отдельным островком справа.
- Перетаскивание без отставания от курсора.

## 1.6.1 — 2026-11-14

- **FPS in games without signing out**: one "Yes" in the Windows prompt and FPS shows at once. Until the next sign-in a small helper (running as administrator, ending with Lagoon) measures it; after that Lagoon reads it by itself.
- **Weather without a VPN**: when Open-Meteo can't be reached (some providers in Russia), the weather comes from MET Norway; towns Open-Meteo doesn't know are found in OpenStreetMap.
- **Caps Lock and layout** notices are a small pill next to the island (under it when open) — the open island no longer folds.
- **NVIDIA recording**: while NVIDIA's recorder (ShadowPlay / NVIDIA app overlay) runs, the island stops hiding from screen capture, so it no longer says "Lagoon prevents desktop recording". The glass turns solid meanwhile. A choice made in Settings still wins.
- **Messenger notifications**: Settings explain why messages may not appear — most often the Windows notification center is turned off by a "tweak" tool, so Windows keeps no notifications at all; or Telegram uses its own windows instead of system notifications.
- **Smoothness**: Windows 11 no longer runs the island in "efficiency mode" (slower CPU and timers for background apps, mostly on laptops). New *Settings → Behavior → Copy smoothness report* with the real frame times, graphics cards, screens and power, to send if the island stutters.

### По-русски
- FPS в играх без выхода из Windows: одно «Да» — и FPS сразу в пилюле.
- Погода без VPN: запасной сервис MET Norway и поиск городов через OpenStreetMap.
- Caps Lock и раскладка — плашкой рядом с островом, открытый остров не сворачивается.
- Запись NVIDIA больше не пишет «Lagoon препятствует записи рабочего стола».
- Настройки подсказывают, почему не приходят уведомления (часто центр уведомлений отключён «твикером»).
- Lagoon не попадает под энергосбережение Windows 11; кнопка «Скопировать отчёт о плавности».

## 1.6.0 — 2026-11-14

### Island
- **Island size** (Settings → Appearance): 80–130 %. The whole island, its shadow and window scale together.
- **Lock in place** (Settings → Behavior): the island can't be dragged or swiped away by accident.
- **Hide over chosen apps**: pick programs (a windowed game, a video-call app…) and the island hides while they are in front, like over a full-screen game.
- **Show in screenshots or not**: a switch to keep the island out of screenshots, recordings and screen sharing (on by default, as before) or let it show. With it shown, the frosted glass turns solid, otherwise the island would photograph itself.
- **Caps Lock and keyboard layout**: a short notice on the island when Caps Lock turns on or off and when the input language changes (each can be turned off).
- "Hide in games and fullscreen" and "Show FPS in games" now exclude each other: turning one on turns the other off.

### Tools
- **Notes**: pasting a long, multi-line text keeps all of it (before, only the first line was kept). Enter saves, Shift+Enter starts a new line; a click opens a long note in full; copy and delete buttons on each note.
- **Larger chat**: a button in the chat header gives sign-in pages more room, so captchas (Grok…) are no longer cut off by the island's edge.
- **VPN tile**: without a Windows VPN profile it opens your VPN app instead (Happ, Hiddify, v2rayN, AmneziaVPN, Outline, WireGuard, NekoRay and others), found by its Start-menu shortcut.

### По-русски
- Размер острова (80–130 %), «Закрепить на месте», скрытие острова поверх выбранных программ, переключатель «Скрывать на скриншотах и демонстрации экрана».
- Уведомления о Caps Lock и смене раскладки.
- «Прятать в играх» и «FPS в играх» теперь взаимоисключающие.
- Заметки: длинный текст вставляется целиком, Shift+Enter — новая строка, кнопки «Скопировать» и «Удалить».
- Кнопка «Больше места» в чате — капча Grok и других больше не обрезается.
- Плитка VPN открывает ваше VPN-приложение (Happ, Hiddify, v2rayN, Amnezia…), если VPN-профиля Windows нет.

## 1.5.1 — 2026-11-14

- Opening the island no longer shows the window behind it through the island for half a second. With frosted glass on, the island is see-through over a blurred picture of the screen. That picture was still small while the island opened, so a web page or chat text showed through sharply. Now the island stays solid until a fresh picture covers it; the same applies while dragging.
- "See-through bottom" now only applies over the frosted glass or your photo. Before, with glass off or with light graphics, the bottom of the island showed the windows behind it sharply.

### По-русски
- При открытии острова на полсекунды больше не просвечивает текст окна позади (страница, чат): остров непрозрачный, пока не готов свежий размытый снимок под стеклом. То же при перетаскивании.

## 1.5.0 — 2026-11-14

### Smoother
- Opening and closing run at a steady 60 fps: the window grows before the island moves (when the cursor reaches it) instead of mid-animation, the frosted glass never grabs the screen during an animation, and the sound level is read once per frame instead of many times.
- Dragging the island follows the mouse closely: one window move per frame instead of two, no lag.
- **Light graphics** for weak PCs (Settings → Behavior): no glass, glow or effects. Turns on by itself when the graphics card isn't fully accelerated, there are 4 threads or fewer, or animations keep coming late.

### Music
- A wave under the track that moves with the sound.
- **Repeat** for any player: players that allow it get it directly; for Spotify, Yandex Music and others Lagoon repeats the track itself.
- **♥ Favourites**: like a track, see your list next to the lyrics, click to copy its name.
- **Yandex Music** app is recognised even when it doesn't report to Windows.

### Island
- **Several activities at once** (a Discord call, music, a timer, a download…): the mouse wheel over the pill switches between them; dots show how many there are.
- **Shortcut to open the island**: Ctrl+Alt+O by default (or Ctrl+Alt+A, Alt+Q, Ctrl+Shift+Space). Again, Esc or a click elsewhere folds it.
- **Themes**: 12 ready-made looks (colour, accent, glow), an online theme gallery (colours only, kept in this repository: `themes/themes.json`) and **your own photo** as the island's background.

### AI
- **Codex (OpenAI)**: permission requests and "done" from Codex CLI on the island, like Claude Code (Settings → AI agents → Connect; approve once with `/hooks` in Codex).
- The chat has **8 assistants**: ChatGPT, Claude, Gemini, DeepSeek, Grok, Perplexity, Copilot and Le Chat.

### Safer
- Passwords copied from password managers (KeePass, Bitwarden, 1Password, Windows) never enter the clipboard history.
- The embedded chat can't download programs or scripts and doesn't offer to save passwords.

### Live waves
- Buttons work again with **Live waves** on: pressing squeezed the island towards its top, so a button low in the open island slid out from under the cursor and the click was lost. Only the folded pill squeezes now, and never under a button.
- A **wave strength** slider (Settings → Appearance).

### Also
- A button to the Lagoon channel on Telegram (bottom of Settings).

### По-русски
- **Плавнее**: открытие и закрытие идут ровно в 60 кадров, перетаскивание острова больше не дёргается, для слабых ПК есть облегчённая графика (включается сама, если анимации тормозят).
- **Музыка**: волна под треком, повтор в любом плеере, ♥ избранное, поддержка приложения Яндекс Музыка.
- **Несколько активностей**: звонок в Discord, музыка, таймер — переключайте колесом мыши над пилюлей.
- **Ctrl+Alt+O** открывает остров. **Темы**: 12 готовых, галерея из интернета и своё фото.
- **Codex** на острове, **9 нейросетей** в чате.
- **Безопаснее**: пароли из менеджеров паролей не попадают в историю буфера, чат не скачивает программы.
- **Живые волны**: кнопки снова нажимаются, появился ползунок силы волн.
- Кнопка Telegram-канала в настройках.

## 1.4.1 — 2026-11-13

- **Much lighter**: the idle island now uses about a quarter of the CPU it did (measured: ~28 % of one core → ~7 %).
  - The window is only as tall as the folded pill, so Windows copies far fewer pixels on each frame.
  - The glow animates at 12 frames a second instead of 60, and pauses in games, full-screen apps and when the island is hidden.
  - The frosted glass captures only the area behind the island, at a quarter of the resolution, into one reused image, and only when the background changes.
  - The shadow is a cached layer: the character and the clock no longer force the whole island to be blurred again.
  - In games, GPU load is read with one query a second instead of hundreds.
  - A calm character redraws 15 times a second (8 when asleep) instead of 30.
  - The built-in chat browser closes after 10 minutes unused and frees its memory; your login stays.
- **Microsoft Store version** (coming soon): installs without the blue "Windows protected your PC" warning; it updates through the Store and starts with Windows through the Store's own startup setting.
- Privacy policy: [PRIVACY.md](PRIVACY.md).

### По-русски
- **Заметно легче**: в простое остров нагружает процессор примерно в 4 раза меньше (было ~28 % одного ядра, стало ~7 %). Свечение не работает поверх игр, стекло и тень больше не перерисовываются без нужды, чат освобождает память, если им не пользоваться.
- **Версия для Microsoft Store** (скоро): ставится без синего предупреждения Windows.

## 1.4.0 — 2026-11-13

- **Apps on Home**: a row of your favourite apps at the bottom of the open island. Press **+** and type a name to find any program, including Microsoft Store apps (Calculator, Spotify…). One click opens it; a dot shows what is running; right-click to open its folder or remove it.
- **Control center** (System page): Wi‑Fi, Bluetooth, airplane mode and VPN toggles, battery, and Lock / Sleep / Restart / Shut down (restart and shut down ask first).
- **Clean desktop**: one toggle hides the desktop icons and brings them back. The taskbar stays as it is.
- **FPS in games**: in game mode the pill shows the frame rate of the game in front, plus CPU and GPU load, and it now takes priority over other activities. FPS is measured like PresentMon (DirectX 9–12 and most Vulkan games). If Windows doesn't allow it yet, Settings has an **Allow** button (one confirmation, then sign out and back in). Games in *exclusive* full screen can't show any overlay; use borderless window.
- **Click outside to close**: clicking anywhere outside the open island folds it back.

### По-русски
- **Приложения на главной**: строка любимых программ внизу острова. Кнопка **+** и поиск по названию, включая приложения из Microsoft Store; запуск в один клик, точка у запущенных.
- **Пункт управления** (страница «Система»): Wi‑Fi, Bluetooth, режим «в самолёте», VPN, батарея, блокировка, сон, перезагрузка и выключение.
- **Чистый рабочий стол**: одной кнопкой прячет значки на рабочем столе; панель задач не трогается.
- **FPS в играх**: в игровом режиме пилюля показывает FPS и нагрузку CPU/GPU, и эта строка теперь важнее других событий.
- **Остров закрывается**, если кликнуть в любом месте вне его.

## 1.3.0 — 2026-11-12

- **Automatic updates**: Lagoon checks GitHub shortly after start and every 6 hours. When a new version is out, the island tells you; one click downloads the installer (verified against GitHub's SHA-256 digest), updates in place and starts again. Settings → Behavior → Updates has "Check now" and an on/off switch. Portable copies open the release page instead.
- **New name: Lagoon** (an lagoon is a ring-shaped island). "Lagoon" is Apple's name; the app now has its own.
- **New minimal logo**: a white ring-shaped pill with one warm dot on a graphite tile — in the window, taskbar, tray, installer and Start menu.
- The installer is now `Lagoon-…-setup.exe`. Installing over 1.2.x keeps all settings and replaces the old "Lagoon" shortcuts. Existing screenshot and recording folders keep their names; new users get `Pictures\Lagoon` and `Videos\Lagoon`.

### По-русски
- **Автообновление**: Lagoon сам проверяет новые версии; при выходе обновления остров покажет уведомление, и в один клик скачает проверенный установщик, обновится и перезапустится. «Настройки → Поведение → Обновления».
- **Новое имя — Lagoon** (атолл — кольцевой остров) и **новый минималистичный логотип**: белое кольцо-пилюля с тёплой точкой.
- Установщик теперь `Lagoon-…-setup.exe`; обновление поверх 1.2.x сохраняет все настройки.

## 1.2.1 — 2026-11-12

- **Installer**: `Lagoon-1.2.1-setup.exe` installs per user (no admin rights) with a Start-menu entry, optional desktop icon and autostart, in 6 languages, and shows up in Windows "Installed apps".
- **Quick uninstall**: Settings → Behavior → *Uninstall Lagoon* (or Windows Settings → Apps). Removes the app, autostart and Claude Code hooks, and asks about deleting settings, notes and chat logins. Works for the portable zip too.
- **Language list** is a proper drop-down that opens inside the island; switching relaunches reliably.
- **Align to center** button (Settings, right-click menu, tray, command bar).

### По-русски
- **Установщик** без прав администратора: ярлык в «Пуске», автозапуск, запись в «Приложениях» Windows.
- **Быстрое удаление**: «Настройки → Поведение → Удалить Lagoon» — убирает программу, автозапуск и хуки, спрашивает про личные данные.
- Новый выпадающий список языков и кнопка «Выровнять по центру».

## 1.2.0 — 2026-11-12

### Languages
- The whole interface is translated into **English, Russian, Ukrainian, Spanish, German, Portuguese (Brazil) and Chinese (Simplified)**: pages, settings, notifications, tray menu, weather, timers, the screenshot editor.
- The language follows Windows by default; change it in **Settings → Behavior → Language** (the app restarts in a second).
- Dates and numbers use the chosen language; weather place names come in it too.
- Quick reminders and the command bar understand "tomorrow / in 20 min" in every language ("завтра", "tomorrow", "mañana", "morgen", "amanhã", "明天"…).
- "Translate" goes to your interface language by default.
- For contributors: strings live in `tools/i18n/strings*.tsv`; `python tools/i18n/extract.py && python tools/i18n/build.py` refreshes `Assets/lang/*.json` and lists anything untranslated. Adding a language = adding a column.

### Look
- **New app icon** (window, taskbar and tray), drawn in code so it is sharp at every size.

### For video makers
- `--brand <folder>` renders the icon at every size and an animated intro / outro.
- `--promo`, `--review` and `--live-demo` film the island on demo data for promo videos (see `tools/`).
- `--lang <code>` previews another language without changing your setting.

### По-русски
- Интерфейс переведён на **английский, русский, украинский, испанский, немецкий, португальский и китайский**. Язык выбирается автоматически по Windows или в «Настройки → Поведение → Язык».
- Даты, числа и быстрые напоминания работают на любом языке.
- Новая иконка приложения.
- Инструменты для съёмки промо-роликов и скриншотов.

## 1.1.0 — 2026-11-12

### Characters
- **15 characters** to choose from: Eyes, Cat, Ghost, Robot, Fish, Planet, Slime, Pulse, Bunny, Owl, Dino, Star, Cloud, **Claude** and **Claude Code**.
- Characters now live **in the open menu too** (in the header) and react to what you do: hop on button presses and page switches, cheer when you switch something on, type along while you type, greet you when the menu opens.
- **Easter egg:** click a character and it shows one of **7 emotions** (love, anger, surprise, sadness, dizziness, laughter, cool), each with its own eyes, motion and effects.
- **Claude** — the orange starburst: no face, never spins; the rounded rays stretch and pull back in a travelling wave and it swells in on mood changes, like the logo animation.
- **Claude Code** — the pixel mascot, drawn after the official sticker (wide body, arms halfway up, two pairs of legs, square eyes). It greets you with a wink and a wave; when you write in the Chat page it hops onto the chat window, turns sideways, sets down a laptop, opens it and types; when you stop, it closes the lid, puts it away and turns back.
- **Hand-drawn mode**: characters animate on twos (12 fps) with a trembling ink outline, like frame-by-frame animation.
- The Claude characters' **orange glow can be switched off**.

### Look and feel
- The island **reaches for the cursor with its whole body** (a smooth field, not a single bump).
- Opening uses a soft **blur reveal**, a split-second **colour separation** and a gentle **spring hop**.
- **Frosted glass** with adjustable tint, a see-through lower half, and an idle **shimmering glow** from the bottom edge (Aurora, Sunset, Ocean, Neon, Frost).
- **Docked mode**: the island grows out of the top edge of the screen.
- **Page dots** in the header with smooth, staggered icons on hover.
- Redesigned buttons (several distinct button kinds instead of one), a simpler settings page with a sidebar.

### New features
- **Command bar** (`Alt+Space`, or `Ctrl+Alt+Space` if another program owns it): apps, websites, web search, island actions.
- **Shelf** for files dropped on the island and **text tools**: fix text typed in the wrong keyboard layout, change case, transliterate, clean up.

### Fixes
- The weather city and chat logins (Claude / Gemini / DeepSeek) are **no longer lost after a reboot**: settings are saved atomically and the embedded browser shuts down cleanly so cookies reach the disk.
- Discord no longer shows "in a channel" when you aren't in one.
- Translation picks the direction automatically (Russian ↔ English) instead of translating Russian into Russian.
- The frosted glass no longer turns opaque a second after opening.

### Security
- The local **Claude Code bridge** now requires a per-user **secret token**, rejects requests from web browsers (any `Origin` / `Referer`), accepts only JSON up to 1 MB and limits how many permission questions can wait at once. Before, any web page could post fake notifications or permission prompts to it.
- **Links are opened only if they are http/https.** Text from QR codes, screenshots, the command bar or chat pages can no longer start programs or custom protocol handlers.
- The embedded chat **cannot navigate to non-web schemes**, sign-in pop-ups are matched by exact host (not by a substring of the URL), and only the chat sites can talk to the island.
- See [SECURITY.md](SECURITY.md).

### По-русски
- **15 персонажей**, включая **Claude** и **Claude Code**; они живут и в пилюле, и в шапке открытого меню и реагируют на нажатия, смену страниц, переключатели и набор текста.
- **Пасхалка:** клик по персонажу — одна из **7 эмоций** (влюблённость, злость, удивление, грусть, головокружение, смех, крутые очки).
- **Claude Code** нарисован по официальному стикеру; в чате открывает ноутбук и печатает. **Claude** — «искра» с лучами-волной.
- **Рисованный стиль** (покадрово, 12 кадров/с, дрожащий контур); оранжевую подсветку Claude можно выключить.
- Остров **тянется к курсору всем телом**, открывается с размытием, цветовым расслоением и пружинкой.
- **Матовое стекло** с оттенком, полупрозрачный низ, **переливающаяся подсветка** в покое, режим **«У края»**, точки страниц, новые кнопки, упрощённые настройки.
- **Командная строка**, **полка** файлов и **инструменты текста**.
- Исправлено: сброс города и входа в нейросети после перезагрузки, ложный «в канале» Discord, перевод русского на русский, пропадающее стекло.
- **Безопасность:** мост Claude Code с секретным ключом и защитой от веб-страниц, ссылки только http/https, чат не может запускать программы.

## 1.0.0

First public release: compact and expanded island, music with lyrics, weather, chat, timer, clipboard, notes, calendar, system page, screenshots with OCR / translation / QR, screen recording, file drop actions, Claude Code permission requests.
