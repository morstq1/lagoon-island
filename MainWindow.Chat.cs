using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Lagoon;

/// <summary>Chat tab: Claude / Gemini / DeepSeek in an embedded browser (sign in once, no API keys).</summary>
public partial class MainWindow
{
    private WebView2CompositionControl? _chat;
    private DateTime _chatTypedAt, _chatSentAt;

    /// <summary>What the chat buddy is doing: typing along, thinking after you send, or just sitting.</summary>
    private Views.CharacterMood ChatBuddyMood()
    {
        var now = DateTime.Now;
        if (now - _chatTypedAt < TimeSpan.FromMilliseconds(700)) return Views.CharacterMood.Typing;
        if (now - _chatSentAt < TimeSpan.FromSeconds(6)) return Views.CharacterMood.Think;
        return Views.CharacterMood.Idle;
    }
    private bool _chatStarting;
    private bool _chatHostHooked;
    private DateTime _chatSeenAt = DateTime.Now;
    private readonly System.Windows.Threading.DispatcherTimer _chatIdleTimer = new() { Interval = TimeSpan.FromMinutes(1) };

    /// <summary>
    /// The embedded browser takes several hundred MB. After 5 minutes away from the chat it is closed
    /// (the login stays: cookies are on disk) and opens again the next time you look at the chat.
    /// </summary>
    private void ReleaseIdleChat()
    {
        if (_chat == null || _chatStarting) return;
        if (_mode == Mode.Expanded && TabChat.IsChecked == true) { _chatSeenAt = DateTime.Now; return; }
        if (DateTime.Now - _chatSeenAt < TimeSpan.FromMinutes(5)) return;
        var chat = _chat;
        _chat = null;
        try
        {
            ChatHost.Children.Remove(chat);
            chat.Dispose();
        }
        catch (Exception ex) { Services.Log.Write("chat: dispose: " + ex.GetType().Name + ": " + ex.Message); }
        ChatPlaceholder.Visibility = Visibility.Visible;
        _chatIdleTimer.Stop();
        RequestMemoryTrimSoon();   // the browser peak is over: hand its pages back once folded
    }

    public sealed record ChatProvider(string Id, string Name, string Hint, string Url);

    /// <summary>The AI chats the island can show (their own websites, with your own account). "Свой ИИ" is the island's own: no website, a direct API call to the user's own endpoint.</summary>
    private static readonly ChatProvider[] ChatProviders =
    [
        new("lagoon", "Lagoon AI", "GPT-6.2 Sol", ""),
        new("custom", "Свой ИИ", "Свой API", ""),
        new("chatgpt", "ChatGPT", "OpenAI", "https://chatgpt.com/"),
        new("claude", "Claude", "Anthropic", "https://claude.ai/new"),
        new("gemini", "Gemini", "Google", "https://gemini.google.com/app"),
        new("deepseek", "DeepSeek", "DeepSeek", "https://chat.deepseek.com/"),
        new("grok", "Grok", "xAI", "https://grok.com/"),
        new("perplexity", "Perplexity", "Perplexity AI", "https://www.perplexity.ai/"),
        new("copilot", "Copilot", "Microsoft", "https://copilot.microsoft.com/"),
        new("mistral", "Le Chat", "Mistral AI", "https://chat.mistral.ai/chat"),
    ];

    private static readonly string[] GeminiVoices = ["Kore", "Puck", "Charon", "Fenrir", "Aoede"];

    private static ChatProvider ProviderOf(string id) => ChatProviders.FirstOrDefault(p => p.Id == id) ?? ChatProviders.First(p => p.Id == "gemini");
    private static string ChatUrl(string provider) => ProviderOf(provider).Url;

    // sign-in pages that must stay inside the chat instead of opening the normal browser
    private static readonly string[] ChatHosts =
    [
        "claude.ai", "anthropic.com", "accounts.google.com", "gemini.google.com", "deepseek.com", "appleid.apple.com",
        "chatgpt.com", "openai.com", "grok.com", "x.ai", "perplexity.ai", "copilot.microsoft.com",
        "login.live.com", "login.microsoftonline.com", "account.live.com", "mistral.ai",
    ];

    private bool IsIslandChat => SelectedProvider is "custom" or "lagoon";
    private string SelectedProvider => (ChatProviderBox.SelectedItem as ChatProvider)?.Id ?? _settings.ChatProvider;

