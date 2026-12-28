using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// Yandex Smart Home through the official platform API (api.iot.yandex.net).
/// The user signs in on Yandex's own OAuth page; Lagoon only keeps the OAuth
/// token they granted (DPAPI-sealed in settings) and sends it nowhere else.
/// What the API honestly cannot do: factory-reset a device, add/remove
/// devices, edit rooms or scenarios - those stay in the «Дом с Алисой» app.
/// </summary>
public static class YandexHome
{
    public const string ApiBase = "https://api.iot.yandex.net/v1.0";

    public sealed record Capability(string Type, string Instance, JsonElement? Value,
        double? Min, double? Max, double? Precision, List<string> Modes, List<string> Scenes, int? TempMin, int? TempMax);

    public sealed record Device(string Id, string Name, string Type, string? RoomId, bool Online,
        List<Capability> Capabilities, List<(string Instance, string Text)> Properties)
    {
        public Capability? Cap(string type, string? instance = null) =>
            Capabilities.FirstOrDefault(c => c.Type == type && (instance == null || c.Instance == instance));
        public bool? On => Cap("devices.capabilities.on_off")?.Value is { ValueKind: JsonValueKind.True or JsonValueKind.False } v
            ? v.GetBoolean() : null;
    }

    public sealed record Room(string Id, string Name);
    public sealed record Scenario(string Id, string Name, bool Active);
    public sealed record Home(List<Device> Devices, List<Room> Rooms, List<Scenario> Scenarios);

    // ------------------------------------------------------------------ parsing (pure, tested)

    public static Home ParseInfo(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var rooms = new List<Room>();
        if (root.TryGetProperty("rooms", out var rs))
            foreach (var r in rs.EnumerateArray())
                rooms.Add(new Room(Str(r, "id"), Str(r, "name")));
        var scenarios = new List<Scenario>();
        if (root.TryGetProperty("scenarios", out var ss))
            foreach (var s in ss.EnumerateArray())
                scenarios.Add(new Scenario(Str(s, "id"), Str(s, "name"),
                    s.TryGetProperty("is_active", out var a) && a.ValueKind == JsonValueKind.True));
        var devices = new List<Device>();
        if (root.TryGetProperty("devices", out var ds))
            foreach (var d in ds.EnumerateArray()) devices.Add(ParseDevice(d));
        return new Home(devices, rooms, scenarios);
    }

    private static Device ParseDevice(JsonElement d)
    {
        var caps = new List<Capability>();
        if (d.TryGetProperty("capabilities", out var cs))
            foreach (var c in cs.EnumerateArray())
            {
                string type = Str(c, "type");
                string instance = "";
                JsonElement? value = null;
                if (c.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.Object)
                {
                    instance = Str(st, "instance");
                    if (st.TryGetProperty("value", out var v)) value = v.Clone();
                }
                double? min = null, max = null, precision = null;
                int? tMin = null, tMax = null;
                var modes = new List<string>();
                var scenes = new List<string>();
                if (c.TryGetProperty("parameters", out var p) && p.ValueKind == JsonValueKind.Object)
                {
                    if (instance.Length == 0) instance = Str(p, "instance");
                    if (p.TryGetProperty("range", out var rg))
                    {
                        if (rg.TryGetProperty("min", out var mn)) min = mn.GetDouble();
                        if (rg.TryGetProperty("max", out var mx)) max = mx.GetDouble();
                        if (rg.TryGetProperty("precision", out var pr)) precision = pr.GetDouble();
                    }
                    if (p.TryGetProperty("modes", out var ms))
                        foreach (var m in ms.EnumerateArray()) modes.Add(Str(m, "value"));
                    if (p.TryGetProperty("color_model", out _) || type == "devices.capabilities.color_setting")
                    {
                        if (p.TryGetProperty("temperature_k", out var tk))
                        {
                            if (tk.TryGetProperty("min", out var mn)) tMin = mn.GetInt32();
                            if (tk.TryGetProperty("max", out var mx)) tMax = mx.GetInt32();
                        }
                        if (p.TryGetProperty("scenes", out var sc))
                            foreach (var s in sc.EnumerateArray()) scenes.Add(Str(s, "id"));
                    }
                }
                caps.Add(new Capability(type, instance, value, min, max, precision, modes, scenes, tMin, tMax));
            }
        var props = new List<(string, string)>();
        if (d.TryGetProperty("properties", out var ps))
            foreach (var p in ps.EnumerateArray())
            {
                if (!p.TryGetProperty("state", out var st) || st.ValueKind != JsonValueKind.Object) continue;
                string inst = Str(st, "instance");
                if (!st.TryGetProperty("value", out var v)) continue;
                string text = v.ValueKind == JsonValueKind.Number ? v.GetDouble().ToString("0.#") : v.ToString();
                string unit = p.TryGetProperty("parameters", out var par) ? Str(par, "unit") : "";
                props.Add((inst, text + UnitSuffix(unit)));
            }
        string? room = d.TryGetProperty("room", out var rm) && rm.ValueKind == JsonValueKind.String ? rm.GetString() : null;
        bool online = !d.TryGetProperty("state", out var state) || Str(state, "status") != "offline";
        return new Device(Str(d, "id"), Str(d, "name"), Str(d, "type"), room, online, caps, props);
    }

