using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Media;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>
/// The live pill, the strolling pet, holiday hats, summary prompt, converter routing, scrcpy asset
/// picking, autostart switch, duplicates, phone notifications, k-anonymity and the network fix.
/// </summary>
public class LivePillExtrasTests
{
    // ------------------------------------------------------------------ wallpaper colours

    [Fact]
    public void AccentKeepsHueAndContrastsWithTheIsland()
    {
        var blue = Color.FromRgb(0x1E, 0x5A, 0xC8);
        var accent = WallpaperPill.Accent(blue, dark: true, Colors.Black);
        Assert.True(WallpaperPill.Contrast(accent, Colors.Black) >= 3.0);
        var (h, _, _) = WallpaperPill.ToHsl(accent);
        Assert.InRange(h, 200, 235);   // still blue
        var light = WallpaperPill.Accent(blue, dark: false, Colors.White);
        Assert.True(WallpaperPill.Contrast(light, Colors.White) >= 3.0);
    }

    [Fact]
    public void GreyWallpaperGivesNeutralAccentAndLeavesThemeAlone()
    {
        var grey = Color.FromRgb(0x80, 0x80, 0x80);
        var accent = WallpaperPill.Accent(grey, dark: true, Colors.Black);
        Assert.Equal(accent.R, accent.G);
        Assert.Equal(accent.G, accent.B);
        Assert.Equal(Colors.Black, WallpaperPill.IslandTint(Colors.Black, grey, dark: true));
    }

    [Fact]
    public void IslandTintKeepsTextReadable()
    {
        var vivid = Color.FromRgb(0xFF, 0x2B, 0x78);
        var dark = WallpaperPill.IslandTint(Colors.Black, vivid, dark: true);
        Assert.True(WallpaperPill.Contrast(Colors.White, dark) >= 4.5);
        var light = WallpaperPill.IslandTint(Colors.White, vivid, dark: false);
        Assert.True(WallpaperPill.Contrast(Color.FromRgb(0x1C, 0x1C, 0x1E), light) >= 4.5);
    }

    [Fact]
    public void WallpaperCacheKeyChangesWithTheFile()
    {
        var at = new DateTime(2026, 12, 13, 1, 0, 0, DateTimeKind.Utc);
        Assert.Equal(WallpaperPill.CacheKey("a.jpg", at, 10), WallpaperPill.CacheKey("a.jpg", at, 10));
        Assert.NotEqual(WallpaperPill.CacheKey("a.jpg", at, 10), WallpaperPill.CacheKey("a.jpg", at.AddMinutes(1), 10));
        Assert.NotEqual(WallpaperPill.CacheKey("a.jpg", at, 10), WallpaperPill.CacheKey("b.jpg", at, 10));
    }

    // ------------------------------------------------------------------ the pet

    [Fact]
    public void PetRestsThenStrollsAndComesHome()
    {
        var pet = new PetWalk(new Random(7), firstRestSeconds: 1);
        pet.Step(0.5, music: false, beat: 0, PetWeather.None);
        Assert.Equal(PetState.Rest, pet.State);
        for (int i = 0; i < 40 && pet.State != PetState.Walk; i++) pet.Step(0.5, false, 0, PetWeather.None);
        Assert.Equal(PetState.Walk, pet.State);
        double max = 0;
        for (int i = 0; i < 200 && pet.State == PetState.Walk; i++)
        {
            pet.Step(0.25, false, 0, PetWeather.None);
            max = Math.Max(max, pet.Position);
            Assert.InRange(pet.Position, 0, 1);
        }
        Assert.True(max > 0.3);                 // it really went somewhere
        Assert.Equal(PetState.Rest, pet.State); // and came home
        Assert.Equal(0, pet.Position);
    }

