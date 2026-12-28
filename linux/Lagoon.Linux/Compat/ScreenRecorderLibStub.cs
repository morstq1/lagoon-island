#if DEBUG
// ScreenRecorderLib (Windows Graphics Capture) на Linux нет. Для debug-съёмок
// (--review/--tiktok) тот же API поверх ffmpeg x11grab: весь экран, H.264.
// Окно-источник и аппаратный энкодер игнорируются честно: пишется экран целиком.
using System.Diagnostics;

namespace ScreenRecorderLib
{
    public enum RecorderMode { Video, Slideshow }
    public enum RecorderStatus { Idle, Recording, Paused, Finishing }
    public enum H264BitrateControlMode { CBR, VBR, Quality }
    public enum H264Profile { Baseline, Main, High }

    public class RecordingSourceBase { public bool IsCursorCaptureEnabled { get; set; } }
    public class WindowRecordingSource : RecordingSourceBase
    {
        public WindowRecordingSource(IntPtr hwnd) { }
    }
    public class DisplayRecordingSource : RecordingSourceBase
    {
        public const string MainMonitor = "MainMonitor";
        public DisplayRecordingSource(string device) { }
    }
    public class SourceOptions
    {
        public List<RecordingSourceBase> RecordingSources { get; set; } = new();
    }
    public class AudioOptions { public bool IsAudioEnabled { get; set; } }
    public class OutputOptions { public RecorderMode RecorderMode { get; set; } }
    public class H264VideoEncoder
    {
        public H264BitrateControlMode BitrateMode { get; set; }
        public H264Profile EncoderProfile { get; set; }
    }
    public class VideoEncoderOptions
    {
        public int Framerate { get; set; } = 30;
        public bool IsFixedFramerate { get; set; }
        public bool IsHardwareEncodingEnabled { get; set; }
        public int Bitrate { get; set; }
        public H264VideoEncoder? Encoder { get; set; }
    }
    public class MouseOptions { public bool IsMousePointerEnabled { get; set; } }
    public class RecorderOptions
    {
        public SourceOptions? SourceOptions { get; set; }
        public AudioOptions? AudioOptions { get; set; }
        public OutputOptions? OutputOptions { get; set; }
        public VideoEncoderOptions? VideoEncoderOptions { get; set; }
        public MouseOptions? MouseOptions { get; set; }
    }

    public class StatusChangedEventArgs : EventArgs { public RecorderStatus Status { get; set; } }
    public class RecordingCompleteEventArgs : EventArgs { public string FilePath { get; set; } = ""; }
    public class RecordingFailedEventArgs : EventArgs { public string Error { get; set; } = ""; }

    public class Recorder
    {
        private readonly RecorderOptions _options;
        private Process? _ffmpeg;
        private string _path = "";

        public event EventHandler<StatusChangedEventArgs>? OnStatusChanged;
        public event EventHandler<RecordingCompleteEventArgs>? OnRecordingComplete;
        public event EventHandler<RecordingFailedEventArgs>? OnRecordingFailed;

        private Recorder(RecorderOptions options) => _options = options;
        public static Recorder CreateRecorder(RecorderOptions options) => new(options);

        public void Record(string path)
        {
            _path = path;
            var display = Environment.GetEnvironmentVariable("DISPLAY") ?? ":0";
            int fps = Math.Max(1, _options.VideoEncoderOptions?.Framerate ?? 30);
            try
            {
                _ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg",
                    $"-y -f x11grab -framerate {fps} -i {display} -c:v libx264 -pix_fmt yuv420p \"{path}\"")
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                });
                if (_ffmpeg == null) throw new InvalidOperationException("ffmpeg не запустился");
                OnStatusChanged?.Invoke(this, new StatusChangedEventArgs { Status = RecorderStatus.Recording });
            }
            catch (Exception e)
            {
                OnRecordingFailed?.Invoke(this, new RecordingFailedEventArgs { Error = e.Message });
            }
        }

        public void Stop()
        {
            try
            {
                if (_ffmpeg is { HasExited: false })
                {
                    _ffmpeg.StandardInput.WriteLine("q");
                    if (!_ffmpeg.WaitForExit(5000)) _ffmpeg.Kill();
                }
                OnRecordingComplete?.Invoke(this, new RecordingCompleteEventArgs { FilePath = _path });
            }
            catch (Exception e)
            {
                OnRecordingFailed?.Invoke(this, new RecordingFailedEventArgs { Error = e.Message });
            }
        }
    }
}
#endif
