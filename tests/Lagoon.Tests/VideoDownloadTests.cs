using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class VideoDownloadTests
{
    // a trimmed yt-dlp -J answer for a YouTube video: combined 360p, video-only 720p/1080p, audio, storyboard
    private const string YouTube = """
        {"id":"abc","title":"Test video","duration":754,"extractor_key":"Youtube",
         "thumbnail":"https://i.ytimg.com/vi/abc/hq.jpg",
         "formats":[
          {"format_id":"sb0","ext":"mhtml","vcodec":"none","acodec":"none"},
          {"format_id":"18","ext":"mp4","height":360,"vcodec":"avc1","acodec":"mp4a","filesize":10485760,"tbr":500},
          {"format_id":"136","ext":"mp4","height":720,"vcodec":"avc1","acodec":"none","filesize_approx":31457280,"tbr":1500},
          {"format_id":"137","ext":"mp4","height":1080,"vcodec":"avc1","acodec":"none","filesize_approx":62914560,"tbr":3000},
          {"format_id":"248","ext":"webm","height":1080,"vcodec":"vp9","acodec":"none","filesize_approx":52428800,"tbr":2500},
          {"format_id":"140","ext":"m4a","vcodec":"none","acodec":"mp4a","filesize":7340032,"tbr":128},
          {"format_id":"251","ext":"webm","vcodec":"none","acodec":"opus","filesize":6291456,"tbr":160}
         ]}
        """;

    // TikTok: a watermarked and a clean format at the same height, plus a smaller clean one
    private const string TikTok = """
        {"id":"123","title":"dance","duration":31,"extractor_key":"TikTok",
         "formats":[
          {"format_id":"download_addr-0","ext":"mp4","height":1024,"vcodec":"h264","acodec":"aac",
           "filesize":5242880,"tbr":1400,"url":"https://cdn.example/video_watermark.mp4"},
          {"format_id":"play_addr-0","ext":"mp4","height":1024,"vcodec":"h264","acodec":"aac",
           "filesize":4718592,"tbr":1200,"url":"https://cdn.example/video.mp4"},
          {"format_id":"play_addr-1","ext":"mp4","height":576,"vcodec":"h264","acodec":"aac",
           "filesize":2097152,"tbr":700,"url":"https://cdn.example/small.mp4"}
         ]}
        """;

    [Fact]
    public void YouTubeQualitiesAreOnePerHeightBestFirstWithAudioLast()
    {
        var info = YtDlp.ParseInfo(YouTube)!;
        Assert.Equal("Test video", info.Title);
        Assert.Equal(754, info.DurationSeconds);
        Assert.False(info.IsTikTok);
        Assert.Equal([1080, 720, 360, 0], info.Qualities.Select(q => q.Height).ToArray());

        var hd = info.Qualities[0];
        Assert.True(hd.NeedsMerge);                       // video-only stream + best audio
        Assert.StartsWith("137+bestaudio", hd.Selector);  // richest 1080p wins over the webm one
        Assert.Equal(62914560 + 6291456, hd.ApproxBytes); // audio size counts towards the total

        var sd = info.Qualities[2];
        Assert.False(sd.NeedsMerge);                      // combined format downloads as-is
        Assert.Equal("18", sd.Selector);
        Assert.Equal(10485760, sd.ApproxBytes);

        var audio = info.Qualities[^1];
        Assert.True(audio.AudioOnly);
        Assert.Equal(6291456, audio.ApproxBytes);         // best audio by bitrate
    }

    [Fact]
    public void TikTokPrefersTheFormatWithoutWatermark()
    {
        var info = YtDlp.ParseInfo(TikTok)!;
        Assert.True(info.IsTikTok);
        Assert.Equal([1024, 576, 0], info.Qualities.Select(q => q.Height).ToArray());
        Assert.Equal("play_addr-0", info.Qualities[0].Selector);
        Assert.False(info.Qualities[0].Watermark);
        Assert.False(info.Qualities[0].NeedsMerge);
    }

    [Fact]
    public void TikTokWatermarkOnlyIsFlaggedHonestly()
    {
        var json = TikTok.Replace("play_addr-0", "download_addr-1")
                         .Replace("https://cdn.example/video.mp4", "https://cdn.example/video_watermark.mp4");
        var info = YtDlp.ParseInfo(json)!;
        Assert.True(info.Qualities[0].Watermark);
    }

    [Fact]
    public void GarbageAndEmptyAnswersGiveNull()
    {
        Assert.Null(YtDlp.ParseInfo("not json"));
        Assert.Null(YtDlp.ParseInfo("""{"title":"x","formats":[]}"""));
        Assert.Null(YtDlp.ParseInfo("""[]"""));
    }

    [Fact]
    public void ProgressLinesParse()
    {
        Assert.Equal(42, YtDlp.ParseProgress("[download]  42.3% of ~ 45.00MiB at 3.20MiB/s ETA 00:08"));
        Assert.Equal(100, YtDlp.ParseProgress("[download] 100% of 45.00MiB in 00:00:12"));
        Assert.Equal(0, YtDlp.ParseProgress("[download]   0.0% of ~ 45.00MiB"));
        Assert.Null(YtDlp.ParseProgress("[Merger] Merging formats into \"video.mp4\""));
        Assert.Null(YtDlp.ParseProgress("[download] Destination: video.mp4"));
    }

    [Fact]
    public void DurationsFormat()
    {
        Assert.Equal("0:31", YtDlp.FormatDuration(31));
        Assert.Equal("12:34", YtDlp.FormatDuration(754));
        Assert.Equal("1:02:03", YtDlp.FormatDuration(3723));
    }

    [Fact]
    public void ErrorsAreFriendlyAndSpecific()
    {
        Assert.Contains("приватное", YtDlp.FriendlyError("ERROR: Private video. Sign in if you've been granted access"));
        Assert.Contains("возрастным", YtDlp.FriendlyError("ERROR: Sign in to confirm your age"));
        Assert.Contains("платный", YtDlp.FriendlyError("ERROR: This video is available to this channel's members-only"));
        Assert.Contains("DRM", YtDlp.FriendlyError("ERROR: This video is DRM protected"));
        Assert.Contains("не нашлось", YtDlp.FriendlyError("ERROR: Unsupported URL: https://example.com/x"));
        Assert.Contains("недоступно", YtDlp.FriendlyError("ERROR: Video unavailable"));
        Assert.Contains("трансляция", YtDlp.FriendlyError("ERROR: This live event will begin in 2 hours"));
        Assert.Contains("вход в аккаунт", YtDlp.FriendlyError("ERROR: Login required"));
        Assert.Contains("Нет связи", YtDlp.FriendlyError("ERROR: Unable to download webpage: The read operation timed out"));
        Assert.Contains("Не удалось", YtDlp.FriendlyError("ERROR: something entirely new"));
    }
}
