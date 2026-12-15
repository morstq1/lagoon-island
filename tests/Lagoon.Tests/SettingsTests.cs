using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

[Collection("settings file")]
public class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lagoon-settings-" + Guid.NewGuid().ToString("N"));
    private readonly string _was = Settings.FilePath, _logWas = Log.FilePath;

    public SettingsTests()
    {
        Directory.CreateDirectory(_dir);
        Settings.FilePath = Path.Combine(_dir, "settings.json");
        Log.FilePath = Path.Combine(_dir, "log.txt");   // never the user's own log
    }

    public void Dispose()
    {
        Settings.FilePath = _was;
        Log.FilePath = _logWas;
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void SaveGoesThroughATempFileAndLeavesNoneBehind()
    {
        var s = new Settings { City = "Одесса" };
        s.Save();
        Assert.True(File.Exists(Settings.FilePath));
        Assert.False(File.Exists(Settings.FilePath + ".tmp"));
        Assert.Equal("Одесса", Settings.Load().City);
    }

    [Fact]
    public void ALeftoverTempFileDoesNotStopTheNextSave()
    {
        File.WriteAllText(Settings.FilePath + ".tmp", "{ half written");
        new Settings { City = "Kyiv" }.Save();
        Assert.Equal("Kyiv", Settings.Load().City);
        Assert.False(File.Exists(Settings.FilePath + ".tmp"));
    }

    [Fact]
    public void SaveSoonWritesTheLastValueOnceTheSliderStops()
    {
        var s = new Settings();
        for (int i = 80; i <= 120; i += 5) { s.IslandScale = i; s.SaveSoon(); }
        Assert.False(File.Exists(Settings.FilePath));
        // A SaveSoon timer left pending by an earlier test can land in this
        // directory first with its own values; wait for this test's value.
        var scale = 0;
        for (int t = 0; t < 60 && scale != 120; t++)
        {
            Thread.Sleep(50);
            if (File.Exists(Settings.FilePath)) scale = Settings.Load().IslandScale;
        }
        Assert.Equal(120, scale);
    }

    [Fact]
    public void FlushWritesAPendingSaveAtOnce()
    {
        var s = new Settings { IslandScale = 110 };
        s.SaveSoon();
        s.Flush();
        Assert.Equal(110, Settings.Load().IslandScale);
    }

    [Fact]
    public void SafeModeKeepsTheUsersOwnValuesInTheFile()
    {
        var s = new Settings { Karaoke = true, Roundness = 40 };
        s.EnterSafeMode();
        Assert.False(s.Karaoke);
        s.City = "Lviv";   // changed during the safe run: kept
        s.Save();
        var back = Settings.Load();
        Assert.True(back.Karaoke);
        Assert.Equal(40, back.Roundness);
        Assert.Equal("Lviv", back.City);
    }

    [Fact]
    public void APlainGeminiKeyIsEncryptedOnLoad()
    {
        const string key = "AIzaPlainTextKey1234567890";
        File.WriteAllText(Settings.FilePath, $$"""{ "City": "Rivne", "GeminiVoiceApiKey": "{{key}}" }""");
        var s = Settings.Load();
        Assert.Equal(key, s.GeminiVoiceApiKey);
        var file = File.ReadAllText(Settings.FilePath);
        Assert.DoesNotContain(key, file);
        Assert.DoesNotContain("\"GeminiVoiceApiKey\"", file);
        Assert.Contains("GeminiVoiceApiKeySealed", file);
        Assert.Equal("Rivne", Settings.Load().City);
        Assert.Equal(key, Settings.Load().GeminiVoiceApiKey);
    }

    [Fact]
    public void TheKeyNeverReachesTheLog()
    {
        const string key = "AIzaLogSecret9876543210";
        var s = new Settings { GeminiVoiceApiKey = key };
        Assert.NotEqual("", s.GeminiVoiceApiKeySealed);
        Assert.DoesNotContain(key, s.GeminiVoiceApiKeySealed);
        Log.Write("test: a message with " + key + " inside");
        var text = File.ReadAllText(Log.FilePath);
        Assert.Contains("<key>", text);
        Assert.DoesNotContain(key, text);
    }

    [Fact]
    public void AnOldSettingsFileGetsTheDefaultHotkeysAndNoCommands()
    {
        // a file from before customisable hotkeys / own commands: the old choices stay, the rest defaults
        File.WriteAllText(Settings.FilePath, """{ "City": "Kyiv", "OpenHotkey": "Alt+Q", "CommandHotkey": "" }""");
        var s = Settings.Load();
        Assert.Equal("Alt+Q", s.OpenHotkey);
        Assert.Equal("", s.CommandHotkey);
        Assert.Equal("Ctrl+Alt+I", s.HideHotkey);
        Assert.Equal("Ctrl+Alt+S", s.ScreenshotHotkey);
        Assert.Equal("Ctrl+Alt+R", s.RecordHotkey);
        Assert.Equal("Ctrl+Alt+T", s.ThemeHotkey);
        Assert.Empty(s.CustomCommands);
    }

    [Fact]
    public void HotkeysAndOwnCommandsSurviveASave()
    {
        var s = new Settings { HideHotkey = "Ctrl+Shift+H", CommandHotkey = "Ctrl+Alt+Space" };
        s.CustomCommands.Add(new CustomCommand { Name = "почта", Value = "example.com" });
        s.CustomCommands.Add(new CustomCommand { Name = "документы", Value = @"C:\Users\me\Documents" });
        s.Save();
        var back = Settings.Load();
        Assert.Equal("Ctrl+Shift+H", back.HideHotkey);
        Assert.Equal("Ctrl+Alt+Space", back.CommandHotkey);
        Assert.Equal(2, back.CustomCommands.Count);
        Assert.Equal("почта", back.CustomCommands[0].Name);
        Assert.Equal(@"C:\Users\me\Documents", back.CustomCommands[1].Value);
    }

    [Fact]
    public void StartTabDefaultsToHomeAndSurvivesSave()
    {
        Assert.Equal("TabHome", new Settings().StartTab);
        // an old settings file without the field, and a broken empty value
        File.WriteAllText(Settings.FilePath, """{ "City": "Москва" }""");
        Assert.Equal("TabHome", Settings.Load().StartTab);
        File.WriteAllText(Settings.FilePath, """{ "StartTab": "" }""");
        Assert.Equal("TabHome", Settings.Load().StartTab);
        // a chosen main page is kept
        new Settings { StartTab = "TabMusic" }.Save();
        Assert.Equal("TabMusic", Settings.Load().StartTab);
    }

    [Fact]
    public void AKeySealedElsewhereIsDroppedNotThrown()
    {
        File.WriteAllText(Settings.FilePath, """{ "GeminiVoiceApiKeySealed": "bm90IGEgcmVhbCBzZWFsZWQga2V5" }""");
        Assert.Equal("", Settings.Load().GeminiVoiceApiKey);
    }
}
