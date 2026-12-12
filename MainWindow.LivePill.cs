using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Lagoon.Services;
using Microsoft.Win32;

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
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.Desktop) Dispatcher.BeginInvoke(RefreshWallpaperPill);
        };
        try
        {
            // slide shows / Spotlight swap this file without a settings change
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Themes");
            if (Directory.Exists(dir))
            {
                _wallpaperWatch = new FileSystemWatcher(dir, "TranscodedWallpaper")
                { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size };
                _wallpaperWatch.Changed += (_, _) => Dispatcher.BeginInvoke(RefreshWallpaperPill);
                _wallpaperWatch.EnableRaisingEvents = true;
            }
        }
        catch (Exception e) { Log.Write("live pill watch: " + e.Message); }
        RefreshWallpaperPill();
    }

    /// <summary>The current wallpaper file: the registry path, else the transcoded copy Windows keeps.</summary>
    private static string? WallpaperPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            if (key?.GetValue("WallPaper") is string p && p.Length > 0 && File.Exists(p)) return p;
        }
        catch { /* registry unavailable: fall through to the transcoded copy */ }
        var t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(t) ? t : null;
    }

    /// <summary>Re-read the wallpaper if it changed (cached by path + write time + size), then re-tint.</summary>
    private void RefreshWallpaperPill()
    {
        if (!_settings.WallpaperPill) return;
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
            var img = new BitmapImage();
            img.BeginInit();
            img.StreamSource = new MemoryStream(bytes);
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            img.DecodePixelWidth = 48;
            img.EndInit();
            img.Freeze();
            _wallpaperDominant = ColorTools.Dominant(img);
            ApplyTheme();   // re-tints through ApplyWallpaperPill below, with the glide
        }
        catch (Exception e) { Log.Write("live pill: " + e.Message); }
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
        var manual = Theme.Parse(_settings.IslandColor) ?? Colors.Black;
        var tint = WallpaperPill.IslandTint(manual, dom, dark);
        // the island background as Theme.Apply composed it (light themes wash the colour out)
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
        double span = Math.Max(0, CompactView.ActualWidth - 120);
        EyesShift.X = _pet.Position * span + _pet.Tremble;
        EyesShift.Y = _pet.Bob;
        EyesScale.ScaleX = _pet.Direction;
    }
}
