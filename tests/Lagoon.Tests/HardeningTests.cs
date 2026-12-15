using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using Lagoon.Services;
using LagoonLauncher;
using Xunit;

namespace Lagoon.Tests;

public class HardeningTests
{
    private static readonly GameEntry Demo = new("steam:5208630", "Fart Together Demo", GameLibrary.SourceSteam, "steam://rungameid/5208630");
    private static byte[] Fixture => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-test.png"));

    private sealed class Transport(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request.RequestUri!));
        }
    }

    [Fact]
    public async Task CoverContinuesAfterNestedNetworkFailure()
    {
        var image = Fixture;
        using var http = new HttpClient(new Transport(uri =>
        {
            if (uri.Query.Contains("appids=5208630"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"5208630\":{\"success\":true,\"data\":{\"header_image\":\"https://cdn.cloudflare.steamstatic.com/fail.jpg\"}}}") };
            if (uri.AbsolutePath == "/fail.jpg") throw new HttpRequestException("synthetic failure");
            if (uri.Query.Contains("appids=5117550"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(image) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));
        var result = await GameCovers.ResolveAsync(Demo, http);
        Assert.True(result.HadError);
        Assert.Equal(image, result.Image);
    }

    [Fact]
    public async Task CoverRejectsUnsafeRedirectAndContinues()
    {
        var image = Fixture;
        using var http = new HttpClient(new Transport(uri =>
        {
            Assert.NotEqual("localhost", uri.Host);
            if (uri.AbsolutePath.EndsWith("library_600x900.jpg", StringComparison.Ordinal))
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("http://localhost/private");
                return redirect;
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(image) };
        }));
        var result = await GameCovers.ResolveAsync(Demo, http);
        Assert.True(result.HadError);
        Assert.Equal(image, result.Image);
    }

    [Fact]
    public async Task OnlyDefinitiveHttpMissesAreCacheable()
    {
        using var missing = new HttpClient(new Transport(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var error = new HttpClient(new Transport(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var miss = await GameCovers.ResolveAsync(Demo, missing);
        var fail = await GameCovers.ResolveAsync(Demo, error);
        Assert.Null(miss.Image);
        Assert.False(miss.HadError);
        Assert.Null(fail.Image);
        Assert.True(fail.HadError);
    }

    [Fact]
    public async Task CoverHonorsCancellation()
    {
        using var http = new HttpClient(new Transport(_ => throw new InvalidOperationException("must not request")));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GameCovers.ResolveAsync(Demo, http, cts.Token));
    }

    [Fact]
    public void SettingsMergePreservesLauncherData()
    {
        var json = SharedSettingsFile.PreserveLauncherData(
            """{"Theme":"winter","GameFavorites":["old"],"GamePlay":{}}""",
            """{"Theme":"light","GameFavorites":["new"],"GamePlay":{"x":123}}""");
        var root = JsonNode.Parse(json)!;
        Assert.Equal("winter", root["Theme"]!.GetValue<string>());
        Assert.Equal("new", root["GameFavorites"]![0]!.GetValue<string>());
        Assert.Equal(123, root["GamePlay"]!["x"]!.GetValue<int>());
    }

    [Fact]
    public void CacheSkipsNullMalformedAndDuplicateEntries()
    {
        var entries = LibraryCache.Deserialize("""
            {"Games":[null,{"Id":"bad"},
            {"Id":"x","Name":"Game","Source":"Steam","LaunchTarget":"steam://rungameid/1"},
            {"Id":"x","Name":"Duplicate","Source":"Steam","LaunchTarget":"steam://rungameid/1"}]}
            """);
        Assert.Equal("Game", Assert.Single(entries).Name);
    }

    [Fact]
    public void RejectsUnboundedVaultKdf()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "vault.json");
            var vault = new PasswordVault(path);
            Assert.True(vault.Create("test-only-password"));
            vault.Lock();
            var root = JsonNode.Parse(File.ReadAllText(path))!;
            root["Iterations"] = int.MaxValue;
            File.WriteAllText(path, root.ToJsonString());
            Assert.False(vault.Unlock("test-only-password"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void LauncherDictionariesLoadAllSupportedLanguages()
    {
        try
        {
            foreach (var language in new[] { "en", "uk", "de", "es", "pt", "zh" })
            {
                S.Init(language);
                Assert.Equal(language, S.Lang);
                Assert.NotEqual("Библиотека игр", S.LibraryTitle);
                Assert.False(string.IsNullOrWhiteSpace(S.GamesCount(22)));
            }
        }
        finally { S.Init("ru"); }
    }
}
