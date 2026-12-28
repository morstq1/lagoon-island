using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Diagnostics;

namespace Lagoon.Services;

public sealed class GeminiLiveVoice : IAsyncDisposable
{
    private const string Endpoint =
        "wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent";
    /// <summary>A model that supports the Live API (bidiGenerateContent) for the key.</summary>
    public const string Model = "gemini-3.8-live";

    /// <summary>What went wrong, in words a person can act on (the key is never part of it).</summary>
    public static string Explain(Exception ex, string? key = null)
    {
        var text = ex.Message;
        if (!string.IsNullOrEmpty(key)) text = text.Replace(key, "<ключ>");
        if (text.Contains("API key not valid", StringComparison.OrdinalIgnoreCase) || text.Contains("API_KEY_INVALID") ||
            text.Contains("PERMISSION_DENIED") || text.Contains("401") || text.Contains("403"))
            return "Ключ Gemini не подошёл. Проверьте его в Настройках → ИИ-агенты.";
        if (text.Contains("RESOURCE_EXHAUSTED") || text.Contains("quota", StringComparison.OrdinalIgnoreCase) || text.Contains("429"))
            return "Лимит Gemini исчерпан. Попробуйте позже.";
        if (text.Contains("not found", StringComparison.OrdinalIgnoreCase) && text.Contains("model", StringComparison.OrdinalIgnoreCase))
            return $"Модель {Model} недоступна для этого ключа.";
        if (ex is WebSocketException or System.Net.Http.HttpRequestException or OperationCanceledException)
            return "Нет связи с Gemini. Проверьте интернет.";
        if (text.Contains("parec", StringComparison.OrdinalIgnoreCase) || text.Contains("pacat", StringComparison.OrdinalIgnoreCase))
            return "Не удалось включить микрофон или звук (нужен parec/pacat из pulseaudio-utils).";
        return text.Length > 160 ? text[..160] + "…" : text;
    }

    private readonly string _apiKey;
    private readonly string _voice;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly object _playbackSync = new();
    private ClientWebSocket? _socket;
    private Process? _microphone;
    private Process? _speaker;
    private DateTime _playbackEndsAt = DateTime.MinValue;
    private float _outputVolume = 1;
    private Task? _receiver;
    private int _failureReported;
    private int _stopped;
    private int _assistantSpeaking;
    private int _playbackGeneration;

    public event Action<string>? StatusChanged;
    public event Action<string>? UserTranscribed;
    public event Action<Exception>? Failed;

    public GeminiLiveVoice(string apiKey, string voice)
    {
        _apiKey = apiKey;
        _voice = voice;
    }

    public void SetOutputVolume(int percent) =>
        _outputVolume = Math.Clamp(percent, 0, 100) / 100f;   // applied to samples as they are written