    [Fact]
    public void PetDancesToMusicAndShiversInFrost()
    {
        var pet = new PetWalk(new Random(1), firstRestSeconds: 0);
        pet.Step(0.1, music: true, beat: 0.8, PetWeather.None);
        Assert.Equal(PetState.Dance, pet.State);
        pet.Step(0.1, music: false, beat: 0, PetWeather.Cold);
        Assert.Equal(PetState.Shiver, pet.State);
        Assert.NotEqual(0, pet.Tremble);
    }

    [Theory]
    [InlineData(61, 10, PetWeather.Rain)]
    [InlineData(95, 20, PetWeather.Rain)]
    [InlineData(73, -2, PetWeather.Snow)]
    [InlineData(0, -12, PetWeather.Cold)]
    [InlineData(0, 33, PetWeather.Heat)]
    [InlineData(1, 18, PetWeather.None)]
    public void PetWeatherFromForecast(int code, double temp, PetWeather want) =>
        Assert.Equal(want, PetWalk.WeatherOf(code, temp));

    // ------------------------------------------------------------------ holiday hats

    [Theory]
    [InlineData(2026, 12, 25, HatKind.Santa)]
    [InlineData(2027, 1, 10, HatKind.Santa)]
    [InlineData(2026, 10, 31, HatKind.Witch)]
    [InlineData(2026, 2, 14, HatKind.Heart)]
    [InlineData(2026, 3, 8, HatKind.Flower)]
    [InlineData(2026, 7, 15, HatKind.SunCap)]
    [InlineData(2026, 11, 20, HatKind.None)]
    public void HatByDate(int y, int m, int d, HatKind want) =>
        Assert.Equal(want, HolidayHat.For(new DateTime(y, m, d)));

    [Fact]
    public void OrthodoxEaster2026()
    {
        // Orthodox Easter 2026 is 12 April
        Assert.Equal(new DateTime(2026, 4, 12), HolidayHat.OrthodoxEaster(2026));
        Assert.Equal(HatKind.BunnyEars, HolidayHat.For(new DateTime(2026, 4, 12)));
    }

    // ------------------------------------------------------------------ summary / converter / mirror

    [Fact]
    public void SummaryNeedsConfiguredAi()
    {
        Assert.False(MainWindow.AiConfigured("", "k", "m"));
        Assert.False(MainWindow.AiConfigured("https://x", "", "m"));
        Assert.True(MainWindow.AiConfigured("https://x", "k", "m"));
        Assert.Contains("текст", MainWindow.SummaryPrompt("текст"));
    }

    [Theory]
    [InlineData("photo.webp", FileConvert.Kind.Image)]
    [InlineData("song.flac", FileConvert.Kind.Audio)]
    [InlineData("doc.pdf", FileConvert.Kind.Pdf)]
    [InlineData("setup.exe", FileConvert.Kind.Unknown)]
    public void ConverterRouting(string name, FileConvert.Kind want) =>
        Assert.Equal(want, FileConvert.KindOf(name));

    [Fact]
    public void ConverterTargetsAreHonest()
    {
        Assert.Equal(["png", "jpg", "bmp"], FileConvert.TargetsFor("a.webp"));   // no webp encoder in Windows
        Assert.Equal(["mp3", "wav", "ogg"], FileConvert.TargetsFor("a.mp3"));
        Assert.Equal(["txt"], FileConvert.TargetsFor("a.pdf"));                  // text, not page pictures
        Assert.Empty(FileConvert.TargetsFor("a.exe"));
    }

