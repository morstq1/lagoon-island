using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Lagoon.Services;

public sealed class WidgetTodo
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public sealed class Reminder
{
    public string Title { get; set; } = "";
    public DateTime When { get; set; }
    public bool Notified { get; set; }
}

public sealed class CustomTheme
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Dark { get; set; } = true;
    public string Island { get; set; } = "#000000";
    public string Accent { get; set; } = "#30D158";
    public string Aura { get; set; } = "none";
    public string Scene { get; set; } = "";
}

public sealed class Settings
{
    /// <summary>No settings file yet: the very first start on this computer.</summary>
    public static bool FirstRun { get; private set; }

    private static readonly Lazy<Settings> _current = new(Load);
    /// <summary>The settings of this run, read on first use (tests never read the user's file).</summary>
    public static Settings Current => _current.Value;

    // weather
    public string City { get; set; } = "Москва";

    // position: island centre X and window top, in DIPs (null = top centre of primary screen)
    public double? CenterX { get; set; }
    public double? Top { get; set; }
    public bool Hidden { get; set; }

    // look
    public bool DarkTheme { get; set; } = true;
    public string IslandColor { get; set; } = "#000000";
    /// <summary>Accent colour of the chosen theme ("" = the default green).</summary>
    public string AccentColor { get; set; } = "";
    public string ThemeId { get; set; } = "";
    /// <summary>The animated scene of a season theme: spring, summer, autumn, winter (empty: none).</summary>
    public string Scene { get; set; } = "";
    /// <summary>Your own photo inside the island (a copy is kept in the settings folder).</summary>
    public bool IslandPhoto { get; set; }
    /// <summary>1 = solid (readable). Kept for old settings files.</summary>
    public double GlassOpacity { get; set; } = 1;
    /// <summary>Jelly / ripple physics (off = calm, smooth animation).</summary>
    public bool LiquidWaves { get; set; }
    /// <summary>How strong the live waves are, 10…100.</summary>
    public int LiquidStrength { get; set; } = 60;
    /// <summary>Which creature lives in the pill (see CharacterView.All).</summary>
    public string Character { get; set; } = "clawd";
    /// <summary>The pet sometimes strolls along the folded pill, dances to music, shivers in frost.</summary>
    public bool PetWalk { get; set; } = true;
    /// <summary>
    /// Live pill: the accent and island tint follow the desktop wallpaper's dominant colour.
    /// Off by default — a hand-made Atelier theme should not change colour behind the user's back.
    /// </summary>
    public bool WallpaperPill { get; set; }
    /// <summary>Festive hats on the character by date (Santa hat in December, etc.). Off = never.</summary>
    public bool HolidayHats { get; set; } = true;
    /// <summary>New Year mode (garland, snow on the pill, frost, fireworks on 1 January): "auto" = in season
    /// (1 December – 15 January, see NewYear), "on" = always, "off" = never.</summary>
    public string NewYearMode { get; set; } = "auto";
    /// <summary>The year whose midnight fireworks already fired (0 = never): they fire once a year.</summary>
    public int NewYearFireworksYear { get; set; }
    /// <summary>The tree widget: which ornament slots are hung (see NewYear.OrnamentSlots), and its garland lights.</summary>
    public List<int> TreeOrnaments { get; set; } = NewYear.DefaultOrnaments().ToList();
    public bool TreeLights { get; set; } = true;
    /// <summary>Morning card (the day's plan and weather, once a day) and evening card (the day's summary).</summary>
    public bool MorningCard { get; set; } = true;
    public bool EveningCard { get; set; } = true;
    /// <summary>The day ("yyyy-MM-dd") each card was last shown, "" = never.</summary>
    public string MorningCardOn { get; set; } = "";
    public string EveningCardOn { get; set; } = "";
    /// <summary>Notification rules: quiet hours (only the counter grows), muted apps (ignored altogether),
    /// and a flash of the island's edge in the app's colour.</summary>
    public bool NotifyQuietHours { get; set; }
    public int NotifyQuietFrom { get; set; } = 23;
    public int NotifyQuietTo { get; set; } = 8;
    public List<string> NotifyMutedApps { get; set; } = [];
    /// <summary>Apps whose notifications the island has seen, newest first — the mute chips in Settings.</summary>
    public List<string> NotifySeenApps { get; set; } = [];
    public bool NotifyEdgeFlash { get; set; } = true;
    /// <summary>Game mode: a full-screen game hides the island and silences notifications until it ends.</summary>
    public bool GameModeAuto { get; set; }
    /// <summary>Folders the backup reminder watches, where copies go, and how often (days).</summary>
    public List<string> BackupFolders { get; set; } = [];
    public string BackupDest { get; set; } = "";
    public int BackupPeriodDays { get; set; } = 7;
    /// <summary>When the last backup copy finished (ISO), "" = never.</summary>
    public string BackupLast { get; set; } = "";
    /// <summary>Reading mode dim strength, 0.2..0.85.</summary>
    public double ReadingDim { get; set; } = 0.55;
    /// <summary>Saved lock-screen code as salted hash (never the code itself), "" = ask every time.</summary>
    public string LockCodeHash { get; set; } = "";
    public string LockRecoveryHash { get; set; } = "";
    /// <summary>Edge reaches for the cursor, breathes with music, glows on events.</summary>
    public bool Reactive { get; set; } = true;
    /// <summary>The edge moves with the music (drips with the waves, a swell with live response); off = only touches move it.</summary>
    public bool MusicWaves { get; set; } = true;
    /// <summary>Static island: no waves, no sway to the music, no reaching for the cursor — it just sits still.</summary>
    public bool StaticIsland { get; set; }

