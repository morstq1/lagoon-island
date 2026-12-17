using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class AudDTests
{
    [Fact]
    public void ParsesSongWithSpotifyAndArtwork()
    {
        var song = AudD.Parse("""
            {"status":"success","result":{"artist":"Кино","title":"Группа крови","album":"Группа крови",
             "song_link":"https://lis.tn/x",
             "spotify":{"external_urls":{"spotify":"https://open.spotify.com/track/1"},
                        "album":{"images":[{"url":"https://img/1.jpg"}]}},
             "apple_music":{"url":"https://music.apple.com/1","artwork":{"url":"https://img/{w}x{h}.jpg"}}}}
            """);
        Assert.NotNull(song);
        Assert.Equal("Группа крови", song!.Title);
        Assert.Equal("Кино", song.Artist);
        Assert.Equal("https://open.spotify.com/track/1", song.SpotifyUrl);
        Assert.Equal("https://img/1.jpg", song.ArtworkUrl);
    }

    [Fact]
    public void NoResultIsNull()
    {
        Assert.Null(AudD.Parse("""{"status":"success","result":null}"""));
    }

    [Theory]
    [InlineData("""{"status":"error","error":{"error_code":901,"error_message":"Invalid api_token"}}""", "key")]
    [InlineData("""{"status":"error","error":{"error_code":904,"error_message":"Limit reached"}}""", "limit")]
    [InlineData("not json", "audd")]
    public void ErrorsAreHumanKinds(string json, string kind)
    {
        var ex = Assert.Throws<AudD.AudDException>(() => AudD.Parse(json));
        Assert.Equal(kind, ex.Message);
    }
}
