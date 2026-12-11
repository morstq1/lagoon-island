using System.IO;
using System.Net;
using System.Net.Http;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>"Files to the phone": the Wi-Fi page server and the Telegram bot reader.</summary>
public class PhoneFilesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lagoon-phone-" + Guid.NewGuid().ToString("N"));
    private readonly string _recv;
    private readonly PhoneFileServer _server;
    private readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(30) };

    public PhoneFilesTests()
    {
        _recv = Path.Combine(_dir, "recv");
        Directory.CreateDirectory(_recv);
        _server = new PhoneFileServer(_recv);
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        _http.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Url(string pathAndQuery) => $"http://127.0.0.1:{_server.Port}{pathAndQuery}";
    private string WithToken(string path) => Url($"{path}{(path.Contains('?') ? '&' : '?')}t={_server.Token}");

    [Fact]
    public async Task PageNeedsTheToken()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await _http.GetAsync(Url("/"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _http.GetAsync(Url("/?t=wrong"))).StatusCode);
        var ok = await _http.GetAsync(WithToken("/"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("multipart/form-data", await ok.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DownloadGivesTheSameBytes()
    {
        var bytes = Enumerable.Range(0, 200_000).Select(i => (byte)(i % 251)).ToArray();
        var path = Path.Combine(_dir, "hello.bin");
        await File.WriteAllBytesAsync(path, bytes);
        _server.Share([path]);
        var id = _server.SharedFiles.Single().Id;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await _http.GetAsync(Url($"/f/{id}"))).StatusCode);
        Assert.Equal(bytes, await _http.GetByteArrayAsync(WithToken($"/f/{id}")));
        Assert.Equal(HttpStatusCode.NotFound,
            (await _http.GetAsync(WithToken("/f/999"))).StatusCode);
    }

    [Fact]
    public async Task UploadSavesTheSameBytes()
    {
        var bytes = new byte[300_000];
        Random.Shared.NextBytes(bytes);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "files", "photo test.bin");
        form.Add(new StringContent("привет"), "files", "note.txt");

        var response = await _http.PostAsync(WithToken("/upload"), form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);   // the redirect lands back on the page
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(_recv, "photo test.bin")));
        Assert.Equal("привет", await File.ReadAllTextAsync(Path.Combine(_recv, "note.txt")));
    }

    [Fact]
    public async Task UploadWithoutTokenIsRefused()
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("x"), "files", "x.txt");
        var response = await _http.PostAsync(Url("/upload"), form);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(Directory.EnumerateFiles(_recv));
    }

    [Fact]
    public async Task TraversalInTheNameStaysInTheFolder()
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("evil"), "files", "../../evil.txt");
        await _http.PostAsync(WithToken("/upload"), form);
        Assert.True(File.Exists(Path.Combine(_recv, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(_dir, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "evil.txt")));
    }

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData(@"C:\Windows\system32\evil.dll", "evil.dll")]
    [InlineData("..\\..\\evil.txt", "evil.txt")]
    [InlineData("CON.txt", "_CON.txt")]
    [InlineData("...", "file")]
    [InlineData("", "file")]
    [InlineData("фото (1).jpg", "фото (1).jpg")]
    public void NamesAreSanitized(string given, string expected) =>
        Assert.Equal(expected, PhoneFileServer.SanitizeFileName(given));

    [Fact]
    public void SameNameTwiceGetsANumber()
    {
        File.WriteAllText(Path.Combine(_recv, "a.txt"), "1");
        Assert.Equal(Path.Combine(_recv, "a (2).txt"), PhoneFileServer.UniquePath(_recv, "a.txt"));
    }

    [Fact]
    public void TokenComparisonIsExact()
    {
        Assert.True(PhoneFileServer.TokenOk("abc", "abc"));
        Assert.False(PhoneFileServer.TokenOk("abd", "abc"));
        Assert.False(PhoneFileServer.TokenOk("", "abc"));
        Assert.False(PhoneFileServer.TokenOk(null, "abc"));
        Assert.False(PhoneFileServer.TokenOk("abc", ""));
    }
}