    /// <summary>Orange light under the island while a Claude character is on.</summary>
    public bool ClaudeGlow { get; set; } = true;
    /// <summary>Characters look hand-drawn: ink outlines that "boil", animated on twos (12 fps).</summary>
    public bool HandDrawn { get; set; }
    /// <summary>Frosted glass: the desktop behind the island, blurred, under a tint.</summary>
    public bool Glass { get; set; } = true;
    public bool ShowCapsLock { get; set; } = true;
    /// <summary>Volume and screen brightness: a level beside the island while they change.</summary>
    public bool ShowLevels { get; set; } = true;
    /// <summary>Copying, unpacking, rendering… (programs that show a percentage in their window title) as a live activity.</summary>
    public bool ShowProgress { get; set; } = true;
    /// <summary>The island moves to the monitor the mouse is on.</summary>
    public bool FollowMonitor { get; set; }
    /// <summary>Extra width of the folded pill (pulled by its edge), in pixels; negative makes it narrower.</summary>
    public int PillExtra { get; set; }
    /// <summary>The middle of the idle pill: "time", "timedate" or "date".</summary>
    public string PillClock { get; set; } = "time";
    /// <summary>The right side of the idle pill: "weather", "battery" or "none".</summary>
    public string PillRight { get; set; } = "weather";
    /// <summary>The user's order of the page tabs (names), and the ones switched off.</summary>
    public List<string> TabOrder { get; set; } = [];
    public List<string> HiddenTabs { get; set; } = [];
    /// <summary>How round the corners are, 0 (nearly square) … 100 (a pill).</summary>
    public int Roundness { get; set; } = 100;
    /// <summary>How solid the folded island is while the cursor is away, 30 … 100 percent.</summary>
    public int IdleOpacity { get; set; } = 100;
    /// <summary>The shadow under the island.</summary>
    public bool ShowShadow { get; set; } = true;
    /// <summary>A ☰ button in the open island's header for the island's menu (besides the right click).</summary>
    public bool MenuButton { get; set; }
    /// <summary>Font family for the whole island ("" = the system one).</summary>
    public string Font { get; set; } = "";
    /// <summary>The clock: 12-hour, with seconds.</summary>
    public bool Clock12 { get; set; }
    public bool ClockSeconds { get; set; }
    /// <summary>How long the cursor rests on the pill before it opens, in milliseconds.</summary>
    public int HoverDelay { get; set; } = 100;
    /// <summary>The chime of a finished timer, a reminder, an event.</summary>
    public bool Sounds { get; set; } = true;
    /// <summary>The welcome steps have been shown.</summary>
    public bool Onboarded { get; set; }
    /// <summary>The version whose "what's new" the user has seen.</summary>
    public string SeenVersion { get; set; } = "";
    /// <summary>Themes the user made: id, name, colours, aura, scene.</summary>
    public List<CustomTheme> CustomThemes { get; set; } = [];
    /// <summary>The chat page in its large size (sign-in pages and captchas fit).</summary>
    public bool ChatLarge { get; set; }
    /// <summary>A Discord call as a little island to the right of the main one (instead of inside the pill).</summary>
    public bool DiscordSidePill { get; set; } = true;
    /// <summary>Legacy display preference. It must never enable microphone probing by itself:
    /// old settings files have it true from the days when call detection was on by default.</summary>
    public bool ShowDiscordCall { get; set; } = true;
    /// <summary>
    /// Explicit opt-in: detect Discord calls. OFF by default, including for existing users
    /// (a new setting, so a saved ShowDiscordCall=true does not turn it on). While off, the
    /// island never enumerates capture devices and never reads the microphone mute state,
    /// so antivirus has nothing to complain about and the island cannot lag on audio COM.
    /// </summary>
    public bool DetectDiscordCall { get; set; }
    /// <summary>The smart island: opens on what matters now, learns your habits, keeps quiet while you type.</summary>
    public bool SmartIsland { get; set; } = true;
    /// <summary>How often each tab was used, per hour of the day (24 counts per tab). Stays on this PC.</summary>
    public Dictionary<string, int[]> TabHabits { get; set; } = [];
    /// <summary>The tab the island opens on (at launch and when unfolded), by tab name. Home unless chosen otherwise.</summary>
    public string StartTab { get; set; } = "TabHome";
    /// <summary>Keep the island out of screenshots, recordings and screen sharing (Zoom, Discord, OBS).</summary>
    /// <remarks>
    /// null = automatic: hidden, except while NVIDIA's recorder (ShadowPlay / NVIDIA app overlay) runs — it refuses
    /// to record the desktop when any window hides itself ("Lagoon prevents desktop recording").
    /// </remarks>
    public bool? CaptureHidden { get; set; }
    public bool ShowKeyboardLayout { get; set; } = true;
    /// <summary>Punto-style: a word typed in the wrong layout ("ghbdtn") is fixed and the layout switched.</summary>
    public bool AutoLayoutSwitch { get; set; } = true;
    /// <summary>
    /// The user's own words the layout switcher must never fix ("пк", a nickname, …),
    /// lower case, on top of the built-in exceptions. Empty in old settings files.
    /// </summary>
    public List<string> LayoutNeverConvertWords { get; set; } = [];
    /// <summary>T9 text fixing (typos, capital letters, punctuation spacing). Off by default.</summary>
    public bool T9Enabled { get; set; }
    public bool T9FixTypos { get; set; } = true;
    public bool T9Capitalize { get; set; } = true;
    public bool T9Period { get; set; } = true;
    public bool T9Spaces { get; set; } = true;
    public bool T9DoubleSpacePeriod { get; set; } = true;
    /// <summary>The T9 card in Settings starts folded, like the Zapret card.</summary>
    public bool T9Expanded { get; set; }
    /// <summary>Real-time translator: typed sentences are replaced by their translation as you type. Off by default.</summary>
    public bool LiveTranslateEnabled { get; set; }
    /// <summary>Legacy three-way direction ("auto"/"ru-en"/"en-ru"); migrated to the pair below. See LiveTranslate.</summary>
    public string LiveTranslateDirection { get; set; } = "auto";
    /// <summary>Translator source language code, or "auto" to detect ("" = not chosen yet, use the legacy direction).</summary>
    public string LiveTranslateFrom { get; set; } = "";
    /// <summary>Translator target language code ("" = not chosen yet).</summary>
    public string LiveTranslateTo { get; set; } = "";
    /// <summary>The live-translate card in Settings starts folded, like the T9 card.</summary>
    public bool LiveTranslateExpanded { get; set; }
    /// <summary>The island stays where it is: no dragging, no swipe-away.</summary>
    public bool LockPosition { get; set; }
    /// <summary>Size of the island, 80…130 %.</summary>
    public int IslandScale { get; set; } = 100;
    /// <summary>Programs (exe names without .exe) in front of which the island hides.</summary>
    public List<string> HideInApps { get; set; } = [];
    /// <summary>Shortcut that shows / hides the island ("" = off). See <see cref="Hotkey"/> for the spelling.</summary>
    public string HideHotkey { get; set; } = "Ctrl+Alt+I";
    /// <summary>Shortcut that opens / folds the island ("" = off).</summary>
    public string OpenHotkey { get; set; } = "Ctrl+Alt+O";
    /// <summary>Shortcut of a region screenshot ("" = off).</summary>
    public string ScreenshotHotkey { get; set; } = "Ctrl+Alt+S";
    /// <summary>Shortcut that starts / stops screen recording ("" = off).</summary>
    public string RecordHotkey { get; set; } = "Ctrl+Alt+R";
    /// <summary>Shortcut that switches the theme ("" = off).</summary>
    public string ThemeHotkey { get; set; } = "Ctrl+Alt+T";
    /// <summary>Shortcut of the command bar ("" = off). "Alt+Space" also takes Ctrl+Alt+Space as a spare.</summary>
    public string CommandHotkey { get; set; } = "Alt+Space";
    /// <summary>Shortcut that translates the selected text in the active app, RU ↔ EN ("" = off).</summary>
    public string TranslateHotkey { get; set; } = "Ctrl+Alt+L";
    /// <summary>Shortcut that pins the active window above all others / unpins it ("" = off).</summary>
    public string PinHotkey { get; set; } = "Ctrl+Alt+P";
    /// <summary>Shortcut that toggles the real-time translator ("" = off).</summary>
    public string LiveTranslateHotkey { get; set; } = "Ctrl+Alt+Y";
    /// <summary>Shortcut for the island lock screen ("" = off).</summary>
    public string LockHotkey { get; set; } = "Ctrl+Alt+K";
    /// <summary>Shortcut for reading mode ("" = off).</summary>
    public string ReadingHotkey { get; set; } = "Ctrl+Alt+J";
    /// <summary>Shortcut that tucks the island away behind the edge card / brings it back ("" = off).</summary>
    public string CurtainHotkey { get; set; } = "Ctrl+Alt+H";
    /// <summary>The user's own command-bar commands: a name to type, and the program/site/folder/file it opens.</summary>
    public List<CustomCommand> CustomCommands { get; set; } = [];
    /// <summary>After a screenshot: false = open the editor, true = save it and copy it, only a short notice.</summary>
    public bool ScreenshotQuick { get; set; }
    /// <summary>Show the saved picture in File Explorer.</summary>
    public bool ScreenshotReveal { get; set; }