    [Fact]
    public void PdfTextExtractsFlateStream()
    {
        var content = "BT (Hello) Tj (World) Tj ET";
        using var ms = new MemoryStream();
        using (var zlib = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(Encoding.Latin1.GetBytes(content));
        var pdf = Encoding.Latin1.GetBytes("%PDF-1.4\nstream\n")
            .Concat(ms.ToArray()).Concat(Encoding.Latin1.GetBytes("\nendstream\n%%EOF")).ToArray();
        var text = FileConvert.PdfText(pdf);
        Assert.Contains("Hello", text);
        Assert.Contains("World", text);
    }

    [Fact]
    public void ScrcpyAssetAndHashPicking()
    {
        var json = "{\"assets\":[{\"name\":\"scrcpy-linux-x86_64-v3.0.tar.gz\",\"browser_download_url\":\"https://x/lin\"},"
                 + "{\"name\":\"scrcpy-win64-v3.0.zip\",\"browser_download_url\":\"https://x/win\"}]}";
        var asset = PhoneMirror.PickAsset(json);
        Assert.Equal("scrcpy-win64-v3.0.zip", asset!.Value.Name);
        var sums = new string('a', 64) + "  scrcpy-win64-v3.0.zip\n" + new string('b', 64) + "  other.zip";
        Assert.Equal(new string('a', 64), PhoneMirror.ExpectedHash(sums, "scrcpy-win64-v3.0.zip"));
        Assert.True(PhoneMirror.IsAddress("192.168.1.50"));
        Assert.True(PhoneMirror.IsAddress("192.168.1.50:5555"));
        Assert.False(PhoneMirror.IsAddress("phone.local"));
    }

    // ------------------------------------------------------------------ autostart / duplicates / notify / hibp / network

    [Fact]
    public void StartupApprovedBytes()
    {
        Assert.True(AutostartList.IsApproved(null));
        Assert.True(AutostartList.IsApproved(AutostartList.ApprovedValue(true)));
        Assert.False(AutostartList.IsApproved(AutostartList.ApprovedValue(false)));
    }

    [Fact]
    public void DuplicatesGroupByContentNotJustSize()
    {
        var files = new[] { ("a.bin", 100L), ("b.bin", 100L), ("c.bin", 100L), ("d.bin", 50L) };
        var hashes = new Dictionary<string, string>
            { ["a.bin"] = "X", ["b.bin"] = "X", ["c.bin"] = "Y", ["d.bin"] = "X" };
        var groups = Duplicates.GroupByHash(files, p => hashes[p]);
        Assert.Single(groups);
        Assert.Equal(100, groups[0].Saving);
        Assert.Equal(2, groups[0].Files.Count);
    }

    [Fact]
    public void PhoneNotifyParsing()
    {
        Assert.Equal(PhoneSync.Kind.Notify, PhoneSync.Classify("lagoon-notify.txt"));
        var (title, body) = PhoneSync.ParseNotify("Telegram: Анна\nПривет!\nКак дела?");
        Assert.Equal("Telegram: Анна", title);
        Assert.Contains("Привет!", body);
        Assert.Equal(("Один заголовок", ""), PhoneSync.ParseNotify("Один заголовок"));
    }

    [Fact]
    public void KAnonymitySplitAndCount()
    {
        // SHA-1("password") = 5BAA61E4C9B93F3F0682250B6CF8331B7EE68FD8
        var (prefix, suffix) = PwnedPasswords.Split("password");
        Assert.Equal("5BAA6", prefix);
        Assert.Equal(35, suffix.Length);
        var response = "0018A45C4D1DEF81644B54AB7F969B88D65:1\n" + suffix + ":12345\n";
        Assert.Equal(12345, PwnedPasswords.CountIn(response, suffix));
        Assert.Equal(0, PwnedPasswords.CountIn(response, new string('F', 35)));
    }

    [Fact]
    public void GameModeDecision()
    {
        Assert.False(MainWindow.GameModeWanted(switchOn: false, fullscreenFront: true, manual: false));
        Assert.True(MainWindow.GameModeWanted(switchOn: true, fullscreenFront: true, manual: false));
        Assert.False(MainWindow.GameModeWanted(switchOn: true, fullscreenFront: false, manual: false));
        Assert.True(MainWindow.GameModeWanted(switchOn: false, fullscreenFront: false, manual: true));
    }

    [Fact]
    public void NetworkFixStepsAndResult()
    {
        Assert.Equal(3, NetworkFix.Steps.Length);
        Assert.False(NetworkFix.Steps[0].NeedsAdmin);          // flushdns needs no admin
        Assert.True(NetworkFix.Steps[1].NeedsAdmin);           // winsock does
        Assert.True(NetworkFix.Succeeded("Successfully flushed", 0));
        Assert.False(NetworkFix.Succeeded("failed", 0));
        Assert.False(NetworkFix.Succeeded("ok", 1));
    }
}

public class SmartHomeWifiTests
{
    [Fact]
    public void WifiQrPayloadEscapes()
    {
        Assert.Equal("WIFI:T:WPA;S:Home;P:secret;;", WifiQr.Payload("Home", "secret", "WPA"));
        Assert.Equal("WIFI:T:WPA;S:my\\;net;P:p\\:a\\,s;;", WifiQr.Payload("my;net", "p:a,s", "WPA"));
        Assert.Equal("WIFI:T:nopass;S:Cafe;;", WifiQr.Payload("Cafe", "", "WPA"));
        Assert.Equal("WIFI:T:WEP;S:Old;P:abc;;", WifiQr.Payload("Old", "abc", "WEP"));
    }