public class TelegramFilesTests
{
    private const string Updates = """
        {"ok":true,"result":[
          {"update_id":10,"message":{"message_id":1,"chat":{"id":111,"type":"private","first_name":"Морст","username":"morstq"},"text":"/start"}},
          {"update_id":11,"message":{"message_id":2,"chat":{"id":111,"type":"private","first_name":"Морст"},
            "document":{"file_id":"doc1","file_name":"отчёт.pdf","file_size":12345}}},
          {"update_id":12,"message":{"message_id":3,"chat":{"id":222,"type":"private","first_name":"Чужой"},
            "document":{"file_id":"doc2","file_name":"evil.exe","file_size":1}}},
          {"update_id":13,"message":{"message_id":4,"chat":{"id":111,"type":"private","first_name":"Морст"},
            "photo":[{"file_id":"small","width":90,"height":90,"file_size":100},
                     {"file_id":"big","width":1280,"height":960,"file_size":200000}]}},
          {"update_id":14,"message":{"message_id":5,"chat":{"id":-100,"type":"supergroup","title":"Группа"},
            "document":{"file_id":"doc3","file_name":"group.txt","file_size":1}}},
          {"update_id":15,"message":{"message_id":6,"chat":{"id":111,"type":"private","first_name":"Морст"},"text":"привет"}}
        ]}
        """;

    [Fact]
    public void ParsesStartDocumentAndBiggestPhoto()
    {
        var updates = TelegramFiles.ParseUpdates(Updates);
        Assert.Equal(4, updates.Count);                       // group and plain text are dropped
        Assert.True(updates[0].IsStart);
        Assert.Equal("Морст", updates[0].ChatName);
        Assert.Equal("morstq", updates[0].Username);
        Assert.Equal("отчёт.pdf", updates[1].File!.FileName);
        Assert.Equal("big", updates[3].File!.FileId);          // the largest photo size
        Assert.Equal("photo", updates[3].File!.Kind);
    }

    [Fact]
    public void UnboundChatGetsNothingButAStartPrompt()
    {
        var batch = TelegramFiles.Sort(TelegramFiles.ParseUpdates(Updates), boundChatId: 0, offset: 0);
        Assert.Single(batch.Starts);
        Assert.Empty(batch.Files);                             // no binding, no files
        Assert.Equal(14, batch.NextOffset);                    // past the last kept update
        Assert.Equal(15, TelegramFiles.HighestUpdateId(Updates));   // and the poller moves past the rest too
    }

    [Fact]
    public void BoundChatFilesPassStrangersDoNot()
    {
        var batch = TelegramFiles.Sort(TelegramFiles.ParseUpdates(Updates), boundChatId: 111, offset: 0);
        Assert.Empty(batch.Starts);                            // already bound: /start is not news
        Assert.Equal(["doc1", "big"], batch.Files.Select(f => f.File!.FileId));
        Assert.DoesNotContain(batch.Files, f => f.ChatId == 222);
    }

    [Fact]
    public void VideoAndAudioAreRead()
    {
        const string json = """
            {"ok":true,"result":[
              {"update_id":1,"message":{"chat":{"id":5,"type":"private"},
                "video":{"file_id":"v1","file_name":"clip.mp4","file_size":999}}},
              {"update_id":2,"message":{"chat":{"id":5,"type":"private"},
                "audio":{"file_id":"a1","performer":"ONDA ANDAR","title":"toy robots","file_size":888}}}
            ]}
            """;
        var updates = TelegramFiles.ParseUpdates(json);
        Assert.Equal("clip.mp4", updates[0].File!.FileName);
        Assert.Equal("ONDA ANDAR - toy robots.mp3", updates[1].File!.FileName);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(50L * 1024 * 1024, true)]
    [InlineData(50L * 1024 * 1024 + 1, false)]
    public void SendLimitIsFiftyMegabytes(long size, bool can) =>
        Assert.Equal(can, TelegramFiles.CanSend(size));

    [Fact]
    public void ApiUrlsCarryTheTokenAndMethod()
    {
        Assert.Equal("https://api.telegram.org/bot123:abc/getUpdates",
            TelegramFiles.ApiUrl("123:abc", "getUpdates"));
        Assert.Equal("https://api.telegram.org/file/bot123:abc/documents/file_1.pdf",
            TelegramFiles.FileUrl("123:abc", "documents/file_1.pdf"));
    }

    [Fact]
    public void BrokenAnswersParseToNothing()
    {
        Assert.Empty(TelegramFiles.ParseUpdates("not json"));
        Assert.Empty(TelegramFiles.ParseUpdates("""{"ok":false,"error_code":401}"""));
    }
}