    /// <summary>Tracks liked with the heart on the music page ("Artist — Title"), newest first.</summary>
    public List<string> LikedTracks { get; set; } = [];
    /// <summary>Where each liked track was playing (a service's name, see MusicSources): a click opens it there.</summary>
    public Dictionary<string, string> LikedFrom { get; set; } = [];
    /// <summary>Light graphics for weak PCs: no frosted glass, glow, colour split or bulge. Null = decide by the hardware.</summary>
    public bool? LiteGraphics { get; set; }
    /// <summary>Tint strength over the frosted glass, 20…100 %.</summary>
    public int GlassTint { get; set; } = 72;
    /// <summary>Liquid glass: from clear (0) to nearly opaque (100). Its own value: GlassTint belongs to the other themes.</summary>
    public int LiquidTint { get; set; } = 50;
    /// <summary>The same for the "Полупрозрачная" and "Матовая" themes.</summary>
    public int ClearTint { get; set; } = 70;
    public int MatteTint { get; set; } = 50;
    /// <summary>Lower half of the island fades to see-through.</summary>
    public bool BottomFade { get; set; } = true;
    /// <summary>Shimmering colour along the lower edge when idle: none, aurora, sunset, ocean, neon, mono.</summary>
    public string Aura { get; set; } = "aurora";
    /// <summary>Panels land with a small springy hop.</summary>
    public bool Bouncy { get; set; } = true;
    public bool FastAnimations { get; set; }
    /// <summary>Island motion: "expressive" springs with overshoot, "calm" critically
    /// damped, "off" no morph animation at all. Empty = follow the older Bouncy switch.</summary>
    public string MotionMode { get; set; } = "";
    /// <summary>Liquid glass rim (legacy combined value, kept for old files): migrated to Lens+Depth in 3.1.0.</summary>
    public int GlassLensDepth { get; set; } = 60;
    /// <summary>Glass 3.1.0, four separate sliders 0…100: lens strength, lens depth, rainbow, matte.
    /// -1 = not migrated yet (old file): both take the old combined GlassLensDepth.</summary>
    public int GlassLens { get; set; } = -1;
    public int GlassDepth { get; set; } = -1;
    public int GlassRainbow { get; set; } = 50;
    public int GlassMatte { get; set; } = 50;
    /// <summary>Header: "hover" = page dots that turn into icons under the cursor, "always" = icons.</summary>
    public string TabIcons { get; set; } = "always";   // 2.21.0: icons visible by default; a saved "hover" choice is kept
    // ---- 3.1.0: profiles, part looks, privacy, desktop snow, script line, Axel Keys ----
    /// <summary>Active look profile: "normal", "work", "game", "evening" ("" = none chosen yet).</summary>
    public string ProfileId { get; set; } = "";
    /// <summary>Profiles switch by themselves: fullscreen = game, weekday 9–18 = work, after 19 = evening.</summary>
    public bool ProfileAuto { get; set; }   // off by default, as on Windows; a saved choice is kept
    /// <summary>Clock font alone ("" = the island font).</summary>
    public string ClockFont { get; set; } = "";
    /// <summary>Album cover shape: "rounded", "circle" or "disc" (a vinyl record).</summary>
    public string CoverShape { get; set; } = "rounded";
    /// <summary>Island outline: "capsule", "soft" or "strict".</summary>
    public string IslandShape { get; set; } = "capsule";
    /// <summary>Island frame colour ("" = the theme rim) and thickness 0…4 px.</summary>
    public string BorderColor { get; set; } = "";
    public double BorderWidth { get; set; } = 1;
    /// <summary>Message toasts show only the app/title, never the message text.</summary>
    public bool HideMessageText { get; set; }
    /// <summary>Snow falling over the whole desktop (click-through where the platform allows).</summary>
    public bool DesktopSnow { get; set; }
    /// <summary>A timer beside the pill while music plays (instead of fighting for the pill).</summary>
    public bool TimerSidePill { get; set; } = true;
    /// <summary>Script line: run scripts from a folder, first stdout line shows on the island.</summary>
    public bool ScriptLineEnabled { get; set; }
    public string ScriptFolder { get; set; } = "";
    public int ScriptIntervalSec { get; set; } = 30;
    public int ScriptTimeoutSec { get; set; } = 5;
    /// <summary>Show Axel Keys corrections by the pill. The signal exists only on Windows;
    /// on Linux this stays an honest, inactive switch (see Settings → Axel Keys).</summary>
    public bool AxelShowCorrections { get; set; } = true;
    public int Version { get; set; }

