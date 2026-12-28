using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Battery of wireless headsets / mice / keyboards. First upower (it already
/// knows Bluetooth and many USB devices), then Logitech HID++ 2.0 over
/// /dev/hidraw (G435, G535, G733, G Pro… — the same protocol G HUB uses;
/// needs read/write on the hidraw node, which udev usually grants the
/// logged-in user for Logitech receivers; without it the reading is absent,
/// honestly). Read-only queries.
/// </summary>
public static class HeadsetBattery
{
    public sealed record Reading(string Device, int Percent, bool Charging, string Method);

    private const ushort LogitechVid = 0x046D;

    /// <summary>Is a Logitech device with this USB product id plugged in (sysfs).</summary>
    public static bool HasDevice(ushort pid) =>
        HidrawDevices().Any(d => d.Vid == LogitechVid && d.Pid == pid);

    public static Reading? Read(string deviceName = "Logitech")
    {
        var upower = ReadAllDevices().FirstOrDefault(r =>
            r.Device.Contains(deviceName, StringComparison.OrdinalIgnoreCase)
            || deviceName.Contains("Logitech", StringComparison.OrdinalIgnoreCase));
        if (upower != null && upower.Device.Contains(deviceName, StringComparison.OrdinalIgnoreCase)) return upower;
        foreach (var dev in HidrawDevices().Where(d => d.Vid == LogitechVid))
        {
            try
            {
                using var fs = new FileStream(dev.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, 64, FileOptions.Asynchronous);
                foreach (byte index in new byte[] { 0xFF, 0x01, 0x02 })
                {
                    var r = Probe(fs, index);
                    if (r != null) return r with { Device = deviceName };
                }
            }
            catch { /* no permission on the hidraw node, or the device is gone */ }
        }
        return upower;
    }

    /// <summary>Every battery upower knows (headsets, mice, keyboards, phones…), laptops excluded.</summary>
    public static List<Reading> ReadAllDevices()
    {
        var result = new List<Reading>();
        if (!LinuxEnv.Has("upower")) return result;
        var list = LinuxEnv.Run("upower", ["-e"], 5000);
        if (!list.Ok) return result;
        foreach (var path in list.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()))
        {
            if (path.Contains("line_power", StringComparison.OrdinalIgnoreCase)) continue;
            var info = LinuxEnv.Run("upower", ["-i", path], 5000);
            if (!info.Ok) continue;
            var reading = ParseUpower(info.Out);
            if (reading != null) result.Add(reading);
        }
        return result;
    }

    /// <summary>Parse `upower -i` output (pure, unit-tested). Null for the laptop battery itself.</summary>
    internal static Reading? ParseUpower(string text)
    {
        string model = "", state = "", type = "";
        int? percent = null;
        bool present = true;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("model:", StringComparison.OrdinalIgnoreCase)) model = line[6..].Trim();
            else if (line.StartsWith("state:", StringComparison.OrdinalIgnoreCase)) state = line[6..].Trim();
            else if (line.StartsWith("type:", StringComparison.OrdinalIgnoreCase)) type = line[5..].Trim();
            else if (line.StartsWith("present:", StringComparison.OrdinalIgnoreCase)) present = line.Contains("yes");
            else if (line.StartsWith("percentage:", StringComparison.OrdinalIgnoreCase))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, @"(\d+)%");
                if (m.Success) percent = int.Parse(m.Groups[1].Value);
            }
        }
        if (!present || percent == null || type.Equals("battery", StringComparison.OrdinalIgnoreCase) && model.Length == 0)
            return null;
        if (type.Equals("battery", StringComparison.OrdinalIgnoreCase)) return null;   // the laptop's own
        return new Reading(model.Length > 0 ? model : type, Math.Clamp(percent.Value, 0, 100),
            state.Contains("charging", StringComparison.OrdinalIgnoreCase), "upower");
    }

    /// <summary>
    /// Logitech G HUB keeps battery levels for every device (incl. G435) and serves them on a local websocket.
    /// G HUB has no Linux build; kept because a Wine-run G HUB answers the same socket.
    /// </summary>
    public static async Task<List<Reading>> ReadFromGHubAsync()
    {
        var result = new List<Reading>();
        using var ws = new System.Net.WebSockets.ClientWebSocket();
        ws.Options.AddSubProtocol("json");
        ws.Options.SetRequestHeader("Origin", "file://");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            await ws.ConnectAsync(new Uri("ws://localhost:9010"), cts.Token);

            async Task<System.Text.Json.JsonElement?> Get(string path)
            {
                var req = System.Text.Json.JsonSerializer.Serialize(new { msgId = "", verb = "GET", path });
                await ws.SendAsync(System.Text.Encoding.UTF8.GetBytes(req), System.Net.WebSockets.WebSocketMessageType.Text, true, cts.Token);
                var buf = new byte[65536];
                for (int i = 0; i < 10; i++)
                {
                    var ms = new MemoryStream();
                    System.Net.WebSockets.WebSocketReceiveResult r;
                    do { r = await ws.ReceiveAsync(buf, cts.Token); ms.Write(buf, 0, r.Count); } while (!r.EndOfMessage);
                    using var doc = System.Text.Json.JsonDocument.Parse(ms.ToArray());
                    if (doc.RootElement.TryGetProperty("path", out var p) && p.GetString() == path)
                        return doc.RootElement.TryGetProperty("payload", out var payload) ? payload.Clone() : null;
                }
                return null;
            }

            var devices = await Get("/devices/list");
            if (devices?.TryGetProperty("deviceInfos", out var infos) == true)
            {
                foreach (var d in infos.EnumerateArray())
                {
                    if (d.TryGetProperty("capabilities", out var caps) &&
                        caps.TryGetProperty("hasBatteryStatus", out var hb) && hb.ValueKind == System.Text.Json.JsonValueKind.False)
                        continue;
                    var id = d.GetProperty("id").GetString();
                    var name = d.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? id : id;
                    var st = await Get($"/battery/{id}/state");
                    if (st?.TryGetProperty("percentage", out var pct) == true)
                        result.Add(new Reading(name ?? "", (int)pct.GetDouble(),
                            st.Value.TryGetProperty("charging", out var ch) && ch.GetBoolean(), "G HUB"));
                }
            }
        }
        catch { /* G HUB not running or answered something else */ }
        return result;
    }

    private static Reading? Probe(FileStream fs, byte dev)
    {
        // unified battery (newer devices)
        if (Feature(fs, dev, 0x1004) is byte ub and > 0 && Call(fs, dev, ub, 1) is byte[] s && s[4] is > 0 and <= 100)
            return new Reading("", s[4], s[6] is 1 or 2 or 3, "HID++ 0x1004");

        // battery level status
        if (Feature(fs, dev, 0x1000) is byte bl and > 0 && Call(fs, dev, bl, 0) is byte[] b && b[4] is > 0 and <= 100)
            return new Reading("", b[4], b[6] is >= 1 and <= 4, "HID++ 0x1000");

        // battery voltage / ADC measurement (most Logitech headsets)
        foreach (ushort f in new ushort[] { 0x1001, 0x1F20 })
        {
            if (Feature(fs, dev, f) is byte idx and > 0 && Call(fs, dev, idx, 0) is byte[] v)
            {
                int mv = (v[4] << 8) | v[5];
                if (mv is > 3000 and < 4500)
                    return new Reading("", VoltageToPercent(mv), (v[6] & 0x03) != 0 && f == 0x1F20 || (v[6] & 0x80) != 0, $"HID++ 0x{f:X4} {mv} mV");
            }
        }
        return null;
    }

    private static int VoltageToPercent(int mv)
    {
        (int mv, int pct)[] curve =
        [
            (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60),
            (3811, 50), (3778, 40), (3751, 30), (3717, 20), (3671, 10), (3462, 0),
        ];
        if (mv >= curve[0].mv) return 100;
        for (int i = 1; i < curve.Length; i++)
        {
            if (mv >= curve[i].mv)
            {
                var (hi, lo) = (curve[i - 1], curve[i]);
                return (int)Math.Round(lo.pct + (double)(mv - lo.mv) / (hi.mv - lo.mv) * (hi.pct - lo.pct));
            }
        }
        return 0;
    }

    private const byte SwId = 0x0A;

    private static byte? Feature(FileStream fs, byte dev, ushort feature)
    {
        var r = Call(fs, dev, 0x00, 0, (byte)(feature >> 8), (byte)(feature & 0xFF));
        return r?[4];
    }

    private static byte[]? Call(FileStream fs, byte dev, byte featIdx, byte func, params byte[] args)
    {
        var req = new byte[20];
        req[0] = 0x11;
        req[1] = dev;
        req[2] = featIdx;
        req[3] = (byte)((func << 4) | SwId);
        Array.Copy(args, 0, req, 4, Math.Min(args.Length, 16));
        fs.Write(req, 0, req.Length);
        fs.Flush();

        var deadline = DateTime.Now.AddMilliseconds(700);
        var buf = new byte[20];
        while (DateTime.Now < deadline)
        {
            var read = fs.ReadAsync(buf, 0, buf.Length);
            if (!read.Wait(deadline - DateTime.Now) ) return null;
            if (read.Result < 7) continue;
            if (buf[0] is not (0x11 or 0x10) || buf[1] != dev) continue;
            if (buf[2] == 0xFF && buf[3] == featIdx) return null;                 // HID++ 2.0 error
            if (buf[0] == 0x10 && buf[2] == 0x8F) return null;                    // HID++ 1.0 error
            if (buf[2] == featIdx && buf[3] == req[3]) return (byte[])buf.Clone();
        }
        return null;
    }


    // ------------------------------------------------------------------ hidraw plumbing

    private sealed record Hidraw(string Path, ushort Vid, ushort Pid);

    /// <summary>/dev/hidraw* with their USB ids from sysfs (HID_ID=0003:0000046D:0000C53F).</summary>
    private static List<Hidraw> HidrawDevices()
    {
        var list = new List<Hidraw>();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/sys/class/hidraw"))
            {
                var uevent = Path.Combine(dir, "device", "uevent");
                if (!File.Exists(uevent)) continue;
                foreach (var line in File.ReadLines(uevent))
                {
                    if (!line.StartsWith("HID_ID=", StringComparison.Ordinal)) continue;
                    var parts = line[7..].Split(':');
                    if (parts.Length == 3
                        && ushort.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out var vid)
                        && ushort.TryParse(parts[2], System.Globalization.NumberStyles.HexNumber, null, out var pid))
                        list.Add(new Hidraw("/dev/" + Path.GetFileName(dir), vid, pid));
                }
            }
        }
        catch { /* no hidraw here */ }
        return list;
    }
}
