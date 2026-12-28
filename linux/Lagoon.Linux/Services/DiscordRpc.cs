using System.IO;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// Discord Rich Presence over the local IPC socket
/// ($XDG_RUNTIME_DIR/discord-ipc-0 … -9, also the snap/flatpak spots).
/// The user pastes their own Discord application id (Settings) — Lagoon ships
/// no id of its own, exactly like on Windows where no id was baked in.
/// Call status: Discord's IPC voice events need OAuth scopes a plain RPC
/// client does not get, so "in a call" is read honestly from the microphone
/// holders (PipeWire) plus the Discord window title, and labelled as such.
/// </summary>
public sealed class DiscordRpc : IDisposable
{
    private Socket? _socket;
    private string? _clientId;
    private int _nonce;

    public bool Connected => _socket is { Connected: true };
    public string? LastError { get; private set; }

    /// <summary>Where Discord listens, in the order it creates them.</summary>
    public static IEnumerable<string> SocketCandidates()
    {
        var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var roots = new List<string>();
        if (!string.IsNullOrEmpty(runtime))
        {
            roots.Add(runtime);
            roots.Add(Path.Combine(runtime, "app/com.discordapp.Discord"));   // flatpak
            roots.Add(Path.Combine(runtime, "snap.discord"));                 // snap
        }
        roots.Add(Path.GetTempPath().TrimEnd('/'));
        foreach (var root in roots)
            for (int i = 0; i < 10; i++)
                yield return Path.Combine(root, "discord-ipc-" + i);
    }

    public static bool IsDiscordRunning() =>
        SocketCandidates().Any(File.Exists)
        || System.Diagnostics.Process.GetProcessesByName("Discord").Length > 0
        || System.Diagnostics.Process.GetProcessesByName("discord").Length > 0;

    /// <summary>Handshake (opcode 0). False with <see cref="LastError"/> when Discord is not up or the id is wrong.</summary>
    public bool Connect(string clientId)
    {
        Disconnect();
        _clientId = clientId.Trim();
        if (_clientId.Length == 0) { LastError = L.T("Не указан ID приложения Discord."); return false; }
        foreach (var path in SocketCandidates())
        {
            if (!File.Exists(path)) continue;
            try
            {
                var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                socket.Connect(new UnixDomainSocketEndPoint(path));
                socket.ReceiveTimeout = 3000;
                socket.SendTimeout = 3000;
                _socket = socket;
                Send(0, JsonSerializer.Serialize(new { v = 1, client_id = _clientId }));
                var reply = ReadFrame();
                if (reply != null && reply.Contains("\"READY\"")) { LastError = null; return true; }
                LastError = reply == null ? L.T("Discord не ответил.") : L.T("Discord отклонил подключение — проверьте ID приложения.");
                Disconnect();
                return false;
            }
            catch (Exception e) { LastError = e.Message; Disconnect(); }
        }
        LastError = L.T("Discord не запущен (нет discord-ipc сокета).");
        return false;
    }

    /// <summary>SET_ACTIVITY; nulls clear the presence.</summary>
    public bool SetActivity(string? details, string? state, string? largeImageKey = null, string? largeText = null,
        DateTimeOffset? startedAt = null)
    {
        if (!Connected) return false;
        try
        {
            object? activity = details == null && state == null ? null : new
            {
                details,
                state,
                timestamps = startedAt == null ? null : new { start = startedAt.Value.ToUnixTimeSeconds() },
                assets = largeImageKey == null ? null : new { large_image = largeImageKey, large_text = largeText },
            };
            var payload = JsonSerializer.Serialize(new
            {
                cmd = "SET_ACTIVITY",
                args = new { pid = Environment.ProcessId, activity },
                nonce = (++_nonce).ToString(),
            });
            Send(1, payload);
            return true;
        }
        catch (Exception e) { LastError = e.Message; Disconnect(); return false; }
    }

    public void Disconnect()
    {
        try { _socket?.Dispose(); } catch { /* already closed */ }
        _socket = null;
    }

    public void Dispose() => Disconnect();

    /// <summary>One IPC frame: little-endian opcode + length + UTF-8 JSON.</summary>
    public static byte[] Frame(int opcode, string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var frame = new byte[8 + body.Length];
        BitConverter.TryWriteBytes(frame.AsSpan(0, 4), opcode);
        BitConverter.TryWriteBytes(frame.AsSpan(4, 4), body.Length);
        body.CopyTo(frame, 8);
        return frame;
    }

    private void Send(int opcode, string json) => _socket!.Send(Frame(opcode, json));

    private string? ReadFrame()
    {
        var head = new byte[8];
        if (!ReadExact(head)) return null;
        int length = BitConverter.ToInt32(head, 4);
        if (length <= 0 || length > 1 << 20) return null;
        var body = new byte[length];
        return ReadExact(body) ? Encoding.UTF8.GetString(body) : null;
    }

    private bool ReadExact(byte[] buffer)
    {
        int got = 0;
        while (got < buffer.Length)
        {
            int n = _socket!.Receive(buffer, got, buffer.Length - got, SocketFlags.None);
            if (n <= 0) return false;
            got += n;
        }
        return true;
    }
}
