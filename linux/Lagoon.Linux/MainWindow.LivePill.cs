using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The live pill and the strolling pet (morstq's picks 11 and 12):
/// 11 — the island's accent and tint follow the desktop wallpaper's dominant colour. The wallpaper
/// file comes from the registry (HKCU\Control Panel\Desktop), is sampled down to 24×24 once and cached
/// by path + write time; a change is noticed through UserPreferenceChanged and a watcher on the
/// TranscodedWallpaper file — no polling. Colour changes glide over about a second. Off by default,
/// so a hand-made Atelier theme never recolours itself behind the user's back.
/// 12 — the chosen character sometimes strolls along the folded pill, dances while music plays and
/// shivers in the frost (umbrella in rain, hat in snow, shades in heat). It is click-through and the
/// state machine only ticks while the folded pill is on screen.
/// </summary>
public partial class MainWindow
{
    // ------------------------------------------------------------------ 11: wallpaper colours

    private Color? _wallpaperDominant;
    private string _wallpaperKey = "";
    private FileSystemWatcher? _wallpaperWatch;
    private bool _livePillInit;

    private void InitLivePill()
    {
        if (_livePillInit) return;
        _livePillInit = true;
        // Linux: следим за файлом обоев рабочего стола (gsettings/KDE/XFCE — WallpaperService).
        // Asking gsettings is external work: background, or a slow D-Bus freezes the pill.
        Task.Run(() =>
        {
            try
            {
                if (WallpaperPath() is { } wp && System.IO.Path.GetDirectoryName(wp) is { } dir && Directory.Exists(dir))
                {
                    _wallpaperWatch = new FileSystemWatcher(dir, System.IO.Path.GetFileName(wp))
                    { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size };
                    _wallpaperWatch.Changed += (_, _) => RefreshWallpaperPill();
                    _wallpaperWatch.EnableRaisingEvents = true;
                }
            }
            catch (Exception e) { Log.Write("live pill watch: " + e.Message); }
            RefreshWallpaperPill();
        });
    }

    /// <summary>Текущий файл обоев: где рабочий стол Linux его записывает (WallpaperService).</summary>
    private static string? WallpaperPath() => Services.WallpaperService.WallpaperPath();

    /// <summary>Re-read the wallpaper if it changed (cached by path + write time + size), then re-tint.</summary>
    private int _wallpaperBusy;

    private void RefreshWallpaperPill()
    {
        if (!_settings.WallpaperPill) return;
        if (Interlocked.Exchange(ref _wallpaperBusy, 1) == 1) return;
        // gsettings + file decode in the background; only the re-tint is UI work
        Task.Run(() =>
        {
            try
            {
                var path = WallpaperPath();
                if (path == null) return;
                var info = new FileInfo(path);
                var key = WallpaperPill.CacheKey(path, info.LastWriteTimeUtc, info.Length);
                if (key == _wallpaperKey && _wallpaperDominant != null) return;   // same picture: nothing to do
                _wallpaperKey = key;
                // decode tiny: the dominant colour does not need the full picture (memory rule)
                var bytes = File.ReadAllBytes(path);
                var img = BitmapImage.DecodeToWidth(new MemoryStream(bytes), 48);
                _wallpaperDominant = ColorTools.Dominant(img);
                Dispatcher.UIThread.BeginInvoke(() => ApplyTheme());   // re-tints through ApplyWallpaperPill below, with the glide
            }
            catch (Exception e) { Log.Write("live pill: " + e.Message); }
            finally { Interlocked.Exchange(ref _wallpaperBusy, 0); }
        });
    }

    /// <summary>
    /// Called at the end of ApplyTheme: when the live pill is on, the accent and island brushes glide
    /// to the wallpaper-derived colours. The manual theme in settings is never rewritten — switching
    /// the toggle off (or picking a theme) brings it back exactly as it was.
    /// </summary>
    private void ApplyWallpaperPill()
    {
        if (!_settings.WallpaperPill || _wallpaperDominant is not Color dom) return;
        bool dark = _settings.DarkTheme;
        var manual = Services.Theme.Parse(_settings.IslandColor) ?? Colors.Black;
        var tint = WallpaperPill.IslandTint(manual, dom, dark);
        // the island background as Services.Theme.Apply composed it (light themes wash the colour out)
        var bg = dark ? tint
             : tint == Colors.Black ? Color.FromRgb(0xF6, 0xF6, 0xF9)
             : WallpaperPill.Blend(tint, Colors.White, 0.86);
        var accent = WallpaperPill.Accent(dom, dark, bg);
        byte a = (byte)Math.Round(Math.Clamp(_settings.GlassOpacity, 0.4, 1) * 255);
        GlideBrush("Accent", accent);
        GlideBrush("IslandBg", Color.FromArgb(a, bg.R, bg.G, bg.B));
        _pinned.SetAccent(accent);   // the pinned window's frame follows too
    }

    /// <summary>Swap a resource brush for one that animates to the new colour over about a second.</summary>
    private void GlideBrush(string name, Color to)
    {
        var r = Application.Current.Resources;
        var from = (r[name] as SolidColorBrush)?.Color ?? to;
        if (from == to) { r[name] = new SolidColorBrush(to); return; }
        var brush = new SolidColorBrush(from);
        r[name] = brush;
        brush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(to, TimeSpan.FromMilliseconds(900))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void WallpaperPill_Click(object sender, RoutedEventArgs e)
    {
        _settings.WallpaperPill = WallpaperPillSwitch.IsChecked == true;
        _settings.Save();
        if (_settings.WallpaperPill) { _wallpaperKey = ""; RefreshWallpaperPill(); }
        else ApplyTheme();   // back to the hand-made theme, exactly as it was
    }

    // ------------------------------------------------------------------ 12: the strolling pet

    private readonly PetWalk _pet = new();

    private void PetWalk_Click(object sender, RoutedEventArgs e)
    {
        _settings.PetWalk = PetWalkSwitch.IsChecked == true;
        _settings.Save();
        if (!_settings.PetWalk) ResetPet();
    }

    private void HolidayHats_Click(object sender, RoutedEventArgs e)
    {
        _settings.HolidayHats = HolidayHatsSwitch.IsChecked == true;
        _settings.Save();
        if (!_settings.HolidayHats)
            foreach (var ch in new[] { Character, MenuBuddy, ChatBuddy }) ch.Hat = HatKind.None;
    }

    private void ResetPet()
    {
        _pet.Reset();
        EyesShift.X = 0;
        EyesShift.Y = 0;
        EyesScale.ScaleX = 1;
        Character.Weather = PetWeather.None;
    }

    /// <summary>
    /// Driven from the gaze tick, only while the folded pill is on screen: the pet rests at home,
    /// strolls across now and then, dances to the music and shivers in the frost. The character is
    /// click-through, so the stroll never blocks a click on the pill.
    /// </summary>
    private void UpdatePetWalk(double dt, bool playing, double beat)
    {
        if (!_settings.PetWalk || _settings.StaticIsland || _settings.Character == "none"
            || _mode != Mode.Compact || _hidden || _fullscreenHidden)
        {
            if (EyesShift.X != 0 || EyesShift.Y != 0) ResetPet();
            return;
        }
        var weather = _lastWeather is { } w ? PetWalk.WeatherOf(w.Code, w.Temp) : PetWeather.None;
        Character.Weather = weather;
        _pet.Step(dt, playing, beat, weather);
        // how far it may walk: across the pill, stopping before the weather/eq on the right
        double span = Math.Max(0, CompactView.Bounds.Width - 120);
        EyesShift.X = _pet.Position * span + _pet.Tremble;
        EyesShift.Y = _pet.Bob;
        EyesScale.ScaleX = _pet.Direction;
    }
}