    [Fact]
    public void YandexInfoParsesRoomsDevicesScenarios()
    {
        const string json = """
        {"status":"ok","rooms":[{"id":"r1","name":"Гостиная"}],
         "scenarios":[{"id":"s1","name":"Кино","is_active":true}],
         "devices":[
          {"id":"d1","name":"Лампа","type":"devices.types.light","room":"r1",
           "capabilities":[
            {"type":"devices.capabilities.on_off","state":{"instance":"on","value":true}},
            {"type":"devices.capabilities.range","parameters":{"instance":"brightness","range":{"min":1,"max":100,"precision":1}},"state":{"instance":"brightness","value":70}},
            {"type":"devices.capabilities.color_setting","parameters":{"color_model":"rgb","temperature_k":{"min":2700,"max":6500}},"state":{"instance":"rgb","value":16711680}}],
           "properties":[]},
          {"id":"d2","name":"Датчик","type":"devices.types.sensor","state":{"status":"offline"},
           "capabilities":[],
           "properties":[{"type":"devices.properties.float","parameters":{"instance":"temperature","unit":"unit.temperature.celsius"},"state":{"instance":"temperature","value":21.5}}]}]}
        """;
        var home = YandexHome.ParseInfo(json);
        Assert.Single(home.Rooms);
        Assert.Equal("Кино", home.Scenarios[0].Name);
        var lamp = home.Devices[0];
        Assert.True(lamp.On);
        Assert.Equal("r1", lamp.RoomId);
        Assert.Equal(100, lamp.Cap("devices.capabilities.range", "brightness")!.Max);
        Assert.Equal(6500, lamp.Cap("devices.capabilities.color_setting")!.TempMax);
        Assert.False(home.Devices[1].Online);
        Assert.Contains("21.5°C", home.Devices[1].Properties[0].Text);
    }

    [Fact]
    public void YandexActionBodies()
    {
        Assert.Contains("\"instance\":\"on\",\"value\":true", YandexHome.OnOffBody("d1", true));
        Assert.Contains("\"instance\":\"brightness\",\"value\":50", YandexHome.RangeBody("d1", "brightness", 50));
        Assert.Contains("\"instance\":\"rgb\",\"value\":16711680", YandexHome.ColorRgbBody("d1", 0xFF0000));
        Assert.Contains("\"instance\":\"temperature_k\",\"value\":4000", YandexHome.ColorTempBody("d1", 4000));
        Assert.Contains("\"value\":\"heat\"", YandexHome.ModeBody("d1", "thermostat", "heat"));
    }