    private void FillChatProviders()
    {
        if (ChatProviderBox.Items.Count > 0) return;
        if (_settings.ChatProvider == "morstq") { _settings.ChatProvider = "custom"; _settings.Save(); }   // the old "Morstq AI" id is now "Свой ИИ"
        _chatProvidersLoading = true;
        ChatProvider? sel = null, gemini = null;
        foreach (var p in ChatProviders)
        {
            var cp = new ChatProvider(p.Id, L.T(p.Name), L.T(p.Hint), p.Url);
            ChatProviderBox.Items.Add(cp);
            if (cp.Id == _settings.ChatProvider) sel = cp;
            if (cp.Id == "gemini") gemini = cp;
        }
        ChatProviderBox.SelectedItem = sel ?? gemini;
        _chatProvidersLoading = false;

        if (!GeminiVoices.Contains(_settings.GeminiVoice)) _settings.GeminiVoice = GeminiVoices[0];
        VoiceNameButton.Content = _settings.GeminiVoice + "  \u25BE";
    }
    private bool _chatProvidersLoading;

    /// <summary>The voices, in a menu of its own (a separate pop-up: nothing in the chat header can cut it off).</summary>
    private void VoiceName_Click(object sender, RoutedEventArgs e)
    {
        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = VoiceNameButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };
        foreach (var voice in GeminiVoices)
        {
            var item = new System.Windows.Controls.MenuItem { Header = voice, IsCheckable = true, IsChecked = voice == _settings.GeminiVoice };
            item.Click += (_, _) =>
            {
                _settings.GeminiVoice = voice;
                _settings.Save();
                VoiceNameButton.Content = voice + "  \u25BE";
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task EnsureChatAsync()
    {
        _chatSeenAt = DateTime.Now;
        if (IsIslandChat) { ShowCustomChat(); return; }
        if (_chat != null || _chatStarting) return;
        _chatStarting = true;
        if (!_chatIdleTimer.IsEnabled)
        {
            _chatIdleTimer.Tick -= ChatIdleTick;
            _chatIdleTimer.Tick += ChatIdleTick;
            _chatIdleTimer.Start();
        }

        FillChatProviders();
        ApplyChatSize();

        try
        {
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon", "WebView2");
            // Google's "device bound sessions" tie a login to a hardware key that embedded browsers
            // can't always re-prove after a restart - which looks like being logged out. Plain cookies instead.
            var options = new CoreWebView2EnvironmentOptions(
                "--disable-features=DeviceBoundSessions,EnableBoundSessionCredentials,DeviceBoundSessionsRefreshQuota");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir, options);

            // composition control renders inside our transparent window (the classic one can't)
            _chat = new WebView2CompositionControl { Visibility = Visibility.Hidden };
            ChatHost.Children.Add(_chat);
            if (!_chatHostHooked)
            {
                _chatHostHooked = true;
                ChatHost.SizeChanged += (_, _) =>
                    ChatHost.Clip = new RectangleGeometry(new Rect(0, 0, ChatHost.ActualWidth, ChatHost.ActualHeight), 19, 19);
            }

            await _chat.EnsureCoreWebView2Async(env);
            var core = _chat.CoreWebView2;
            // a web page must never open the microphone/camera by itself (antivirus rightly
            // flags it, and the island's own voice button is the explicit way): deny outright
            core.PermissionRequested += (_, e) =>
            {
            if (e.PermissionKind is Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Microphone
            or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Camera
            or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Geolocation
            or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Notifications
            or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.ClipboardRead)
            e.State = Microsoft.Web.WebView2.Core.CoreWebView2PermissionState.Deny;
            };
            // tell the island when you type (only that a key was pressed - never what)
            await core.AddScriptToExecuteOnDocumentCreatedAsync(
                "addEventListener('keydown',e=>{try{chrome.webview.postMessage(e.key==='Enter'&&!e.shiftKey?'enter':'key')}catch(_){}},true);");
            core.WebMessageReceived += (_, e) =>
            {
                string? m = null;
                try { m = e.TryGetWebMessageAsString(); } catch { /* not a text message */ }
                if (!Services.SafeShell.IsOnHost(e.Source, ChatHosts)) return;   // only from the chat sites
                if (m == "enter") _chatSentAt = DateTime.Now;
                else if (m == "key") _chatTypedAt = DateTime.Now;
            };
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;   // the chat window is not a password manager
            // a page in the chat can't drop a program, script or shortcut onto the PC
            core.DownloadStarting += (_, e) =>
            {
                var name = System.IO.Path.GetFileName(e.ResultFilePath ?? "").ToLowerInvariant();
                string[] risky = [".exe", ".msi", ".msix", ".appx", ".bat", ".cmd", ".com", ".scr", ".pif", ".ps1", ".psm1", ".vbs", ".vbe",
                                  ".js", ".jse", ".wsf", ".wsh", ".hta", ".lnk", ".url", ".reg", ".jar", ".dll", ".cpl", ".msc", ".iso", ".img", ".vhd", ".vhdx"];
                if (risky.Any(x => name.EndsWith(x)))
                {
                    e.Cancel = true;
                    Dispatcher.BeginInvoke(() => ShowToast("\uE72E", L.T("Загрузка заблокирована"), L.F("Чат пытался скачать «{0}» — программы из чата не скачиваются", name)));
                }
            };
            core.Settings.AreHostObjectsAllowed = false;
            // never let a page start a program through a custom protocol (ms-..., file:, etc.)
            core.NavigationStarting += (_, e) =>
            {
                var u = e.Uri ?? "";
                if (!(u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                      || u.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || u.StartsWith("data:", StringComparison.OrdinalIgnoreCase)))
                    e.Cancel = true;
            };
            core.Settings.IsStatusBarEnabled = false;
            core.NewWindowRequested += (_, e) =>
            {
                var uri = e.Uri ?? "";
                if (Services.SafeShell.IsOnHost(uri, ChatHosts)) return; // sign-in popup stays inside
                e.Handled = true;
                Services.SafeShell.OpenUrl(uri);                          // other links: the normal browser, web pages only
            };
            core.NavigationCompleted += async (_, _) =>
            {
                if (Environment.GetCommandLineArgs().Contains("--cookie-debug"))
                {
                    try
                    {
                        var cookies = await core.CookieManager.GetCookiesAsync(core.Source);
                        Services.Log.Write($"cookies for {new Uri(core.Source).Host}: " + string.Join(", ",
                            cookies.Select(c => $"{c.Name}[{(c.IsSession ? "session" : c.Expires.ToString("MM-dd"))}]")));
                    }
                    catch (Exception ex) { Services.Log.Write("cookie debug: " + ex.Message); }
                }
                ChatPlaceholder.Visibility = Visibility.Collapsed;
                if (_chat.Visibility != Visibility.Visible)
                {
                    _chat.Visibility = Visibility.Visible;
                    Reveal(_chat, 0.97, 0);
                }
            };
            core.Navigate(ChatUrl(_settings.ChatProvider));
        }
        catch (Exception ex)
        {
            _chat = null;
            ChatPlaceholder.Text = L.T("Не удалось открыть чат: ") + ex.Message;
        }
        finally { _chatStarting = false; }
    }

    private void ChatIdleTick(object? sender, EventArgs e) => ReleaseIdleChat();

    /// <summary>
    /// Large chat: sign-up pages with a captcha (Grok…) don't fit the normal size and their
    /// bottom is cut off by the island's edge.
    /// </summary>
    private void ApplyChatSize()
    {
        bool big = _settings.ChatLarge;
        ChatPage.Width = big ? 860 : 640;
        ChatFrame.Height = big ? 660 : 470;
        ChatSizeButton.Content = big ? "\uE73F" : "\uE740";
        ChatSizeButton.ToolTip = big ? L.T("Обычный размер") : L.T("Больше места (для входа и капчи)");
    }

    private void ChatSize_Click(object sender, RoutedEventArgs e)
    {
        _settings.ChatLarge = !_settings.ChatLarge;
        _settings.Save();
        ApplyChatSize();
        Remeasure();
    }

    private void ChatProvider_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _chatProvidersLoading) return;
        var provider = SelectedProvider;
        if (provider == _settings.ChatProvider && provider is not ("custom" or "lagoon") && _chat?.CoreWebView2?.Source.Contains(new Uri(ChatUrl(provider)).Host) == true) return;
        _settings.ChatProvider = provider;
        _settings.Save();
        CustomMessages.Children.Clear();   // each island chat starts from its own history
        Kick(2);
        if (provider is "custom" or "lagoon") { ShowCustomChat(); return; }
        ShowWebChat();
        if (_chat == null) { _ = EnsureChatAsync(); return; }
        _chat.CoreWebView2?.Navigate(ChatUrl(provider));
    }

    // ------------------------------------------------------------------ Свой ИИ

    /// <summary>The conversation with the island's own chat (this run only).</summary>
    private readonly Dictionary<string, List<Services.CustomAi.ChatMessage>> _islandHistories = [];
    private List<Services.CustomAi.ChatMessage> _customHistory => _islandHistories.TryGetValue(SelectedProvider, out var h) ? h : _islandHistories[SelectedProvider] = [];
    private bool _customSending;

    /// <summary>Show the island's own chat instead of the embedded browser.</summary>
    private void ShowCustomChat()
    {
        _chatSeenAt = DateTime.Now;
        ChatHost.Visibility = Visibility.Collapsed;
        CustomChatPanel.Visibility = Visibility.Visible;
        VoiceNameButton.Visibility = Visibility.Collapsed;
        VoiceAssistantButton.Visibility = Visibility.Collapsed;
        ChatReloadButton.Visibility = Visibility.Collapsed;
        ChatOpenExternalButton.Visibility = Visibility.Collapsed;
        if (CustomMessages.Children.Count == 0) ShowCustomWelcome();
        else if (CustomInput.IsVisible) CustomInput.Focus();
    }

    /// <summary>Back to a website chat (the browser stays alive underneath).</summary>
    private void ShowWebChat()
    {
        CustomChatPanel.Visibility = Visibility.Collapsed;
        ChatHost.Visibility = Visibility.Visible;
        VoiceNameButton.Visibility = Visibility.Visible;
        VoiceAssistantButton.Visibility = Visibility.Visible;
        ChatReloadButton.Visibility = Visibility.Visible;
        ChatOpenExternalButton.Visibility = Visibility.Visible;
        if (_chat == null) ChatPlaceholder.Visibility = Visibility.Visible;
    }

    /// <summary>Whether the user's own AI is ready to answer: Base URL, key and model are all filled in.</summary>
    private bool CustomAiConfigured =>
        !string.IsNullOrWhiteSpace(_settings.CustomAiBaseUrl)
        && !string.IsNullOrWhiteSpace(_settings.CustomAiApiKey)
        && !string.IsNullOrWhiteSpace(_settings.CustomAiModel);

    /// <summary>The first thing the island's own chat shows: a hello, and where to fill in the API settings when they are missing.</summary>
    private void ShowCustomWelcome()
    {
        if (CustomMessages.Children.Count == 0)
            AddCustomMessage(SelectedProvider == "lagoon"
                ? L.T("Привет! Это Lagoon AI на GPT-6.2 Sol — работает сразу, без ключей. Спроси о чём-нибудь.")
                : L.T("Привет! Это «Свой ИИ» — чат на твоём собственном API. Спроси о чём-нибудь."), fromUser: false);
        if (SelectedProvider == "custom") ShowCustomSetupHint();
    }

    /// <summary>The setup reminder (once per conversation): what is still missing and a button into Settings.</summary>
    private void ShowCustomSetupHint()
    {
        if (CustomAiConfigured) return;
        foreach (var child in CustomMessages.Children)
            if (child is System.Windows.Controls.Button) return;   // already shown
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(_settings.CustomAiBaseUrl)) missing.Add(L.T("Base URL"));
        if (string.IsNullOrWhiteSpace(_settings.CustomAiApiKey)) missing.Add(L.T("ключ API"));
        if (string.IsNullOrWhiteSpace(_settings.CustomAiModel)) missing.Add(L.T("модель"));
        AddCustomMessage(L.T("Чтобы я отвечал, заполни в Настройках — раздел «ИИ-агенты»: ") + string.Join(", ", missing) + ".", fromUser: false);
        var go = new System.Windows.Controls.Button
        {
            Style = (Style)FindResource("GhostPill"),
            Content = L.T("Настроить свой ИИ"),
            Padding = new Thickness(14, 7, 14, 7),
            Margin = new Thickness(0, 2, 0, 8),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        go.Click += CustomGoToSettings_Click;
        CustomMessages.Children.Add(go);
    }

    /// <summary>Open Settings on the section with the API fields, and put the cursor in the first empty one.</summary>
    private void CustomGoToSettings_Click(object sender, RoutedEventArgs e)
    {
        OpenTab(TabSettings);
        Dispatcher.BeginInvoke(() =>
        {
            for (int i = 0; i < SettingsNav.Children.Count; i++)
                if (SettingsSections.Children[i] is FrameworkElement sec && sec.IsAncestorOf(CustomAiBaseUrlBox))
                    ((System.Windows.Controls.RadioButton)SettingsNav.Children[i]).IsChecked = true;
            if (string.IsNullOrWhiteSpace(_settings.CustomAiBaseUrl)) CustomAiBaseUrlBox.Focus();
            else if (string.IsNullOrWhiteSpace(_settings.CustomAiApiKey)) CustomAiApiKeyBox.Focus();
            else CustomAiModelBox.Focus();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private System.Windows.Controls.TextBlock AddCustomMessage(string text, bool fromUser)
    {
        var tb = new System.Windows.Controls.TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            MaxWidth = 520
        };
        var bubble = new System.Windows.Controls.Border
        {
            Child = tb,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8),
            HorizontalAlignment = fromUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Background = fromUser
                ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x55, 0x2A, 0xAB, 0xEE))
                : new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1)
        };
        CustomMessages.Children.Add(bubble);
        _ = Dispatcher.BeginInvoke(() => CustomScroll.ScrollToBottom(), System.Windows.Threading.DispatcherPriority.Loaded);
        return tb;
    }

    private void CustomInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => _chatTypedAt = DateTime.Now;

    private void CustomInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter && !System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift))
        {
            e.Handled = true;
            _ = SendCustomAsync();
        }
    }

    private void CustomSend_Click(object sender, RoutedEventArgs e) => _ = SendCustomAsync();

    private async Task SendCustomAsync()
    {
        var text = CustomInput.Text.Trim();
        if (text.Length == 0 || _customSending) return;
        if (SelectedProvider == "custom" && !CustomAiConfigured) { ShowCustomWelcome(); return; }
        _customSending = true;
        try
        {
            AddCustomMessage(text, fromUser: true);
            _customHistory.Add(new Services.CustomAi.ChatMessage("user", text));
            CustomInput.Clear();
            _chatSentAt = DateTime.Now;
            var thinking = AddCustomMessage("…", fromUser: false);
            try
            {
                var reply = SelectedProvider == "lagoon"
                    ? await Services.CustomAi.AskLagoonAsync(_customHistory)
                    : await Services.CustomAi.AskAsync(_customHistory, _settings.CustomAiBaseUrl, _settings.CustomAiApiKey, _settings.CustomAiModel);
                _customHistory.Add(new Services.CustomAi.ChatMessage("assistant", reply));
                thinking.Text = reply;
            }
            catch (Exception ex)
            {
                thinking.Text = L.T("Не удалось получить ответ: ") + ex.Message;
            }
            _ = Dispatcher.BeginInvoke(() => CustomScroll.ScrollToBottom(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        finally { _customSending = false; }
    }

    /// <summary>
    /// Close the embedded browser properly so it writes its cookies to disk.
    /// Without this a Windows shutdown kills it mid-flight and recent logins are lost.
    /// </summary>
    private void ShutdownChat()
    {
        var chat = _chat;
        _chat = null;
        if (chat == null) return;
        try
        {
            var browserPid = (int)chat.CoreWebView2.BrowserProcessId;
            ChatHost.Children.Remove(chat);
            chat.Dispose();
            // give the browser process a moment to flush and exit by itself
            using var p = Process.GetProcessById(browserPid);
            p.WaitForExit(2500);
        }
        catch { /* the browser process has already exited */ }
    }

    private void ChatReload_Click(object sender, RoutedEventArgs e)
    {
        if (IsIslandChat) return;   // the island's own chat has no page to reload
        _chat?.CoreWebView2?.Reload();
    }

    private void ChatOpenExternal_Click(object sender, RoutedEventArgs e)
    {
        if (IsIslandChat) return;   // the island's own chat lives only inside the island
        var url = _chat?.CoreWebView2?.Source ?? ChatUrl(_settings.ChatProvider);
        Services.SafeShell.OpenUrl(url);
    }
}