    private static string UnitSuffix(string unit) => unit switch
    {
        "unit.temperature.celsius" => "°C",
        "unit.percent" => "%",
        "unit.pressure.mmhg" => " мм рт. ст.",
        "unit.pressure.atm" => " атм",
        "unit.watt" => " Вт",
        "unit.volt" => " В",
        "unit.ampere" => " А",
        _ => "",
    };

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    // ------------------------------------------------------------------ action payloads (pure, tested)

    public static string ActionBody(string deviceId, string type, string instance, object value) =>
        JsonSerializer.Serialize(new
        {
            devices = new[]
            {
                new { id = deviceId, actions = new[] { new { type, state = new { instance, value } } } },
            },
        });

    public static string OnOffBody(string deviceId, bool on) =>
        ActionBody(deviceId, "devices.capabilities.on_off", "on", on);

    public static string RangeBody(string deviceId, string instance, double value) =>
        ActionBody(deviceId, "devices.capabilities.range", instance, value);

    public static string ColorRgbBody(string deviceId, int rgb) =>
        ActionBody(deviceId, "devices.capabilities.color_setting", "rgb", rgb);

    public static string ColorTempBody(string deviceId, int kelvin) =>
        ActionBody(deviceId, "devices.capabilities.color_setting", "temperature_k", kelvin);

    public static string ModeBody(string deviceId, string instance, string value) =>
        ActionBody(deviceId, "devices.capabilities.mode", instance, value);

    public static string ToggleBody(string deviceId, string instance, bool value) =>
        ActionBody(deviceId, "devices.capabilities.toggle", instance, value);