    // live activities & extras
    public bool GameStats { get; set; }
    /// <summary>The FPS pill only for the programs in <see cref="GameStatsApps"/>, not for every full-screen one.</summary>
    public bool GameStatsOnlyListed { get; set; }
    /// <summary>Programs (exe names without .exe) that get the FPS pill when <see cref="GameStatsOnlyListed"/> is on.</summary>
    public List<string> GameStatsApps { get; set; } = [];
    public bool Karaoke { get; set; } = true;
    public bool MirrorNotifications { get; set; } = true;
    /// <summary>How messages arrive: "island" (default — toast in the pill) or "system"
    /// (the desktop environment's own notifications; the island only counts unread and keeps history).</summary>
    public string NotifyDisplay { get; set; } = "island";
    public bool MirrorAllApps { get; set; }
    public string CalendarIcs { get; set; } = "";
    /// <summary>Files parked on the shelf (paths only, the files stay where they are).</summary>
    public List<string> Shelf { get; set; } = [];
    public List<Reminder> Reminders { get; set; } = [];
    public bool PomodoroFocus { get; set; } = true;
    /// <summary>Pomodoro phases, minutes, and the sessions finished today.</summary>
    public int PomodoroWorkMin { get; set; } = 25;
    public int PomodoroBreakMin { get; set; } = 5;
    public int PomodoroLongMin { get; set; } = 15;
    public DateTime PomodoroCountedOn { get; set; }
    public int PomodoroDone { get; set; }
    public List<Alarm> Alarms { get; set; } = [];
    /// <summary>The clock widget: face "classic", "minimal" or "digital"; the open tab of the large one.</summary>
    public string ClockFace { get; set; } = "classic";
    public string ClockTab { get; set; } = "clock";
    /// <summary>The seconds hand sweeps smoothly (about 1% CPU per face) or jumps once a second (almost free).</summary>
    public bool ClockSweep { get; set; } = true;
    /// <summary>Widgets "on top of everything" instead of on the desktop (default: on the desktop).</summary>
    public bool WidgetsOnTop { get; set; }
    /// <summary>The tray's "pause": widgets stop animating and polling until resumed.</summary>
    public bool WidgetsPaused { get; set; }
    /// <summary>The weather widget's slow background (mist, drops, snow, a warm glare).</summary>
    public bool WeatherAtmosphere { get; set; } = true;
    /// <summary>The note on the note widget (by when it was made; null = the newest).</summary>
    public DateTime? StickyNote { get; set; }
    /// <summary>The photo widget: "folder", "single" or "thisday"; its folder ("" = Pictures) or file; slideshow settings.</summary>
    public string PhotoMode { get; set; } = "folder";
    public string PhotoFolder { get; set; } = "";
    public string PhotoFile { get; set; } = "";
    public int PhotoIntervalMin { get; set; } = 5;
    public bool PhotoShuffle { get; set; } = true;
    public bool PhotoSubfolders { get; set; } = true;
    public bool PhotoKenBurns { get; set; } = true;
    /// <summary>Focus points picked by hand: file → (x, y), 0..1 of the picture.</summary>
    public Dictionary<string, double[]> PhotoFocus { get; set; } = [];
    public string RestoreToasts { get; set; } = ""; // "1"/"0" while our "Не беспокоить" is on

    // behaviour
    public bool HideInFullscreen { get; set; } = true;
    /// <summary>The edge curtain: swipe the island out through the screen edge and it stays
    /// there as a small translucent card (character, clock, unread badge) until pulled back.</summary>
    public bool CurtainEnabled { get; set; } = true;
    /// <summary>Which edge the curtain card lives on: "right" (default) or "left".</summary>
    public string CurtainEdge { get; set; } = "right";
    /// <summary>Edge card width in DIPs, 48…104.</summary>
    public int CurtainCardSize { get; set; } = 72;
    /// <summary>Edge card opacity, 30…100 percent.</summary>
    public int CurtainCardOpacity { get; set; } = 72;
    /// <summary>The island is tucked away behind the edge card right now (remembered across restarts).</summary>
    public bool CurtainHidden { get; set; }
    /// <summary>Monitor the edge card belongs to, as [x, y, width, height] in DIPs (null = primary).</summary>
    public double[]? CurtainScreen { get; set; }
    /// <summary>Show the hint about supported companion programs (Settings → Supported programs).</summary>
    public bool SupportedAppsHint { get; set; } = true;
    /// <summary>While Axel Keys is running, Lagoon's own auto-layout stands down so the two never fight.</summary>
    public bool AxelPausesLayout { get; set; } = true;
    /// <summary>Show the small "typed → fixed · Pause to undo" hint by the pill after a smart-input fix.</summary>
    public bool SmartInputHint { get; set; } = true;
    /// <summary>Attached to the top edge of the screen like a notch (true) or floating pill (false).
    /// Only at the top place; at a side or on the taskbar the island floats and this is kept for the return.</summary>
    public bool Docked { get; set; }
    /// <summary>The MacBook-notch variant: pure black at the screen edge, melting by gradient
    /// into the island's own colour, no rim line — the island reads as part of the bezel.
    /// Implies Docked at the top; at a side/taskbar the black gradient follows that edge.</summary>
    public bool NotchBlack { get; set; }
    /// <summary>Where the island lives: "top" (the free place, CenterX/Top), "left", "right" or "taskbar"
    /// (anchored to that edge of its monitor, opening inward; see IslandPlacement).</summary>
    public string IslandPosition { get; set; } = "top";
    /// <summary>Along the anchored edge, 0…1 of its length (0.5 = the middle); a drag along the edge moves it.</summary>
    public double IslandEdgeOffset { get; set; } = 0.5;
    /// <summary>The monitor (display name, or its bounds when unnamed) the anchored island belongs to; "" = the primary one.</summary>
    public string IslandMonitor { get; set; } = "";
    public bool ExpandOnHover { get; set; } = true;
    /// <summary>A cursor flying onto the island over another window (a game, a hand on its way to the tabs) goes through it.</summary>
    public bool YieldToCursor { get; set; } = true;
    /// <summary>The island remembers where it was moved for each program in front, and floats there.</summary>
    public bool PlacePerApp { get; set; }
    /// <summary>Process name (lower case) → [centre x, top] in DIPs.</summary>
    public Dictionary<string, double[]> AppPlaces { get; set; } = [];

    // Home tab, "build it yourself"
    public bool HomeActions { get; set; } = true;
    public bool HomeMusic { get; set; } = true;
    public bool HomeWeather { get; set; } = true;
    public List<string> Actions { get; set; } =
        ["region", "full", "ocr", "qr", "picker", "cleantext", "record", "command", "translate", "pin", "livetranslate", "screentranslate", "summary", "ocrclip", "lock", "reading", "videodl"];


    // actions
    public string Command { get; set; } = "";
    public string TranslateTo { get; set; } = "";
    /// <summary>Where "Translate" goes: the chosen language, or the interface language when not set.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string TranslateTarget => string.IsNullOrWhiteSpace(TranslateTo) ? Loc.Lang : TranslateTo;
    /// <summary>Interface language: "" = like Windows, or en / ru / uk / es / de / pt / zh.</summary>
    public string Language { get; set; } = "";
    /// <summary>Look for a newer release on GitHub now and then.</summary>
    public bool AutoUpdateCheck { get; set; } = true;
    /// <summary>The update version ("2.2.0") whose banner on Home was put off with "Позже"; a newer one shows again.</summary>
    public string DismissedUpdateVersion { get; set; } = "";
    /// <summary>Apps pinned to the row at the bottom of Home.</summary>
    public List<string> DockApps { get; set; } = [];
    public bool HomeApps { get; set; } = true;
    /// <summary>Clean desktop: hide the desktop icons (undone on exit). The taskbar is left alone.</summary>
    public bool CleanDesktop { get; set; }
    public bool TaskbarWasAutoHide { get; set; }
    public bool IconsWereVisible { get; set; } = true;
    public bool RecordSystemAudio { get; set; } = true;
    /// <summary>Off by default: recording the screen must not open the microphone until the
    /// user explicitly switches it on (Settings → «Запись экрана: микрофон»).</summary>
    public bool RecordMicrophone { get; set; }

