using System.IO;
using System.Net;
using System.Net.Http;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>"Files to the phone": the Wi-Fi page server.</summary>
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