    [Fact]
    public void YandexTokenFromRedirect()
    {
        Assert.Equal("y0_token", YandexHome.TokenFromRedirect(
            "https://oauth.yandex.ru/verification_code#access_token=y0_token&token_type=bearer&expires_in=31536000"));
        Assert.Null(YandexHome.TokenFromRedirect("https://oauth.yandex.ru/authorize?client_id=x"));
        Assert.Null(YandexHome.TokenFromRedirect("https://oauth.yandex.ru/verification_code"));
        Assert.True(YandexHome.IsVerificationCodeUrl("https://oauth.yandex.ru/verification_code#access_token=x"));
        Assert.False(YandexHome.IsVerificationCodeUrl("https://passport.yandex.ru/auth"));
        Assert.False(YandexHome.IsVerificationCodeUrl("https://evil.example/verification_code"));
    }

    [Fact]
    public void YandexTokenFromVerificationPageText()
    {
        Assert.Equal("y0__abcDEF1234567890", YandexHome.TokenFromPageText(
            "Токен для приложения:\ny0__abcDEF1234567890\nСкопируйте его"));
        Assert.Equal("y0__abcDEF1234567890", YandexHome.TokenFromPageText(
            "access_token=y0__abcDEF1234567890&expires_in=31536000"));
        Assert.Null(YandexHome.TokenFromPageText("Введите логин и пароль"));
        Assert.Null(YandexHome.TokenFromPageText(""));
    }
}

public class Extras3Tests
{
    [Fact]
    public void LockCodeHashVerifyAndRecovery()
    {
        string stored = LockCode.Hash("1234");
        Assert.DoesNotContain("1234", stored);
        Assert.True(LockCode.Verify("1234", stored));
        Assert.False(LockCode.Verify("9999", stored));
        Assert.False(LockCode.Verify("1234", "garbage"));
        Assert.StartsWith("LAGOON-", LockCode.NewRecoveryCode());
        Assert.Equal(TimeSpan.Zero, LockCode.PauseAfter(2));
        Assert.True(LockCode.PauseAfter(6) > LockCode.PauseAfter(3));
    }

    [Fact]
    public void BackupDueLogic()
    {
        var now = new DateTime(2026, 12, 13);
        Assert.True(BackupReminder.IsDue(null, 7, now));
        Assert.True(BackupReminder.IsDue(now.AddDays(-7), 7, now));
        Assert.False(BackupReminder.IsDue(now.AddDays(-2), 7, now));
        Assert.Equal(5, BackupReminder.DaysSince(now.AddDays(-5), now));
    }

    [Fact]
    public void ReadingStripsAroundWindow()
    {
        var screen = new System.Windows.Rect(0, 0, 1920, 1080);
        var active = new System.Windows.Rect(400, 200, 800, 600);
        var strips = ReadingMode.Strips(screen, active);
        Assert.Equal(200, strips[0].Height);          // above
        Assert.Equal(280, strips[1].Height);          // below
        Assert.Equal(400, strips[2].Width);           // left
        Assert.Equal(720, strips[3].Width);           // right
        var full = ReadingMode.Strips(screen, screen);
        Assert.All(full, r => Assert.True(r.Width == 0 || r.Height == 0));
    }

    [Fact]
    public void NetshParsing()
    {
        const string list = """
            Profiles on interface Wi-Fi:
                Group policy profiles (read only)
                ---------------------------------
                <None>
                User profiles
                -------------
                All User Profile     : HomeNet
                All User Profile     : Cafe WiFi
            """;
        Assert.Equal(["HomeNet", "Cafe WiFi"], WifiProfiles.ParseProfileList(list));
        const string profile = """
                Authentication         : WPA2-Personal
                Cipher                 : CCMP
                Security key           : Present
                Key Content            : secret123
            """;
        Assert.Equal("secret123", WifiProfiles.ParseKey(profile));
        Assert.Equal("WPA", WifiProfiles.ParseSecurity(profile));
        Assert.Null(WifiProfiles.ParseKey("    Security key : Absent"));
    }
}