    /// <summary>
    /// The VPN app the control-centre tile opens, picked by hand in Settings: its name
    /// ("Sota VPN"), and for a file of the user's own also its path. Both "" = Auto
    /// (a Windows VPN profile if there is one, else the first known app found).
    /// A pick that disappears falls back to Auto; see <see cref="VpnSelection"/>.
    /// </summary>
    public string VpnAppName { get; set; } = "";
    public string VpnAppPath { get; set; } = "";
    /// <summary>The Windows VPN profile (server) the tile connects; "" = the first profile.</summary>
    public string VpnProfile { get; set; } = "";

    /// <summary>The user's Zapret folder (Flowseal), remembered once found or downloaded; "" = search again.</summary>
    public string ZapretPath { get; set; } = "";

    /// <summary>The Zapret card on the System page is expanded; folded by default.</summary>
    public bool ZapretExpanded { get; set; }

    /// <summary>The source used last in the Music tab (see MusicPlayers).</summary>
    public string MusicSource { get; set; } = "";
    public string MusicFolder { get; set; } = "";
    public List<RadioDirectory.Station> RadioLiked { get; set; } = [];

    // chat
    public string ChatProvider { get; set; } = "gemini";
    /// <summary>When a real event last came from Claude Code's / Codex's hook (null = never since the hooks were set up).</summary>
    public DateTime? ClaudeLastEvent { get; set; }
    public DateTime? CodexLastEvent { get; set; }
    private string _geminiKey = "", _geminiKeySealed = "";

    /// <summary>The Gemini key itself: kept in memory only, never written as text (see <see cref="GeminiVoiceApiKeySealed"/>).</summary>
    [JsonIgnore]
    public string GeminiVoiceApiKey
    {
        get => _geminiKey;
        set
        {
            value ??= "";
            if (value == _geminiKey) return;
            _geminiKey = value;
            _geminiKeySealed = Seal(value);
            Log.Hide(value);
        }
    }

    /// <summary>The Gemini key as written to the file: sealed for this Linux user, base64.</summary>
    public string GeminiVoiceApiKeySealed
    {
        get => _geminiKeySealed;
        set
        {
            _geminiKeySealed = value ?? "";
            _geminiKey = Unseal(_geminiKeySealed);
            Log.Hide(_geminiKey);
        }
    }

    /// <summary>Base URL of the user's own OpenAI-compatible API (e.g. https://api.openai.com/v1), empty until entered.</summary>
    public string CustomAiBaseUrl { get; set; } = "";

    /// <summary>Model name for the user's own AI (e.g. gpt-4o-mini), empty until entered.</summary>
    public string CustomAiModel { get; set; } = "";

    private string _customAiKey = "", _customAiKeySealed = "";

    /// <summary>The "Свой ИИ" key itself: kept in memory only, never written as text (see <see cref="CustomAiApiKeySealed"/>).</summary>
    [JsonIgnore]
    public string CustomAiApiKey
    {
        get => _customAiKey;
        set
        {
            value ??= "";
            if (value == _customAiKey) return;
            _customAiKey = value;
            _customAiKeySealed = Seal(value);
            Log.Hide(value);
        }
    }

    /// <summary>The "Свой ИИ" key as written to the file: sealed for this Linux user, base64.</summary>
    public string CustomAiApiKeySealed
    {
        get => _customAiKeySealed;
        set
        {
            _customAiKeySealed = value ?? "";
            _customAiKey = Unseal(_customAiKeySealed);
            Log.Hide(_customAiKey);
        }
    }