    public static string? ResolveApiKey(string? configuredApiKey = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredApiKey))
            return configuredApiKey.Trim();

        var environmentKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (!string.IsNullOrWhiteSpace(environmentKey))
            return environmentKey.Trim();

        var searchedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var directory = new DirectoryInfo(start);
            while (directory != null)
            {
                if (searchedDirectories.Add(directory.FullName))
                {
                    var kikConfig = Path.Combine(directory.FullName, "KIK-Assistant-main", "config.json");
                    var localConfig = Path.Combine(directory.FullName, "config.json");
                    foreach (var path in new[] { kikConfig, localConfig })
                    {
                        if (!File.Exists(path)) continue;

                        using var config = JsonDocument.Parse(File.ReadAllText(path));
                        if (config.RootElement.TryGetProperty("ai", out var ai) &&
                            ai.TryGetProperty("gemini_api_key", out var key) &&
                            key.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(key.GetString()))
                            return key.GetString()!.Trim();
                    }
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
            throw new InvalidOperationException("Не задан GEMINI_API_KEY.");

        using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        connectTimeout.CancelAfter(TimeSpan.FromSeconds(20));

        _socket = new ClientWebSocket();
        // the key goes in a header, not in the address (addresses end up in logs and error messages)
        _socket.Options.SetRequestHeader("x-goog-api-key", _apiKey.Trim());
        await _socket.ConnectAsync(new Uri(Endpoint), connectTimeout.Token);
        await SendJsonAsync(new
        {
            setup = new
            {
                model = $"models/{Model}",
                generationConfig = new
                {
                    responseModalities = new[] { "AUDIO" },
                    speechConfig = new
                    {
                        languageCode = "ru-RU",
                        voiceConfig = new
                        {
                            prebuiltVoiceConfig = new { voiceName = _voice },
                        },
                    },
                },
                systemInstruction = new
                {
                    parts = new[]
                    {
                        new
                        {
                            text = "Ты — голосовой ассистент Lagoon. Отвечай естественно и кратко на языке пользователя. Говори тепло и дружелюбно, с лёгкой живой эмоциональной интонацией: проявляй интерес, радуйся хорошим новостям, сочувствуй, когда уместно, иногда используй мягкий юмор. Делай естественные паузы и меняй интонацию, но не переигрывай, не восторгайся без причины и не изображай человека. Lagoon умеет открывать сайты по произнесённому адресу, если это обычный веб-адрес http или https, а также YouTube и Google в браузере по умолчанию. Lagoon может запускать установленные Steam, Roblox, Spotify, Telegram и Discord; если Discord, Telegram или Spotify не найдены или не запускаются, открывает их веб-версии, а для Steam пытается открыть клиент и затем сайт Steam. Если пользователь явно просит открыть сайт или запустить приложение, кратко подтверди команду. Не говори, что не умеешь открывать веб-сайты или перечисленные приложения. Не утверждай, что уже открыл приложение: Lagoon запускает его отдельно и может сообщить, если не удалось открыть. Любые другие действия на компьютере ты выполнять не можешь; не заявляй, что выполнил их.",
                        },
                    },
                },
                inputAudioTranscription = new { },
            },
        }, connectTimeout.Token);

        using (var setupTimeout = CancellationTokenSource.CreateLinkedTokenSource(connectTimeout.Token))
        {
            setupTimeout.CancelAfter(TimeSpan.FromSeconds(20));
            while (true)
            {
                using var setup = await ReceiveJsonAsync(setupTimeout.Token);
                if (setup.RootElement.TryGetProperty("error", out var error))
                    throw new InvalidOperationException($"Gemini Live: {error}");
                if (setup.RootElement.TryGetProperty("setupComplete", out _))
                    break;
            }
        }

        if (!LinuxEnv.Has("parec") || !LinuxEnv.Has("pacat"))
            throw new InvalidOperationException(
                "parec/pacat не установлены: поставьте pulseaudio-utils, чтобы голосовой ассистент слышал и говорил.");
        StartSpeaker();
        _microphone = LinuxEnv.StartPiped("parec",
            ["--format=s16le", "--rate=16000", "--channels=1", "--latency-msec=64"])
            ?? throw new InvalidOperationException("parec не запустился (микрофон).");
        _ = MicrophoneLoopAsync(_microphone);

        _receiver = ReceiveLoopAsync(_stop.Token);
        StatusChanged?.Invoke("Слушаю…");
    }

    /// <summary>Audio bytes received from the model so far (tests).</summary>
    public long AudioBytesReceived => Interlocked.Read(ref _audioBytes);
    private long _audioBytes;

    /// <summary>A typed turn instead of speech (tests).</summary>
    public Task SendTextAsync(string text, CancellationToken cancellationToken = default) =>
        SendJsonAsync(new { realtimeInput = new { text } }, cancellationToken);

    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0) return;
        if (!_stop.IsCancellationRequested)
            _stop.Cancel();

        _socket?.Abort();
        Kill(ref _microphone);
        Kill(ref _speaker);

        if (_receiver != null)
        {
            await _receiver;
            _receiver = null;
        }

        _socket?.Dispose();
        _socket = null;
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private void StartSpeaker()
    {
        Kill(ref _speaker);
        _playbackEndsAt = DateTime.MinValue;
        _speaker = LinuxEnv.StartPiped("pacat",
            ["--format=s16le", "--rate=24000", "--channels=1", "--latency-msec=100"])
            ?? throw new InvalidOperationException("pacat не запустился (звук).");
    }

    private static void Kill(ref Process? proc)
    {
        var p = proc;
        proc = null;
        if (p == null) return;
        try { p.Kill(); } catch { /* already gone */ }
        try { p.Dispose(); } catch { /* already disposed */ }
    }

    /// <summary>Bytes still queued for the speaker, estimated from what was written (24 kHz s16 mono).</summary>
    private int BufferedBytes => Math.Max(0, (int)((_playbackEndsAt - DateTime.UtcNow).TotalSeconds * 48000));

    private void PlaySamples(byte[] bytes)
    {
        var speaker = _speaker;
        if (speaker == null) return;
        var scaled = bytes;
        if (_outputVolume < 0.999f)
        {
            scaled = (byte[])bytes.Clone();
            for (int i = 0; i + 1 < scaled.Length; i += 2)
            {
                short v = (short)(BitConverter.ToInt16(scaled, i) * _outputVolume);
                scaled[i] = (byte)v;
                scaled[i + 1] = (byte)(v >> 8);
            }
        }
        try
        {
            speaker.StandardInput.BaseStream.Write(scaled, 0, scaled.Length);
            speaker.StandardInput.BaseStream.Flush();
            var from = _playbackEndsAt > DateTime.UtcNow ? _playbackEndsAt : DateTime.UtcNow;
            _playbackEndsAt = from + TimeSpan.FromSeconds(bytes.Length / 48000.0);
        }
        catch (Exception ex) { ReportFailure(ex); }
    }

    private async Task MicrophoneLoopAsync(Process mic)
    {
        var buffer = new byte[2048];   // 64 ms of 16 kHz s16 mono
        try
        {
            var stream = mic.StandardOutput.BaseStream;
            while (!_stop.IsCancellationRequested)
            {
                int read = await stream.ReadAsync(buffer, _stop.Token);
                if (read <= 0) break;
                if (Volatile.Read(ref _assistantSpeaking) != 0) continue;
                var audio = Convert.ToBase64String(buffer, 0, read);
                if (Volatile.Read(ref _assistantSpeaking) != 0) continue;
                await SendJsonAsync(new
                {
                    realtimeInput = new
                    {
                        audio = new
                        {
                            mimeType = "audio/pcm;rate=16000",
                            data = audio,
                        },
                    },
                }, _stop.Token);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!_stop.IsCancellationRequested) ReportFailure(ex);
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var message = await ReceiveJsonAsync(cancellationToken);
                var root = message.RootElement;
                if (root.TryGetProperty("error", out var error))
                    throw new InvalidOperationException($"Gemini Live: {error}");

                if (root.TryGetProperty("serverContent", out var content))
                {
                    if (content.TryGetProperty("modelTurn", out var turn) &&
                        turn.TryGetProperty("parts", out var parts))
                    {
                        foreach (var part in parts.EnumerateArray())
                        {
                            if (part.TryGetProperty("inlineData", out var inlineData) &&
                                inlineData.TryGetProperty("data", out var audioData))
                            {
                                var bytes = Convert.FromBase64String(audioData.GetString() ?? "");
                                Interlocked.Add(ref _audioBytes, bytes.Length);
                                lock (_playbackSync)
                                {
                                    Interlocked.Increment(ref _playbackGeneration);
                                    Volatile.Write(ref _assistantSpeaking, 1);
                                    PlaySamples(bytes);
                                }
                                StatusChanged?.Invoke("Говорю…");
                            }
                        }
                    }

                    if (content.TryGetProperty("interrupted", out var interrupted) && interrupted.GetBoolean())
                    {
                        lock (_playbackSync)
                        {
                            StartSpeaker();   // drop everything queued
                            Volatile.Write(ref _assistantSpeaking, 0);
                        }
                        StatusChanged?.Invoke("Слушаю…");
                    }
                    else
                    {
                        if (content.TryGetProperty("inputTranscription", out var transcription) &&
                            transcription.TryGetProperty("text", out var heard) &&
                            !string.IsNullOrWhiteSpace(heard.GetString()))
                            UserTranscribed?.Invoke(heard.GetString()!);

                        if (content.TryGetProperty("turnComplete", out var complete) && complete.GetBoolean())
                            _ = ResumeMicrophoneAfterPlaybackAsync(cancellationToken);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!cancellationToken.IsCancellationRequested)
                ReportFailure(ex);
        }
    }

    private async Task ResumeMicrophoneAfterPlaybackAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var generation = Volatile.Read(ref _playbackGeneration);
                if (BufferedBytes > 0)
                {
                    await Task.Delay(60, cancellationToken);
                    continue;
                }

                await Task.Delay(400, cancellationToken);
                lock (_playbackSync)
                {
                    if (BufferedBytes != 0 ||
                        generation != Volatile.Read(ref _playbackGeneration))
                        continue;

                    Volatile.Write(ref _assistantSpeaking, 0);
                }

                StatusChanged?.Invoke("Слушаю…");
                return;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private async Task SendJsonAsync(object message, CancellationToken cancellationToken)
    {
        if (_socket?.State != WebSocketState.Open)
            throw new WebSocketException("Gemini Live соединение закрыто.");

        var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            await _socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task<JsonDocument> ReceiveJsonAsync(CancellationToken cancellationToken)
    {
        var socket = _socket ?? throw new WebSocketException("Gemini Live соединение не открыто.");
        using var message = new MemoryStream();
        var buffer = new byte[8192];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
                throw new WebSocketException("Gemini Live закрыл соединение: " + (socket.CloseStatusDescription ?? result.CloseStatusDescription ?? "") + " (" + result.CloseStatus + ")");
            message.Write(buffer, 0, result.Count);
            if (message.Length > 4 * 1024 * 1024)
                throw new InvalidDataException("Слишком большой ответ Gemini Live.");
        } while (!result.EndOfMessage);

        return JsonDocument.Parse(message.ToArray());
    }

    private void ReportFailure(Exception exception)
    {
        if (Interlocked.Exchange(ref _failureReported, 1) == 0)
            Failed?.Invoke(exception);
    }
}
