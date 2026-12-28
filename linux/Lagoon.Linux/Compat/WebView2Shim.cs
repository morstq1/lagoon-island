// Linux-замена WebView2: тот же API-фасад поверх WebKitGTK (пакет WebView.Avalonia),
// чтобы MainWindow.Chat/MusicPlayer/SmartHome портировались без переписывания логики.
// Честные отличия от Windows WebView2:
//  - DownloadStarting не перехватывается (WebKitGTK качает сам) — событие не поднимается;
//  - IsDocumentPlayingAudio всегда false (WebKitGTK не отдаёт это наружу);
//  - PermissionRequested/ProcessFailed/LaunchingExternalUriScheme не поднимаются;
//  - CookieManager пуст (куки живут внутри WebKitGTK, наружу не отдаются);
//  - скрипт AddScriptToExecuteOnDocumentCreatedAsync вводится после загрузки страницы,
//    а не до её скриптов; chrome.webview.postMessage эмулируется шимом ниже.
// Если на машине нет WebKitGTK, контрол останется пустым, остров не падает.
using AvaloniaWebView;

namespace Microsoft.Web.WebView2.Core {

public sealed class CoreWebView2EnvironmentOptions
{
    public CoreWebView2EnvironmentOptions(string? additionalBrowserArguments = null) { }
}

public sealed class CoreWebView2Environment
{
    public static Task<CoreWebView2Environment> CreateAsync(
        string? browserExecutableFolder = null, string? userDataFolder = null,
        CoreWebView2EnvironmentOptions? options = null) =>
        Task.FromResult(new CoreWebView2Environment());
}

public enum CoreWebView2PermissionKind { Microphone, Camera, Geolocation, Notifications, ClipboardRead, OtherSensors, FileReadWrite }
public enum CoreWebView2PermissionState { Default, Allow, Deny }
public enum CoreWebView2ProcessFailedKind { BrowserProcessExited, RenderProcessExited, RenderProcessUnresponsive, FrameRenderProcessExited, UtilityProcessExited, SandboxHelperProcessExited, GpuProcessExited, PpapiPluginProcessExited, PpapiBrokerProcessExited, UnknownProcessExited }

public sealed class CoreWebView2NavigationStartingEventArgs : EventArgs
{
    public string Uri { get; init; } = "";
    public bool Cancel { get; set; }
}

public sealed class CoreWebView2NavigationCompletedEventArgs : EventArgs
{
    public bool IsSuccess { get; init; } = true;
}

public sealed class CoreWebView2NewWindowRequestedEventArgs : EventArgs
{
    public string Uri { get; init; } = "";
    public bool Handled { get; set; }
}

public sealed class CoreWebView2DownloadStartingEventArgs : EventArgs
{
    public string? ResultFilePath { get; init; }
    public bool Cancel { get; set; }
}

public sealed class CoreWebView2WebMessageReceivedEventArgs : EventArgs
{
    public string Source { get; init; } = "";
    public string? Message { get; init; }
    public string TryGetWebMessageAsString() => Message ?? "";
}

public sealed class CoreWebView2PermissionRequestedEventArgs : EventArgs
{
    public CoreWebView2PermissionKind PermissionKind { get; init; }
    public CoreWebView2PermissionState State { get; set; }
}

public sealed class CoreWebView2ProcessFailedEventArgs : EventArgs
{
    public CoreWebView2ProcessFailedKind ProcessFailedKind { get; init; }
}

public sealed class CoreWebView2LaunchingExternalUriSchemeEventArgs : EventArgs
{
    public string Uri { get; init; } = "";
    public bool Cancel { get; set; }
}

public sealed class CoreWebView2Settings
{
    public bool AreDevToolsEnabled { get; set; }
    public bool IsPasswordAutosaveEnabled { get; set; }
    public bool AreHostObjectsAllowed { get; set; }
    public bool IsStatusBarEnabled { get; set; }
    public bool IsWebMessageEnabled { get; set; } = true;
}

public sealed class CoreWebView2Cookie
{
    public string Name { get; init; } = "";
    public bool IsSession { get; init; }
    public DateTime Expires { get; init; }
}

public sealed class CoreWebView2CookieManager
{
    public Task<IReadOnlyList<CoreWebView2Cookie>> GetCookiesAsync(string uri) =>
        Task.FromResult<IReadOnlyList<CoreWebView2Cookie>>([]);
}

/// <summary>Фасад CoreWebView2 поверх AvaloniaWebView.WebView (WebKitGTK).</summary>
public sealed class CoreWebView2
{
    private readonly WebView _view;
    private readonly List<string> _documentScripts = [];

