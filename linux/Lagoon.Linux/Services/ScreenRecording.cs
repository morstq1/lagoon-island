using System.Diagnostics;
using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Records the screen to MP4 with system sound and/or microphone:
/// gpu-screen-recorder when present (Wayland+X11, hardware encode),
/// wf-recorder on wlroots Wayland, ffmpeg x11grab+pulse on X11.
/// Stop sends SIGINT so the file is finalised properly.
/// </summary>
public sealed class ScreenRecording
{
    private Process? _proc;
    private string _path = "";

    public bool IsRecording { get; private set; }
    public DateTime StartedAt { get; private set; }

    /// <summary>Path of the finished file, or null + error text.</summary>
    public event Action<string?, string?>? Finished;

    public static string VideosFolder
    {
        get
        {
            var dir = Path.Combine(LinuxEnv.VideosDir, "Lagoon");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public string? Hint => Tool() == null
        ? L.T("Нечем записывать экран: поставьте gpu-screen-recorder, wf-recorder (Wayland) или ffmpeg (X11).")
        : null;

    private static string? Tool() =>
        LinuxEnv.FirstOf("gpu-screen-recorder", "wf-recorder", "ffmpeg");

    public void Start(bool systemAudio, bool microphone)
    {
        if (IsRecording) return;
        var tool = Tool();
        if (tool == null)
        {
            Finished?.Invoke(null, Hint);
            return;
        }
        _path = Path.Combine(VideosFolder, L.T("Запись экрана") + DateTime.Now.ToString(" yyyy-MM-dd HH-mm-ss") + ".mp4");
        var args = tool switch
        {
            "gpu-screen-recorder" => GsrArgs(systemAudio, microphone),
            "wf-recorder" => WfArgs(systemAudio, microphone),
            _ => FfmpegArgs(systemAudio, microphone),
        };
        _proc = LinuxEnv.StartDetached(tool, args);
        if (_proc == null)
        {
            Finished?.Invoke(null, L.F("Не удалось запустить {0}.", tool));
            return;
        }
        StartedAt = DateTime.Now;
        IsRecording = true;
        var proc = _proc;
        _ = Task.Run(() =>
        {
            proc.WaitForExit();
            bool ok = File.Exists(_path) && new FileInfo(_path).Length > 0;
            IsRecording = false;
            Finished?.Invoke(ok ? _path : null,
                ok ? null : L.F("{0} не записал файл (код {1}).", tool, proc.ExitCode));
        });
    }

    private List<string> GsrArgs(bool systemAudio, bool microphone)
    {
        var args = new List<string> { "-w", "screen", "-f", "60", "-o", _path };
        var audio = new List<string>();
        if (systemAudio) audio.Add("default_output");
        if (microphone) audio.Add("default_input");
        if (audio.Count > 0) { args.Add("-a"); args.Add(string.Join("|", audio)); }
        return args;
    }

    private List<string> WfArgs(bool systemAudio, bool microphone)
    {
        var args = new List<string> { "-f", _path, "-c", "libx264", "-r", "60" };
        if (systemAudio || microphone)
        {
            args.Add("-a");
            if (microphone && !systemAudio && LinuxEnv.Has("pactl"))
            {
                var src = LinuxEnv.Run("pactl", ["get-default-source"], 3000).Out.Trim();
                if (src.Length > 0) args.Add(src);
            }
        }
        return args;
    }

    private List<string> FfmpegArgs(bool systemAudio, bool microphone)
    {
        var display = Environment.GetEnvironmentVariable("DISPLAY") ?? ":0";
        var args = new List<string>
        {
            "-y", "-f", "x11grab", "-framerate", "60", "-i", display,
        };
        if (systemAudio)
        {
            var sink = LinuxEnv.Has("pactl")
                ? LinuxEnv.Run("pactl", ["get-default-sink"], 3000).Out.Trim() : "";
            args.AddRange(["-f", "pulse", "-i", sink.Length > 0 ? sink + ".monitor" : "default"]);
        }
        if (microphone) args.AddRange(["-f", "pulse", "-i", "default"]);
        args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-pix_fmt", "yuv420p"]);
        if (systemAudio || microphone) args.AddRange(["-c:a", "aac"]);
        args.Add(_path);
        return args;
    }

    public void Stop()
    {
        if (!IsRecording || _proc == null) return;
        LinuxEnv.Signal(_proc.Id, LinuxEnv.SigInt);
    }
}