    /// <summary>Migration: a key saved by the old "Morstq AI" field is adopted once, then forgotten (never written back).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string MorstqApiKeySealed
    {
        get => "";
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && string.IsNullOrWhiteSpace(_customAiKeySealed))
                CustomAiApiKeySealed = value;
        }
    }


    private string _auddKey = "", _auddKeySealed = "";

    /// <summary>The user's AudD key (song recognition): in memory only, never written as text.</summary>
    [JsonIgnore]
    public string AuddApiKey
    {
        get => _auddKey;
        set
        {
            value ??= "";
            if (value == _auddKey) return;
            _auddKey = value;
            _auddKeySealed = Seal(value);
            Log.Hide(value);
        }
    }

    /// <summary>The AudD key as written to the file: sealed for this Linux user, base64.</summary>
    public string AuddApiKeySealed
    {
        get => _auddKeySealed;
        set
        {
            _auddKeySealed = value ?? "";
            _auddKey = Unseal(_auddKeySealed);
            Log.Hide(_auddKey);
        }
    }

    /// <summary>Yandex OAuth app ClientID for the smart home (not a secret). Empty = Lagoon's own app.</summary>
    public string YandexClientId { get; set; } = "";

    /// <summary>Lagoon's own Yandex access app (public id, not a secret): sign-in works out of the box.
    /// A ClientID the user typed themselves always wins and is never overwritten.</summary>
    public const string DefaultYandexClientId = "d54e2eec2a9e4343b361df2efd0d1a56";

    [System.Text.Json.Serialization.JsonIgnore]
    public string EffectiveYandexClientId =>
        string.IsNullOrWhiteSpace(YandexClientId) ? DefaultYandexClientId : YandexClientId.Trim();

    private string _yandexToken = "", _yandexTokenSealed = "";

    /// <summary>The Yandex smart-home OAuth token: memory only, never written as text.</summary>
    [JsonIgnore]
    public string YandexHomeToken
    {
        get => _yandexToken;
        set
        {
            value ??= "";
            if (value == _yandexToken) return;
            _yandexToken = value;
            _yandexTokenSealed = Seal(value);
            Log.Hide(value);
        }
    }

    /// <summary>The Yandex token as written to the file: sealed for this Linux user (see Seal).</summary>
    public string YandexHomeTokenSealed
    {
        get => _yandexTokenSealed;
        set
        {
            _yandexTokenSealed = value ?? "";
            _yandexToken = Unseal(_yandexTokenSealed);
            Log.Hide(_yandexToken);
        }
    }

    // Linux has no DPAPI: secrets are AES-256-GCM under a random key. The key
    // lives in the desktop keyring (Secret Service) when one answers; the
    // fallback is ~/.config/lagoon-linux/.seal-key (0600, folder 0700) — the
    // same trust level as the settings file itself, which stops casual reading
    // and syncing the file elsewhere, not someone logged in as you. Settings
    // → Check says which backend is in use.
    private static byte[]? _sealKey;

    /// <summary>"keyring", "file", or "" until a secret was first sealed/unsealed this run.</summary>
    public static string SealBackend { get; private set; } = "";

    private static byte[] SealKey()
    {
        if (_sealKey != null) return _sealKey;
        var path = Path.Combine(LinuxEnv.ConfigDir, ".seal-key");
        byte[]? fileKey = null;
        try
        {
            if (File.Exists(path))
            {
                var key = Convert.FromBase64String(File.ReadAllText(path).Trim());
                if (key.Length == 32) fileKey = key;
            }
        }
        catch { /* regenerate below */ }

        // the keyring wins; a file key from older versions is migrated into it
        // and the file removed only after the keyring proves it kept the key
        try
        {
            var stored = SecretService.GetSealKey();
            if (stored != null && Convert.FromBase64String(stored) is { Length: 32 } ringKey)
            {
                SealBackend = "keyring";
                return _sealKey = ringKey;
            }
            var candidate = fileKey ?? RandomNumberGenerator.GetBytes(32);
            if (SecretService.StoreSealKey(Convert.ToBase64String(candidate)))
            {
                SealBackend = "keyring";
                try { if (File.Exists(path)) File.Delete(path); } catch { /* the keyring copy is the live one */ }
                return _sealKey = candidate;
            }
        }
        catch (Exception ex) { Log.Write("seal key: keyring unavailable (" + ex.GetType().Name + ")"); }

        SealBackend = "file";
        if (fileKey != null) return _sealKey = fileKey;
        var fresh = RandomNumberGenerator.GetBytes(32);
        LinuxEnv.WritePrivate(path, Convert.ToBase64String(fresh));
        return _sealKey = fresh;
    }

    private static string Seal(string text)
    {
        if (text.Length == 0) return "";
        var plain = Encoding.UTF8.GetBytes(text);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(SealKey(), 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return "v2:" + Convert.ToBase64String([.. nonce, .. cipher, .. tag]);
    }

    private static string Unseal(string sealedText)
    {
        if (sealedText.Length == 0) return "";
        try
        {
            if (!sealedText.StartsWith("v2:", StringComparison.Ordinal))
            {
                // a Windows DPAPI blob copied over: it cannot be opened here, enter the key again
                Log.Write("settings: a sealed value from Windows can't be decrypted on Linux");
                return "";
            }
            var raw = Convert.FromBase64String(sealedText[3..]);
            var plain = new byte[raw.Length - 12 - 16];
            using var aes = new AesGcm(SealKey(), 16);
            aes.Decrypt(raw.AsSpan(0, 12), raw.AsSpan(12, plain.Length), raw.AsSpan(raw.Length - 16), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex)
        {
            Log.Write("settings: a sealed value can't be decrypted (" + ex.GetType().Name + ")");
            return "";
        }
    }
    /// <summary>Desktop widgets that are on, and where each one sits (left, top in DIPs).</summary>
    public List<string> DesktopWidgets { get; set; } = [];
    public Dictionary<string, double[]> WidgetPlaces { get; set; } = [];
    /// <summary>The look of all widgets, and the widgets that have a look of their own.</summary>
    public string WidgetTheme { get; set; } = "liquid";
    public Dictionary<string, string> WidgetThemeOf { get; set; } = [];
    public bool WidgetLiveGlass { get; set; } = true;
    public bool WidgetsHidden { get; set; }
    public List<WidgetTodo> WidgetTodos { get; set; } = [];
    public string WaterDay { get; set; } = "";
    public int WaterCount { get; set; }
    public int WaterGoal { get; set; } = 8;
    public string CountdownTitle { get; set; } = "";
    public DateTime? CountdownDate { get; set; }
    /// <summary>Per widget: its size (S, M, T, L, W, X — see WidgetSizes), accent (hex), how much glass (0..1); the world clock's cities.</summary>
    public Dictionary<string, string> WidgetSizeOf { get; set; } = [];
    /// <summary>The folder widget's folder ("" until one is chosen).</summary>
    public string WidgetFolderPath { get; set; } = "";
    public Dictionary<string, string> WidgetAccentOf { get; set; } = [];
    public Dictionary<string, double> WidgetGlassOf { get; set; } = [];
    public bool WidgetTipShown { get; set; }
    /// <summary>The glass of the widgets: how much the rim bends the picture (0..1) and how soft the blur is (px).</summary>
    public double GlassRefraction { get; set; } = 0.6;
    public double GlassBlur { get; set; } = 36;
    /// <summary>The widget grid: "A" (cell 72, gap 16) or "B" (cell 76, gap 12); its version (2 = cells, S 2×2…).</summary>
    public string WidgetGrid { get; set; } = "A";
    /// <summary>The music widget's visualiser: "wave", "bars", "ring" or "off".</summary>
    public string MusicViz { get; set; } = "wave";
    /// <summary>Lyrics sync shift, ms (−500…+500, step 50): more = the lines come earlier.</summary>
    public int LyricsOffsetMs { get; set; }
    /// <summary>Equaliser (through Equalizer APO): 10 bands in dB, ±12.</summary>
    public double[] EqGains { get; set; } = new double[10];
    public bool EqBypass { get; set; }
    /// <summary>The preset the bands came from ("" once a band is moved by hand).</summary>
    public string EqPreset { get; set; } = "Плоский";
    public Dictionary<string, double[]> EqCustom { get; set; } = [];
    public int WidgetGridVersion { get; set; }
    /// <summary>Where the widgets are, per set of monitors (key: positions and resolutions of the monitors).</summary>
    public Dictionary<string, Dictionary<string, double[]>> WidgetLayouts { get; set; } = [];
    public List<string> WorldCities { get; set; } = ["Нью-Йорк", "Лондон", "Токио", "Париж", "Дубай", "Сидней"];
    public string GeminiVoice { get; set; } = "Kore";
    public int GeminiVoiceVolume { get; set; } = 100;

    // files to the phone (Wi-Fi page + the shared @LagoonFiles_bot relay).
    // Settings files from the old own-bot mode (TelegramBotTokenSealed,
    // TelegramChatId, …) still load: unknown fields are ignored, and the old
    // token disappears from the file on the next save.
    /// <summary>The Wi-Fi file page and the Lagoon Files queue reader run only while this is on.</summary>
    public bool PhoneFilesEnabled { get; set; }
    /// <summary>Where received files land ("" = Downloads\Lagoon).</summary>
    public string FilesReceiveFolder { get; set; } = "";
    /// <summary>This installation's id on the Lagoon Files relay ("" until first pairing).</summary>
    public string LagoonFilesComputerId { get; set; } = "";
    /// <summary>Last working relay addresses, newest first (the baked-in default is tried after them).</summary>
    public List<string> LagoonFilesServerUrls { get; set; } = [];
    /// <summary>Whether the relay last said this computer is paired with a chat.</summary>
    public bool LagoonFilesPaired { get; set; }
    /// <summary>The paired account as the relay calls it ("@username" or a name), for the status line.</summary>
    public string LagoonFilesPairedName { get; set; } = "";

    /// <summary>Password vault auto-lock after this many idle minutes (0 = never). Only the timeout is a setting — never any password.</summary>
    public int VaultAutoLockMinutes { get; set; } = 5;

    // Legacy games data from older versions: games added by hand ("name|path"), counted play
    // time (game id -> [minutes, last played as Unix seconds]), the library order, and an Epic
    // folder pointed at by hand. Kept so saving settings never wipes data out of settings.json;
    // nothing in the island reads it any more.
    public List<string> ManualGames { get; set; } = [];
    public Dictionary<string, double[]> GamePlay { get; set; } = [];
    public string GameSort { get; set; } = "recent";
    public string EpicFolder { get; set; } = "";

    // ping monitor: a live graph and number in the pill (off by default; one small probe a second)
    public bool PingEnabled { get; set; }
    /// <summary>Host to ping ("" = the default gateway).</summary>
    public string PingHost { get; set; } = "";
    /// <summary>Show the ping in the folded pill always, or only while a game is in front.</summary>
    public bool PingAlways { get; set; }

    /// <summary>Own sound and pill animation per island event (see EventFx); missing = the default.</summary>
    public Dictionary<string, EventFxChoice> EventFx { get; set; } = [];

    private string _lagoonFilesSecret = "", _lagoonFilesSecretSealed = "";

    /// <summary>The relay secret itself: kept in memory only, never written as text (see <see cref="LagoonFilesSecretSealed"/>).</summary>
    [JsonIgnore]
    public string LagoonFilesSecret
    {
        get => _lagoonFilesSecret;
        set
        {
            value ??= "";
            if (value == _lagoonFilesSecret) return;
            _lagoonFilesSecret = value;
            _lagoonFilesSecretSealed = Seal(value);
            Log.Hide(value);
        }
    }

    /// <summary>The relay secret as written to the file: sealed for this Linux user, base64.</summary>
    public string LagoonFilesSecretSealed
    {
        get => _lagoonFilesSecretSealed;
        set
        {
            _lagoonFilesSecretSealed = value ?? "";
            _lagoonFilesSecret = Unseal(_lagoonFilesSecretSealed);
            Log.Hide(_lagoonFilesSecret);
        }
    }

    /// <summary>
    /// Make sure this computer has a relay identity, generating one on first use.
    /// An id whose secret cannot be read (settings copied from another PC) is
    /// replaced together with the secret: the relay knows that id under the old
    /// secret and would refuse this one forever. True when something changed
    /// and the caller should save.
    /// </summary>
    public bool EnsureLagoonFilesIdentity()
    {
        if (LagoonFiles.IsValidComputerId(LagoonFilesComputerId)
            && LagoonFiles.IsValidSecret(LagoonFilesSecret))
            return false;
        LagoonFilesComputerId = LagoonFiles.GenerateComputerId();
        LagoonFilesSecret = LagoonFiles.GenerateSecret();
        LagoonFilesPaired = false;
        LagoonFilesPairedName = "";
        return true;
    }

    /// <summary>The settings file; tests point it elsewhere.</summary>
    internal static string FilePath { get; set; } = Path.Combine(LinuxEnv.ConfigDir, "settings.json");

    private const int CurrentVersion = 3;

    private static void RenameKey<T>(Dictionary<string, T>? dict, string from, string to)
    {
        if (dict != null && dict.TryGetValue(from, out var value) && !dict.ContainsKey(to))
        {
            dict[to] = value;
            dict.Remove(from);
        }
    }

    internal static Settings Load()
    {
        Settings s;
        bool existed = File.Exists(FilePath);
        FirstRun = !existed;
        string? plainKey = null;
        bool hadMailSettings = false;
        try
        {
            if (existed)
            {
                var text = File.ReadAllText(FilePath);
                s = JsonSerializer.Deserialize<Settings>(text) ?? new Settings();
                hadMailSettings = text.Contains("\"MailPasswordSealed\"") || text.Contains("\"MailEmail\"");
                // up to 2.0.0 the Gemini key was written as plain text; only then
                // is the file worth parsing a second time (it never is, these days)
                if (text.Contains("\"GeminiVoiceApiKey\":"))
                    plainKey = (JsonNode.Parse(text) as JsonObject)?["GeminiVoiceApiKey"]?.GetValue<string>();
            }
            else s = new Settings();
        }
        catch (Exception ex)
        {
            Log.Write("settings: unreadable, starting fresh (" + ex.GetType().Name + ")");
            s = new Settings();
        }
        if (!string.IsNullOrEmpty(plainKey))
        {
            if (s.GeminiVoiceApiKey.Length == 0) s.GeminiVoiceApiKey = plainKey;
            s.Save();   // written again without the plain key
        }
        if (hadMailSettings) s.Save();   // written again without the old mail fields/password

        // a hand-edited file may hold nulls where the defaults belong
        s.HideHotkey ??= "Ctrl+Alt+I";
        s.OpenHotkey ??= "Ctrl+Alt+O";
        s.ScreenshotHotkey ??= "Ctrl+Alt+S";
        s.RecordHotkey ??= "Ctrl+Alt+R";
        s.ThemeHotkey ??= "Ctrl+Alt+T";
        s.CommandHotkey ??= "Alt+Space";
        s.VpnAppName ??= "";
        s.VpnAppPath ??= "";
        s.VpnProfile ??= "";
        s.ZapretPath ??= "";
        if (string.IsNullOrWhiteSpace(s.StartTab) || s.StartTab == "TabMail") s.StartTab = "TabHome";
        s.CustomCommands ??= [];
        s.CustomCommands.RemoveAll(c => c == null || string.IsNullOrWhiteSpace(c.Name) || string.IsNullOrWhiteSpace(c.Value));
        s.IslandPosition = IslandPlacement.Id(IslandPlacement.Parse(s.IslandPosition));
        s.IslandMonitor ??= "";
        if (double.IsNaN(s.IslandEdgeOffset)) s.IslandEdgeOffset = 0.5;
        s.IslandEdgeOffset = Math.Clamp(s.IslandEdgeOffset, 0, 1);
        s.NewYearMode ??= "auto";
        s.TreeOrnaments = NewYear.CleanOrnaments(s.TreeOrnaments);
        s.WidgetFolderPath ??= "";
        s.MorningCardOn ??= "";
        s.EveningCardOn ??= "";
        s.NotifyMutedApps = (s.NotifyMutedApps ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        s.NotifySeenApps = (s.NotifySeenApps ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).ToList();
        if (s.NotifyDisplay is not ("island" or "system")) s.NotifyDisplay = "island";
        if (s.CurtainEdge is not ("right" or "left")) s.CurtainEdge = "right";
        s.CurtainCardSize = Math.Clamp(s.CurtainCardSize, 48, 104);
        s.CurtainCardOpacity = Math.Clamp(s.CurtainCardOpacity, 30, 100);
        if (s.CurtainScreen is { Length: not 4 }) s.CurtainScreen = null;
        s.CurtainHotkey ??= "Ctrl+Alt+H";
        s.NotifyQuietFrom = ((s.NotifyQuietFrom % 24) + 24) % 24;
        s.NotifyQuietTo = ((s.NotifyQuietTo % 24) + 24) % 24;
        s.ManualGames = (s.ManualGames ?? []).Where(g => !string.IsNullOrWhiteSpace(g)).ToList();
        s.GamePlay ??= [];
        if (s.GameSort is not ("recent" or "name" or "played")) s.GameSort = "recent";
        s.PingHost ??= "";
        s.EventFx ??= [];
        if (existed) s.Onboarded = true;   // people who already use it never get the welcome steps
        s.Actions ??= [];
        s.Actions.RemoveAll(a => a == "games");   // 3.0.0: the games button is gone for good
        // 3.0.0: the "Приложения" desktop widget changed its id; keep the user's widget and its place
        string oldAppsId = string.Concat("launch", "er");
        s.DesktopWidgets = (s.DesktopWidgets ?? []).Select(w => w == oldAppsId ? "apps" : w).Distinct().ToList();
        RenameKey(s.WidgetPlaces, oldAppsId, "apps");
        RenameKey(s.WidgetThemeOf, oldAppsId, "apps");
        RenameKey(s.WidgetSizeOf, oldAppsId, "apps");
        RenameKey(s.WidgetAccentOf, oldAppsId, "apps");
        RenameKey(s.WidgetGlassOf, oldAppsId, "apps");
        foreach (var layout in (s.WidgetLayouts ?? []).Values) RenameKey(layout, oldAppsId, "apps");
        // 3.1.0 glass: the old combined lens-depth becomes both new sliders
        if (s.GlassLens < 0) s.GlassLens = Math.Clamp(s.GlassLensDepth, 0, 100);
        if (s.GlassDepth < 0) s.GlassDepth = Math.Clamp(s.GlassLensDepth, 0, 100);
        s.GlassLens = Math.Clamp(s.GlassLens, 0, 100);
        s.GlassDepth = Math.Clamp(s.GlassDepth, 0, 100);
        s.ProfileId ??= ""; s.ClockFont ??= ""; s.BorderColor ??= ""; s.ScriptFolder ??= "";
        if (s.CoverShape is not ("rounded" or "circle" or "disc")) s.CoverShape = "rounded";
        if (s.IslandShape is not ("capsule" or "soft" or "strict")) s.IslandShape = "capsule";
        if (double.IsNaN(s.BorderWidth)) s.BorderWidth = 1;
        s.BorderWidth = Math.Clamp(s.BorderWidth, 0, 4);
        s.ScriptIntervalSec = Math.Clamp(s.ScriptIntervalSec, 5, 3600);
        s.ScriptTimeoutSec = Math.Clamp(s.ScriptTimeoutSec, 1, 60);
        if (s.Version < CurrentVersion)
        {
            // v3: glass was unreadable and the waves too much → solid & calm
            s.GlassOpacity = 1;
            s.LiquidWaves = false;
            s.Version = CurrentVersion;
        }
        return s;
    }

    // ------------------------------------------------------------------ --safe

    /// <summary>--safe: what 1.8.0 added is off for this run. Only in memory: the file keeps the user's values.</summary>
    public static bool Safe { get; private set; }

    /// <summary>Per setting: the user's own value and the one --safe put in its place.</summary>
    private Dictionary<string, (JsonNode? Own, JsonNode? Safe)>? _safeSwaps;

    public void EnterSafeMode()
    {
        Safe = true;
        var own = JsonSerializer.SerializeToNode(this) as JsonObject;
        ShowLevels = false;
        ShowProgress = false;
        FollowMonitor = false;
        Karaoke = false;
        PillExtra = 0;
        Roundness = 100;
        IdleOpacity = 100;
        Font = "";
        GeminiVoiceApiKey = "";
        CustomAiApiKey = "";
        Onboarded = true;
        SeenVersion = Updater.Current.ToString(3);
        var safe = JsonSerializer.SerializeToNode(this) as JsonObject;
        _safeSwaps = [];
        if (own == null || safe == null) return;
        foreach (var (name, value) in safe)
            if (!JsonNode.DeepEquals(own[name], value)) _safeSwaps[name] = (own[name]?.DeepClone(), value?.DeepClone());
        Log.Write("safe mode: " + (_safeSwaps.Count == 0 ? "nothing to switch off" : "off for this run: " + string.Join(", ", _safeSwaps.Keys)));
    }

    /// <summary>Demo / screenshot mode: never touch the user's files.</summary>
    public static bool ReadOnly { get; set; }

    private static readonly object WriteLock = new();
    private Timer? _saveSoon;
    private int _saveSoonPending;

    public void Save()
    {
        Interlocked.Exchange(ref _saveSoonPending, 0);
        _saveSoon?.Change(Timeout.Infinite, Timeout.Infinite);
        if (ReadOnly) return;
        Write(Snapshot());
    }

    /// <summary>
    /// Saves after 500 ms without changes, off the UI thread, the latest state: for sliders and scrubbers, which
    /// change many times a second (each change used to write the file).
    /// </summary>
    public void SaveSoon()
    {
        if (ReadOnly) return;
        Interlocked.Exchange(ref _saveSoonPending, 1);
        _saveSoon ??= new Timer(_ => SaveSoonNow());
        _saveSoon.Change(500, Timeout.Infinite);
    }

    /// <summary>A pending <see cref="SaveSoon"/> is written now (on exit).</summary>
    public void Flush()
    {
        if (Interlocked.Exchange(ref _saveSoonPending, 0) == 1) Save();
    }

    private void SaveSoonNow()
    {
        if (Interlocked.Exchange(ref _saveSoonPending, 0) == 0) return;
        // the values are read where they are changed (the UI thread), the file is written here
        string? json = null;
        try
        {
            json = Avalonia.Threading.Dispatcher.UIThread.CheckAccess()
                ? Snapshot()
                : Avalonia.Threading.Dispatcher.UIThread.Invoke(Snapshot);
        }
        catch (Exception ex) { Log.Write("settings: save soon: " + ex.GetType().Name); }
        if (json != null) Write(json);
    }

    private string Snapshot()
    {
        var json = JsonSerializer.SerializeToNode(this) as JsonObject ?? [];
        // a value --safe changed goes back to the user's own, unless the user changed it in this run
        foreach (var (name, (own, safe)) in _safeSwaps ?? [])
            if (JsonNode.DeepEquals(json[name], safe)) json[name] = own?.DeepClone();
        return json.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static void Write(string json)
    {
        lock (WriteLock)
        {
            try
            {
                // atomic swap, 0600: the file holds sealed secrets
                LinuxEnv.WritePrivate(FilePath, json);
            }
            catch (Exception ex) { Log.Write("settings: not saved (" + ex.GetType().Name + ")"); }
        }
    }
}
