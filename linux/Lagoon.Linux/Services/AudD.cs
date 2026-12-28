using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// Song recognition «like Shazam» through AudD (api.audd.io) with the user's own key.
/// The microphone is opened ONLY on the explicit «Распознать» press, for five seconds;
/// at rest nothing here touches capture (antivirus stays silent). The key lives in
/// settings sealed, like «Свой ИИ» — never in code.
/// </summary>
public static class AudD
{
    public sealed record Song(string Title, string Artist, string Album, string SongLink,
        string SpotifyUrl, string AppleUrl, string ArtworkUrl);

    public sealed class AudDException(string message) : Exception(message);

    /// <summary>Record five seconds from the default microphone as a WAV (16 kHz mono)
    /// through parec (PulseAudio/PipeWire). Honest failure when parec is missing.</summary>
    public static async Task<byte[]> RecordWavAsync(int seconds = 5, CancellationToken ct = default)
    {
        if (!LinuxEnv.Has("parec"))
            throw new InvalidOperationException("parec не установлен: поставьте pulseaudio-utils.");
        using var proc = LinuxEnv.StartPiped("parec",
            ["--format=s16le", "--rate=16000", "--channels=1", "--latency-msec=100"])
            ?? throw new InvalidOperationException("parec не запустился (микрофон).");
        using var ms = new MemoryStream();
        var copy = proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        try { await Task.Delay(TimeSpan.FromSeconds(seconds), ct); }
        finally { try { proc.Kill(entireProcessTree: true); } catch { /* already gone */ } }
        try { await copy.WaitAsync(TimeSpan.FromSeconds(3), ct); } catch { /* killed stream */ }
        var pcm = ms.ToArray();
        if (pcm.Length < 16_000) throw new InvalidOperationException("микрофон молчит");
        return WavWrap(pcm, 16_000);
    }

    private static byte[] WavWrap(byte[] pcm, int rate)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Send the clip to AudD. Null = not recognised; AudDException = human-readable failure.</summary>
    public static async Task<Song?> RecognizeAsync(byte[] wav, string apiKey, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var form = new MultipartFormDataContent
        {
            { new StringContent(apiKey), "api_token" },
            { new StringContent("spotify,apple_music"), "return" },
        };
        var file = new ByteArrayContent(wav);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
        form.Add(file, "file", "clip.wav");
        HttpResponseMessage resp;
        try { resp = await http.PostAsync("https://api.audd.io/", form, ct); }
        catch (HttpRequestException) { throw new AudDException("network"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new AudDException("network"); }
        using (resp)
        {
            var text = await resp.Content.ReadAsStringAsync(ct);
            return Parse(text, (int)resp.StatusCode);
        }
    }

    /// <summary>Pure response parsing (unit-tested). Error kinds: "key", "limit", "network", "audd".</summary>
    public static Song? Parse(string json, int httpStatus = 200)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch { throw new AudDException(httpStatus is 401 or 403 ? "key" : "audd"); }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("status", out var st) && st.GetString() == "error")
            {
                string msg = root.TryGetProperty("error", out var err) &&
                             err.TryGetProperty("error_message", out var em) ? em.GetString() ?? "" : "";
                int code = root.TryGetProperty("error", out var e2) &&
                           e2.TryGetProperty("error_code", out var ec) && ec.TryGetInt32(out var c) ? c : 0;
                if (code is 900 or 901 or 902 || msg.Contains("token", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("api_key", StringComparison.OrdinalIgnoreCase)) throw new AudDException("key");
                if (code is 904 or 905 || msg.Contains("limit", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("quota", StringComparison.OrdinalIgnoreCase)) throw new AudDException("limit");
                throw new AudDException("audd");
            }
            if (!root.TryGetProperty("result", out var r) || r.ValueKind != JsonValueKind.Object) return null;
            string Get(JsonElement el, string name) =>
                el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            string spotify = "", apple = "", art = "";
            if (r.TryGetProperty("spotify", out var sp) && sp.ValueKind == JsonValueKind.Object)
            {
                if (sp.TryGetProperty("external_urls", out var eu)) spotify = Get(eu, "spotify");
                if (sp.TryGetProperty("album", out var al) && al.TryGetProperty("images", out var imgs)
                    && imgs.ValueKind == JsonValueKind.Array && imgs.GetArrayLength() > 0)
                    art = Get(imgs[0], "url");
            }
            if (r.TryGetProperty("apple_music", out var am) && am.ValueKind == JsonValueKind.Object)
            {
                apple = Get(am, "url");
                if (art.Length == 0 && am.TryGetProperty("artwork", out var aw))
                    art = Get(aw, "url").Replace("{w}", "300").Replace("{h}", "300");
            }
            var title = Get(r, "title");
            if (title.Length == 0) return null;
            return new Song(title, Get(r, "artist"), Get(r, "album"), Get(r, "song_link"), spotify, apple, art);
        }
    }
}