    internal CoreWebView2(WebView view)
    {
        _view = view;
        _view.NavigationStarting += (_, e) =>
        {
            var args = new CoreWebView2NavigationStartingEventArgs { Uri = e.Url?.ToString() ?? "" };
            NavigationStarting?.Invoke(this, args);
            if (args.Cancel) e.Cancel = true;
        };
        _view.NavigationCompleted += async (_, e) =>
        {
            foreach (var script in _documentScripts)
            {
                try { await _view.ExecuteScriptAsync(script); } catch { /* страница могла уйти */ }
            }
            SourceChanged?.Invoke(this, EventArgs.Empty);
            NavigationCompleted?.Invoke(this, new CoreWebView2NavigationCompletedEventArgs());
        };
        _view.WebViewNewWindowRequested += (_, e) =>
        {
            var args = new CoreWebView2NewWindowRequestedEventArgs { Uri = e.Url?.ToString() ?? "" };
            NewWindowRequested?.Invoke(this, args);
            if (args.Handled) e.UrlLoadingStrategy = WebViewCore.Enums.UrlRequestStrategy.CancelLoad;
        };
        _view.WebMessageReceived += (_, e) =>
            WebMessageReceived?.Invoke(this, new CoreWebView2WebMessageReceivedEventArgs
            {
                Source = e.Source?.ToString() ?? Source,
                Message = e.Message,
            });
    }

    public CoreWebView2Settings Settings { get; } = new();
    public CoreWebView2CookieManager CookieManager { get; } = new();
    public string Source => _view.Url?.ToString() ?? "about:blank";
    public bool CanGoBack => _view.IsCanGoBack;
    public bool CanGoForward => _view.IsCanGoForward;
    public bool IsDocumentPlayingAudio => false;   // WebKitGTK не отдаёт; честно false
    public uint BrowserProcessId => 0;

    public event EventHandler<CoreWebView2NavigationStartingEventArgs>? NavigationStarting;
    public event EventHandler<CoreWebView2NavigationCompletedEventArgs>? NavigationCompleted;
    public event EventHandler<CoreWebView2NewWindowRequestedEventArgs>? NewWindowRequested;
    public event EventHandler<CoreWebView2DownloadStartingEventArgs>? DownloadStarting;
    public event EventHandler<CoreWebView2WebMessageReceivedEventArgs>? WebMessageReceived;
    public event EventHandler<CoreWebView2PermissionRequestedEventArgs>? PermissionRequested;
    public event EventHandler<CoreWebView2ProcessFailedEventArgs>? ProcessFailed;
    public event EventHandler<CoreWebView2LaunchingExternalUriSchemeEventArgs>? LaunchingExternalUriScheme;
    public event EventHandler? SourceChanged;
    public event EventHandler? IsDocumentPlayingAudioChanged;

    public void Navigate(string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var u)) _view.Url = u;
    }

    public void Reload() => _view.Reload();
    public void GoBack() => _view.GoBack();
    public void GoForward() => _view.GoForward();

    public async Task<string> ExecuteScriptAsync(string script) =>
        await _view.ExecuteScriptAsync(script) ?? "null";

    public Task AddScriptToExecuteOnDocumentCreatedAsync(string script)
    {
        // эмуляция chrome.webview.postMessage для скриптов острова
        _documentScripts.Add(
            "window.chrome=window.chrome||{};chrome.webview=chrome.webview||{postMessage:function(m){" +
            "try{window.webkit.messageHandlers.webview.postMessage(m)}catch(_){}}};" + script);
        return Task.CompletedTask;
    }
}

}

namespace Microsoft.Web.WebView2.Wpf
{
    using Microsoft.Web.WebView2.Core;

    /// <summary>Замена WebView2CompositionControl: WebKitGTK-контрол внутри, тот же фасад снаружи.
    /// AvaloniaWebView.WebView запечатан, поэтому композиция, а не наследование.</summary>
    public class WebView2CompositionControl : Avalonia.Controls.Decorator
    {
        private static bool _builderReady;
        private readonly AvaloniaWebView.WebView _inner;
        private CoreWebView2? _core;

        public WebView2CompositionControl()
        {
            // WebKitGTK starts at the first web control (chat/music/smart home),
            // not at island startup: the pill needs no browser engine.
            // Without libwebkit2gtk the control stays honestly empty, no crash.
            if (!_builderReady)
            {
                _builderReady = true;
                try { AvaloniaWebView.AvaloniaWebViewBuilder.Initialize(default); } catch { }
            }
            _inner = new AvaloniaWebView.WebView();
            Child = _inner;
        }

        public CoreWebView2? CoreWebView2 => _core;
        public double ZoomFactor { get; set; } = 1;

        public void Dispose()
        {
            Child = null;
            // AvaloniaWebView.WebView не IDisposable: просто отцепляем
        }

        public Task EnsureCoreWebView2Async(CoreWebView2Environment? environment = null)
        {
            _core ??= new CoreWebView2(_inner);
            return Task.CompletedTask;
        }
    }
}
