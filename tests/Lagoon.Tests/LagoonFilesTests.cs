using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>
/// The shared @LagoonFiles_bot relay client: identity, addresses, request shapes
/// and answer parsing, all against fixtures from the server protocol — no network.
/// </summary>
public class LagoonFilesTests
{
    [Fact]
    public void GeneratedIdentityFitsTheProtocol()
    {
        var id = LagoonFiles.GenerateComputerId();
        var secret = LagoonFiles.GenerateSecret();
        Assert.True(LagoonFiles.IsValidComputerId(id));
        Assert.True(LagoonFiles.IsValidSecret(secret));
        Assert.Equal(43, secret.Length);                       // 32 bytes, base64url, no padding
        Assert.All(secret, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '_' or '-'));
        Assert.NotEqual(id, LagoonFiles.GenerateComputerId());
        Assert.NotEqual(secret, LagoonFiles.GenerateSecret());
    }

    [Theory]
    [InlineData("0123456789abcdef", true)]
    [InlineData("a_B-c0123456789ABCDEF", true)]
    [InlineData("short", false)]
    [InlineData("has spaces in it......", false)]
    [InlineData("dots.are.not.allowed..", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ComputerIdShapeIsChecked(string? id, bool valid) =>
        Assert.Equal(valid, LagoonFiles.IsValidComputerId(id));

    [Theory]
    [InlineData("https://abc-def.trycloudflare.com", "https://abc-def.trycloudflare.com")]
    [InlineData("https://abc-def.trycloudflare.com/", "https://abc-def.trycloudflare.com")]
    [InlineData("abc-def.trycloudflare.com", "https://abc-def.trycloudflare.com")]
    [InlineData("  \"https://abc-def.trycloudflare.com\"  ", "https://abc-def.trycloudflare.com")]
    [InlineData("http://127.0.0.1:8791", "http://127.0.0.1:8791")]
    [InlineData("http://192.168.1.5:8791", "")]
    [InlineData("http://relay.example.com", "")]
    [InlineData("https://user:password@relay.example.com", "")]
    [InlineData("", "")]
    [InlineData("not an address", "")]
    [InlineData("ftp://example.com", "")]
    [InlineData(null, "")]
    public void ServerUrlsAreCleanedUp(string? given, string expected) =>
        Assert.Equal(expected, LagoonFiles.NormalizeServerUrl(given));

    [Fact]
    public void CandidatesAreRememberedFirstThenTheDefault()
    {
        var urls = LagoonFiles.CandidateUrls(
            ["https://new.trycloudflare.com/", "https://old.trycloudflare.com", "https://new.trycloudflare.com"],
            fallback: "https://baked.trycloudflare.com");
        Assert.Equal(
            ["https://new.trycloudflare.com", "https://old.trycloudflare.com", "https://baked.trycloudflare.com"],
            urls);
    }

    [Fact]
    public void NoConfiguredServerDoesNotUseRetiredPublicTunnel()
    {
        Assert.Empty(LagoonFiles.CandidateUrls([]));
        Assert.Empty(LagoonFiles.CandidateUrls([
            "https://performs-relax-assign-constitute.trycloudflare.com",
            "https://cio-refine-sentence-discovered.trycloudflare.com"]));
        Assert.Equal(["https://relay.example.com"], LagoonFiles.CandidateUrls([
            "https://performs-relax-assign-constitute.trycloudflare.com",
            "https://relay.example.com"]));
    }

    [Fact]
    public void RememberingKeepsThreeNewestWithoutDuplicates()
    {
        var remembered = LagoonFiles.RememberServerUrl(
            ["https://b.trycloudflare.com", "https://a.trycloudflare.com", "https://z.trycloudflare.com"],
            "https://a.trycloudflare.com/");
        Assert.Equal(
            ["https://a.trycloudflare.com", "https://b.trycloudflare.com", "https://z.trycloudflare.com"],
            remembered);
        var capped = LagoonFiles.RememberServerUrl(remembered, "https://c.trycloudflare.com");
        Assert.Equal(3, capped.Count);
        Assert.Equal("https://c.trycloudflare.com", capped[0]);
    }

    [Theory]
    [InlineData("отчёт.pdf", "%D0%BE%D1%82%D1%87%D1%91%D1%82.pdf")]
    [InlineData("my file (1).txt", "my%20file%20%281%29.txt")]
    [InlineData("a/b+c.txt", "a%2Fb%2Bc.txt")]
    public void FileNamesArePercentEncodedUtf8(string name, string expected) =>
        Assert.Equal(expected, LagoonFiles.PercentEncode(name));

    [Fact]
    public void PairStartBodyCarriesIdentityAndName()
    {
        var body = JsonNode.Parse(LagoonFiles.PairStartJson("computer-1234567890", "s3cret", "Мой ПК"))!;
        Assert.Equal("computer-1234567890", body["computer_id"]!.GetValue<string>());
        Assert.Equal("s3cret", body["secret"]!.GetValue<string>());
        Assert.Equal("Мой ПК", body["computer_name"]!.GetValue<string>());

        var unnamed = JsonNode.Parse(LagoonFiles.PairStartJson("computer-1234567890", "s3cret", "  "))!;
        Assert.Null(unnamed["computer_name"]);
    }

    [Fact]
    public void RequestsCarryAuthHeadersOnlyWhenAsked()
    {
        var client = new LagoonFiles.Client("computer-1234567890", "s3cret",
            () => ["https://x.trycloudflare.com"]);

        using var authed = client.BuildRequest(HttpMethod.Get,
            "https://x.trycloudflare.com/", "/api/v1/pair/status", auth: true);
        Assert.Equal("https://x.trycloudflare.com/api/v1/pair/status", authed.RequestUri!.ToString());
        Assert.Equal("computer-1234567890", authed.Headers.GetValues("X-Computer-Id").Single());
        Assert.Equal("Bearer", authed.Headers.Authorization!.Scheme);
        Assert.Equal("s3cret", authed.Headers.Authorization.Parameter);

        using var open = client.BuildRequest(HttpMethod.Post,
            "https://x.trycloudflare.com", "/api/v1/pair/start", auth: false);
        Assert.False(open.Headers.Contains("X-Computer-Id"));
        Assert.Null(open.Headers.Authorization);
    }

    [Fact]
    public void InfoAnswerGivesBotAndLimits()
    {
        var info = LagoonFiles.ParseInfo("""
            {"ok":true,"service":"lagoon-files","version":"1.0.0",
             "bot_username":"LagoonFiles_bot","server_url":"https://abc.trycloudflare.com",
             "limits":{"max_upload_bytes":52428800,"max_download_bytes":20971520,
                       "pair_code_ttl_seconds":600,"queue_ttl_seconds":86400,
                       "max_long_poll_seconds":25}}
            """);
        Assert.Equal("LagoonFiles_bot", info.BotUsername);
        Assert.Equal(50L * 1024 * 1024, info.MaxUploadBytes);
        Assert.Equal(20L * 1024 * 1024, info.MaxDownloadBytes);
        Assert.Equal("https://abc.trycloudflare.com", info.ServerUrl);
    }

    [Fact]
    public void PairAnswersAreRead()
    {
        var start = LagoonFiles.ParsePairStart("""
            {"ok":true,"code":"K7X2M9PQ","expires_in":600,
             "bot_url":"https://t.me/LagoonFiles_bot?start=K7X2M9PQ",
             "server_url":"https://abc.trycloudflare.com"}
            """);
        Assert.Equal("K7X2M9PQ", start.Code);
        Assert.Equal(600, start.ExpiresInSeconds);
        Assert.Equal("https://t.me/LagoonFiles_bot?start=K7X2M9PQ", start.BotUrl);

        var paired = LagoonFiles.ParsePairStatus(
            """{"ok":true,"paired":true,"tg_name":"alice","paired_at":1730000000.0,"server_url":"https://abc.trycloudflare.com"}""");
        Assert.True(paired.Paired);
        Assert.Equal("alice", paired.TgName);

        var unpaired = LagoonFiles.ParsePairStatus(
            """{"ok":true,"paired":false,"tg_name":null,"paired_at":null,"server_url":"https://abc.trycloudflare.com"}""");
        Assert.False(unpaired.Paired);
        Assert.Null(unpaired.TgName);
    }

    [Fact]
    public void QueueAnswerListsFiles()
    {
        var items = LagoonFiles.ParseQueue("""
            {"ok":true,"items":[
              {"id":"d7ad1abd291c451ca9570215aa7ee483","filename":"отчёт.pdf",
               "size":12345,"caption":"смотри","created_at":1730000000.0,
               "expires_at":1730086400.0},
              {"id":"","filename":"broken","size":1}
            ],"server_url":"https://abc.trycloudflare.com"}
            """);
        var item = Assert.Single(items);                       // the id-less row is dropped
        Assert.Equal("отчёт.pdf", item.FileName);
        Assert.Equal(12345, item.Size);
        Assert.Equal("смотри", item.Caption);

        Assert.Empty(LagoonFiles.ParseQueue("""{"ok":true,"items":[],"server_url":"https://abc.trycloudflare.com"}"""));
    }

    [Theory]
    [InlineData("""{"ok":false,"error":"not_paired","message":"not paired"}""", 409, "not_paired")]
    [InlineData("""{"ok":false,"error":"file_too_large","message":"too large"}""", 413, "file_too_large")]
    [InlineData("""{"ok":false,"error":"unauthorized","message":"no"}""", 401, "unauthorized")]
    [InlineData("""{"ok":false,"error":"rate_limited","message":"slow down"}""", 429, "rate_limited")]
    [InlineData("not json at all", 429, "rate_limited")]   // status alone still names the error
    [InlineData("", 500, "http_500")]
    public void ErrorAnswersBecomeReadableExceptions(string json, int status, string code)
    {
        var ex = Assert.Throws<LagoonFiles.LagoonFilesException>(
            () => LagoonFiles.ParsePairStatus(json, status));
        Assert.Equal(code, ex.Code);
        Assert.NotEmpty(ex.Message);
    }

    [Fact]
    public void TelegramRefusalKeepsItsOwnWords()
    {
        var ex = Assert.Throws<LagoonFiles.LagoonFilesException>(() => LagoonFiles.ParseQueue(
            """{"ok":false,"error":"telegram_error","message":"Bad Request: file is too big"}""", 502));
        Assert.Equal("telegram_error", ex.Code);
        Assert.Equal("Bad Request: file is too big", ex.Message);
    }

    [Fact]
    public void ServerUrlIsLiftedFromAnyAnswer()
    {
        Assert.Equal("https://abc.trycloudflare.com", LagoonFiles.ServerUrlOf(
            """{"ok":false,"error":"not_paired","server_url":"https://abc.trycloudflare.com/"}"""));
        Assert.Equal("", LagoonFiles.ServerUrlOf("""{"ok":true}"""));
        Assert.Equal("", LagoonFiles.ServerUrlOf("not json"));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(50L * 1024 * 1024, true)]
    [InlineData(50L * 1024 * 1024 + 1, true)]       // big: by link
    [InlineData(500L * 1024 * 1024, true)]
    [InlineData(500L * 1024 * 1024 + 1, false)]
    [InlineData(-1, false)]
    public void SendLimitIsFiveHundredMegabytes(long size, bool can) =>
        Assert.Equal(can, LagoonFiles.CanSend(size));

    [Theory]
    [InlineData(50L * 1024 * 1024, false)]           // still a document
    [InlineData(50L * 1024 * 1024 + 1, true)]        // link instead
    [InlineData(500L * 1024 * 1024, true)]
    [InlineData(500L * 1024 * 1024 + 1, false)]      // does not go at all
    public void BigFilesGoByLink(long size, bool big) =>
        Assert.Equal(big, LagoonFiles.IsBig(size));

    [Fact]
    public void BackoffGrowsAndCaps()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), LagoonFiles.Backoff(1));
        Assert.Equal(TimeSpan.FromSeconds(5), LagoonFiles.Backoff(2));
        Assert.Equal(TimeSpan.FromSeconds(15), LagoonFiles.Backoff(3));
        Assert.Equal(TimeSpan.FromSeconds(30), LagoonFiles.Backoff(4));
        Assert.Equal(TimeSpan.FromSeconds(30), LagoonFiles.Backoff(100));
    }

    [Fact]
    public void IdentityIsGeneratedOnceAndKept()
    {
        var s = new Settings();
        Assert.True(s.EnsureLagoonFilesIdentity());
        var id = s.LagoonFilesComputerId;
        Assert.True(LagoonFiles.IsValidComputerId(id));
        Assert.True(LagoonFiles.IsValidSecret(s.LagoonFilesSecret));
        Assert.NotEqual("", s.LagoonFilesSecretSealed);        // sealed for the file, never plain
        Assert.DoesNotContain(s.LagoonFilesSecret, s.LagoonFilesSecretSealed);
        Assert.False(s.EnsureLagoonFilesIdentity());           // second time: nothing changes
        Assert.Equal(id, s.LagoonFilesComputerId);
    }

    [Fact]
    public void AnIdWithoutItsSecretIsReplacedWhole()
    {
        // settings copied from another PC: the id survived, the DPAPI secret did not
        var s = new Settings { LagoonFilesComputerId = "0123456789abcdef", LagoonFilesPaired = true };
        Assert.True(s.EnsureLagoonFilesIdentity());
        Assert.NotEqual("0123456789abcdef", s.LagoonFilesComputerId);
        Assert.False(s.LagoonFilesPaired);
    }
}