    /// <summary>True only for Yandex's own verification_code page (the one place we may read page text).</summary>
    public static bool IsVerificationCodeUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u)
        && (u.Host.Equals("oauth.yandex.ru", StringComparison.OrdinalIgnoreCase)
            || u.Host.Equals("oauth.yandex.com", StringComparison.OrdinalIgnoreCase))
        && u.AbsolutePath.TrimEnd('/').Equals("/verification_code", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Pulls access_token out of the OAuth redirect. With response_type=token Yandex
    /// redirects to https://oauth.yandex.ru/verification_code#access_token=...&amp;expires_in=...
    /// The fragment never reaches a server and the verification page's own script may
    /// clear it from the address bar, so callers must also watch NavigationStarting and
    /// read the page itself - by NavigationCompleted the fragment can already be gone.
    /// </summary>
    public static string? TokenFromRedirect(string url)
    {
        foreach (char sep in new[] { '#', '?' })
        {
            int at = url.IndexOf(sep);
            if (at < 0) continue;
            foreach (var part in url[(at + 1)..].Split('&'))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2 && kv[0] == "access_token" && kv[1].Length > 0)
                    return Uri.UnescapeDataString(kv[1].Split('#')[0]);
            }
        }
        return null;
    }

    /// <summary>
    /// Pulls the token out of the verification_code page text, where Yandex shows it
    /// for manual copying ("access_token=..." or the bare y0__... token). Only ever
    /// called on that page's text, never on sign-in pages.
    /// </summary>
    public static string? TokenFromPageText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var labelled = System.Text.RegularExpressions.Regex.Match(text,
            @"access_token\s*[=:]\s*[""']?([A-Za-z0-9_\-\.]{10,})");
        if (labelled.Success) return labelled.Groups[1].Value;
        var bare = System.Text.RegularExpressions.Regex.Match(text,
            @"\by\d+__[A-Za-z0-9_\-]{10,}\b");
        return bare.Success ? bare.Value : null;
    }

    public static string AuthorizeUrl(string clientId) =>
        "https://oauth.yandex.ru/authorize?response_type=token&client_id=" + Uri.EscapeDataString(clientId.Trim());


    /// <summary>
    /// One-button sign-in on Linux. There is no embedded WebView2/WebKitGTK in
    /// the Avalonia packages, so: open the system browser on Yandex's OAuth
    /// page and watch the clipboard — after signing in, Yandex shows the
    /// token on its verification_code page; the user copies it (or the whole
    /// address) and the island picks it up within ~3 minutes. Returns the
    /// token or null (timeout / cancelled). Honest limit: a localhost
    /// redirect_uri would be nicer, but Yandex rejects unregistered ones.
    /// </summary>
    public static async Task<string?> SignInAsync(string clientId, CancellationToken ct = default)
    {
        LinuxEnv.Open(AuthorizeUrl(clientId));
        var deadline = DateTime.UtcNow.AddMinutes(3);
        string? seen = null;
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            await Task.Delay(1200, ct).ConfigureAwait(false);
            var text = ClipboardService.GetText();
            if (string.IsNullOrWhiteSpace(text) || text == seen) continue;
            seen = text;
            var token = TokenFromRedirect(text.Trim()) ?? TokenFromPageText(text);
            if (token != null) return token;
        }
        return null;
    }

    // ------------------------------------------------------------------ HTTP

    private static HttpClient Client(string token)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    public static async Task<Home> LoadAsync(string token)
    {
        using var http = Client(token);
        using var resp = await http.GetAsync(ApiBase + "/user/info");
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(ErrorText((int)resp.StatusCode, body));
        return ParseInfo(body);
    }

    public static async Task SendActionAsync(string token, string body)
    {
        using var http = Client(token);
        using var resp = await http.PostAsync(ApiBase + "/devices/actions",
            new StringContent(body, Encoding.UTF8, "application/json"));
        string text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(ErrorText((int)resp.StatusCode, text));
        // per-device result inside a 200: state.action_result.status
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.TryGetProperty("devices", out var ds))
            foreach (var d in ds.EnumerateArray())
                if (d.TryGetProperty("capabilities", out var cs))
                    foreach (var c in cs.EnumerateArray())
                        if (c.TryGetProperty("state", out var st) &&
                            st.TryGetProperty("action_result", out var ar) &&
                            Str(ar, "status") == "ERROR")
                            throw new InvalidOperationException(Str(ar, "error_message") is { Length: > 0 } m ? m : Str(ar, "error_code"));
    }

    public static async Task RunScenarioAsync(string token, string scenarioId)
    {
        using var http = Client(token);
        using var resp = await http.PostAsync($"{ApiBase}/scenarios/{Uri.EscapeDataString(scenarioId)}/actions",
            new StringContent("{}", Encoding.UTF8, "application/json"));
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(ErrorText((int)resp.StatusCode, await resp.Content.ReadAsStringAsync()));
    }

    private static string ErrorText(int code, string body) => code switch
    {
        401 => "401",
        403 => "403",
        _ => code + ": " + (body.Length > 160 ? body[..160] : body),
    };
}