[Collection("settings file")]
public class LagoonFilesSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lagoon-lf-" + Guid.NewGuid().ToString("N"));
    private readonly string _was = Settings.FilePath, _logWas = Log.FilePath;

    public LagoonFilesSettingsTests()
    {
        Directory.CreateDirectory(_dir);
        Settings.FilePath = Path.Combine(_dir, "settings.json");
        Log.FilePath = Path.Combine(_dir, "log.txt");
    }

    public void Dispose()
    {
        Settings.FilePath = _was;
        Log.FilePath = _logWas;
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void OldOwnBotSettingsStillLoadAndTheTokenIsForgotten()
    {
        File.WriteAllText(Settings.FilePath, """
            { "City": "Kyiv", "PhoneFilesEnabled": true,
              "TelegramBotTokenSealed": "bm90IGEgcmVhbCBzZWFsZWQga2V5",
              "TelegramChatId": 111, "TelegramChatName": "Морст", "TelegramUpdateOffset": 42 }
            """);
        var s = Settings.Load();
        Assert.Equal("Kyiv", s.City);
        Assert.True(s.PhoneFilesEnabled);
        s.Save();
        var written = File.ReadAllText(Settings.FilePath);
        Assert.DoesNotContain("TelegramBotTokenSealed", written);
        Assert.DoesNotContain("TelegramChatId", written);
    }
}
