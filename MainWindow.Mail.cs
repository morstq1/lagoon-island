using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Mail inside the island, in the island's own interface: sign in with an app password,
/// read, reply and write. The island talks straight to the user's own mail server
/// (IMAP/SMTP) — no middleman server of ours, the password is DPAPI-sealed on this PC.
/// </summary>
public partial class MainWindow
{
    private MailClient? _mail;
    private List<MailMessageInfo>? _mailList;
    private string _mailSearch = "";
    private bool _mailBusy;
    private string? _mailError;
    private MailMessageInfo? _mailOpen;
    private string? _mailBody;
    private bool _mailCompose;
    private string _composeTo = "", _composeSubject = "", _composeBody = "";
    private readonly DispatcherTimer _mailTimer = new() { Interval = TimeSpan.FromMinutes(5) };

    private MailAccount CurrentMailAccount() => new()
    {
        Email = _settings.MailEmail,
        ImapHost = _settings.MailImapHost,
        ImapPort = _settings.MailImapPort,
        SmtpHost = _settings.MailSmtpHost,
        SmtpPort = _settings.MailSmtpPort,
        SmtpStartTls = _settings.MailSmtpPort != 465,
    };

    private bool MailSignedIn => _settings.MailEmail.Length > 0 && _settings.MailPassword.Length > 0
                                 && _settings.MailImapHost.Length > 0;

    private void InitMail()
    {
        MailBadge.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenTab(TabMail); };
        _mailTimer.Tick += async (_, _) => await PollMailBadgeAsync();
        _mailTimer.Start();
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(40));   // let the island settle first
            await PollMailBadgeAsync();
        });
    }

    private async Task PollMailBadgeAsync()
    {
        if (!MailSignedIn || !_settings.MailBadge || IsToolRun || _mailBusy) return;
        try
        {
            var client = await EnsureMailAsync();
            int unread = await client.UnreadCountAsync();
            MailBadgeText.Text = unread > 99 ? "99+" : unread.ToString();
            MailBadge.Visibility = unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_mode == Mode.Compact) MorphTo(TargetSize(Mode.Compact));
        }
        catch (Exception ex) { Log.Write("mail: badge " + ex.GetType().Name); }
    }

    private async Task<MailClient> EnsureMailAsync()
    {
        _mail ??= new MailClient();
        await _mail.ConnectAsync(CurrentMailAccount(), _settings.MailPassword, CancellationToken.None);
        return _mail;
    }

    private void DropMail()
    {
        _mail?.Dispose();
        _mail = null;
    }

    // ------------------------------------------------------------------ page

    private void RenderMailPage()
    {
        MailPage.Children.Clear();
        if (!MailSignedIn) { RenderMailSignIn(); Remeasure(); return; }
        if (_mailCompose) { RenderMailCompose(); Remeasure(); return; }
        if (_mailOpen != null) { RenderMailReader(); Remeasure(); return; }

        var head = new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 0, 10) };
        var hs = new StackPanel();
        var titleRow = new DockPanel();
        var who = new TextBlock { Text = _settings.MailEmail, Style = (Style)FindResource("Muted") };
        DockPanel.SetDock(who, Dock.Right);
        titleRow.Children.Add(who);
        titleRow.Children.Add(new TextBlock { Text = L.T("ПОЧТА"), Style = (Style)FindResource("Caption") });
        hs.Children.Add(titleRow);

        var tools = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var compose = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Написать"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0) };
        compose.Click += (_, _) => { _mailCompose = true; _composeTo = _composeSubject = _composeBody = ""; RenderMailPage(); };
        DockPanel.SetDock(compose, Dock.Right);
        tools.Children.Add(compose);
        var refresh = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Обновить"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0) };
        refresh.Click += (_, _) => _ = LoadMailAsync();
        DockPanel.SetDock(refresh, Dock.Right);
        tools.Children.Add(refresh);
        var search = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, Text = _mailSearch, ToolTip = L.T("Поиск по письмам") };
        search.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            _mailSearch = search.Text.Trim();
            _ = LoadMailAsync();
        };
        tools.Children.Add(search);
        hs.Children.Add(tools);
        head.Child = hs;
        MailPage.Children.Add(head);

        if (_mailError != null)
            MailPage.Children.Add(new Border
            {
                Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 0, 10),
                Child = new TextBlock { Text = _mailError, Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap },
            });

        if (_mailList == null)
        {
            MailPage.Children.Add(new TextBlock
            {
                Text = _mailBusy ? L.T("Загружаю письма…") : L.T("Нажмите «Обновить», чтобы загрузить письма."),
                Style = (Style)FindResource("Muted"), Margin = new Thickness(4, 6, 0, 6),
            });
            if (!_mailBusy) _ = LoadMailAsync();
        }
        else if (_mailList.Count == 0)
        {
            MailPage.Children.Add(new TextBlock
            {
                Text = _mailSearch.Length > 0 ? L.T("По этому запросу писем нет.") : L.T("Входящих писем нет."),
                Style = (Style)FindResource("Muted"), Margin = new Thickness(4, 6, 0, 6),
            });
        }
        else
        {
            var list = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(6) };
            var rows = new StackPanel();
            foreach (var m in _mailList) rows.Children.Add(MailRow(m));
            list.Child = rows;
            MailPage.Children.Add(list);
        }

        var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var signOut = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Выйти из почты"), Padding = new Thickness(12, 6, 12, 6) };
        signOut.Click += (_, _) =>
        {
            DropMail();
            _settings.MailPassword = "";
            _settings.MailEmail = "";
            _settings.Save();
            _mailList = null;
            MailBadge.Visibility = Visibility.Collapsed;
            RenderMailPage();
        };
        DockPanel.SetDock(signOut, Dock.Right);
        foot.Children.Add(signOut);
        var badgeToggle = new CheckBox
        {
            Style = (Style)FindResource("Switch"), Content = L.T("Счётчик непрочитанных в пилюле"),
            IsChecked = _settings.MailBadge, VerticalAlignment = VerticalAlignment.Center,
        };
        badgeToggle.Click += (_, _) =>
        {
            _settings.MailBadge = badgeToggle.IsChecked == true;
            _settings.Save();
            if (!_settings.MailBadge) MailBadge.Visibility = Visibility.Collapsed;
            else _ = PollMailBadgeAsync();
        };
        foot.Children.Add(badgeToggle);
        MailPage.Children.Add(foot);
        Remeasure();
    }

    private Border MailRow(MailMessageInfo m)
    {
        var grid = new Grid { Margin = new Thickness(8, 7, 8, 7) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center,
            Visibility = m.Seen ? Visibility.Hidden : Visibility.Visible,
        };
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentBlue");
        grid.Children.Add(dot);

        var texts = new StackPanel { Margin = new Thickness(2, 0, 8, 0) };
        var from = new TextBlock
        {
            Text = m.From, FontSize = 12.5, FontWeight = m.Seen ? FontWeights.Normal : FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        from.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        texts.Children.Add(from);
        var subject = new TextBlock
        {
            Text = m.Subject.Length > 0 ? m.Subject : L.T("(без темы)"),
            FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        subject.SetResourceReference(TextBlock.ForegroundProperty, m.Seen ? "Fg2" : "Fg");
        texts.Children.Add(subject);
        if (m.Preview.Length > 0)
            texts.Children.Add(new TextBlock
            {
                Text = m.Preview, FontSize = 11.5, Style = (Style)FindResource("Muted"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);

        var date = new TextBlock
        {
            Text = MailDateText(m.Date), FontSize = 11, Style = (Style)FindResource("Muted"),
            VerticalAlignment = VerticalAlignment.Top,
        };
        Grid.SetColumn(date, 2);
        grid.Children.Add(date);

        var row = new Border { CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Child = grid };
        row.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        row.MouseLeave += (_, _) => row.Background = System.Windows.Media.Brushes.Transparent;
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = OpenMailAsync(m); };
        return row;
    }

    private static string MailDateText(DateTimeOffset date)
    {
        var local = date.ToLocalTime();
        var now = DateTimeOffset.Now;
        if (local.Date == now.Date) return local.ToString("HH:mm");
        if (local.Year == now.Year) return local.ToString("d MMM");
        return local.ToString("d MMM yyyy");
    }

    private async Task LoadMailAsync()
    {
        if (_mailBusy) return;
        _mailBusy = true;
        _mailError = null;
        if (TabMail.IsChecked == true && _mailOpen == null && !_mailCompose) RenderMailPage();
        try
        {
            var client = await EnsureMailAsync();
            _mailList = await client.ListAsync(30, _mailSearch.Length > 0 ? _mailSearch : null);
            int unread = _mailList.Count(m => !m.Seen);
            MailBadgeText.Text = unread > 99 ? "99+" : unread.ToString();
            MailBadge.Visibility = _settings.MailBadge && unread > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            DropMail();
            _mailError = L.F("Не удалось получить почту: {0}", ex.Message);
            Log.Write("mail: list " + ex.GetType().Name);
        }
        _mailBusy = false;
        if (TabMail.IsChecked == true && _mailOpen == null && !_mailCompose) RenderMailPage();
    }

    private async Task OpenMailAsync(MailMessageInfo m)
    {
        _mailOpen = m;
        _mailBody = null;
        RenderMailPage();
        try
        {
            var client = await EnsureMailAsync();
            _mailBody = await client.ReadBodyAsync(m.Uid);
            if (!m.Seen)
            {
                await client.MarkSeenAsync(m.Uid);
                _mailList = _mailList?.Select(x => x.Uid == m.Uid ? x with { Seen = true } : x).ToList();
                _ = PollMailBadgeAsync();
            }
        }
        catch (Exception ex)
        {
            DropMail();
            _mailBody = L.F("Не удалось открыть письмо: {0}", ex.Message);
        }
        if (_mailOpen?.Uid == m.Uid) RenderMailPage();
    }

    private void RenderMailReader()
    {
        var m = _mailOpen!;
        var tile = new Border { Style = (Style)FindResource("Tile") };
        var stack = new StackPanel();

        var top = new DockPanel();
        var reply = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Ответить"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0) };
        reply.Click += (_, _) =>
        {
            _mailCompose = true;
            _composeTo = ExtractAddress(m.From);
            _composeSubject = m.Subject.StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? m.Subject : "Re: " + m.Subject;
            _composeBody = "";
            RenderMailPage();
        };
        DockPanel.SetDock(reply, Dock.Right);
        top.Children.Add(reply);
        var back = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Назад"), Padding = new Thickness(12, 6, 12, 6) };
        back.Click += (_, _) => { _mailOpen = null; _mailBody = null; RenderMailPage(); };
        top.Children.Add(back);
        stack.Children.Add(top);

        var subject = new TextBlock
        {
            Text = m.Subject.Length > 0 ? m.Subject : L.T("(без темы)"),
            FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 4),
        };
        subject.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        stack.Children.Add(subject);
        stack.Children.Add(new TextBlock
        {
            Text = m.From + " · " + m.Date.ToLocalTime().ToString("d MMMM yyyy, HH:mm"),
            Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap,
        });

        var body = new TextBlock
        {
            Text = _mailBody ?? L.T("Загружаю письмо…"),
            FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0),
        };
        body.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        stack.Children.Add(new ScrollViewer
        {
            MaxHeight = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body,
        });

        tile.Child = stack;
        MailPage.Children.Add(tile);
    }

    private static string ExtractAddress(string from)
    {
        int lt = from.IndexOf('<'), gt = from.IndexOf('>');
        return lt >= 0 && gt > lt ? from[(lt + 1)..gt].Trim() : from.Trim();
    }

    private void RenderMailCompose()
    {
        var tile = new Border { Style = (Style)FindResource("Tile") };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = L.T("НОВОЕ ПИСЬМО"), Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 0, 0, 10) });

        TextBox Field(string hint, string value, double height = 30, bool multi = false)
        {
            var box = new TextBox
            {
                Style = (Style)FindResource("SoftBox"), Height = height, Text = value, ToolTip = hint,
                Margin = new Thickness(0, 0, 0, 8), AcceptsReturn = multi,
                TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalContentAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center,
            };
            return box;
        }

        var to = Field(L.T("Кому"), _composeTo);
        var subject = Field(L.T("Тема"), _composeSubject);
        var body = Field(L.T("Текст письма"), _composeBody, 150, multi: true);
        stack.Children.Add(new TextBlock { Text = L.T("Кому"), Style = (Style)FindResource("Muted"), Margin = new Thickness(2, 0, 0, 4) });
        stack.Children.Add(to);
        stack.Children.Add(new TextBlock { Text = L.T("Тема"), Style = (Style)FindResource("Muted"), Margin = new Thickness(2, 0, 0, 4) });
        stack.Children.Add(subject);
        stack.Children.Add(body);

        var status = new TextBlock { Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Add(status);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var send = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Отправить"), Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
        send.Click += async (_, _) =>
        {
            _composeTo = to.Text.Trim();
            _composeSubject = subject.Text;
            _composeBody = body.Text;
            if (_composeTo.Length == 0) { status.Text = L.T("Укажите, кому письмо."); return; }
            send.IsEnabled = false;
            status.Text = L.T("Отправляю…");
            try
            {
                var client = await EnsureMailAsync();
                await client.SendAsync(CurrentMailAccount(), _settings.MailPassword,
                    _composeTo, _composeSubject, _composeBody);
                _mailCompose = false;
                _mailOpen = null;
                ShowToast("\uE715", L.T("Письмо отправлено"), _composeTo);
                RenderMailPage();
            }
            catch (Exception ex)
            {
                DropMail();
                status.Text = L.F("Не удалось отправить: {0}", ex.Message);
                send.IsEnabled = true;
            }
        };
        buttons.Children.Add(send);
        var cancel = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Отмена"), Padding = new Thickness(12, 7, 12, 7) };
        cancel.Click += (_, _) => { _mailCompose = false; RenderMailPage(); };
        buttons.Children.Add(cancel);
        stack.Children.Add(buttons);

        tile.Child = stack;
        MailPage.Children.Add(tile);
    }

    // ------------------------------------------------------------------ sign in

    private void RenderMailSignIn()
    {
        var tile = new Border { Style = (Style)FindResource("Tile") };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = L.T("ПОЧТА"), Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 0, 0, 8) });
        stack.Children.Add(new TextBlock
        {
            Text = L.T("Войдите в свою почту — письма откроются прямо в острове, в его интерфейсе. Остров соединяется напрямую с вашим почтовым сервером, пароль хранится зашифрованным только на этом ПК."),
            Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        });

        var email = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, Text = _settings.MailEmail, ToolTip = L.T("Адрес почты") };
        stack.Children.Add(new TextBlock { Text = L.T("Адрес почты"), Style = (Style)FindResource("Muted"), Margin = new Thickness(2, 0, 0, 4) });
        stack.Children.Add(email);

        var password = new PasswordBox { Style = (Style)FindResource("SoftPasswordBox"), Height = 32, Margin = new Thickness(0, 8, 0, 0) };
        stack.Children.Add(new TextBlock { Text = L.T("Пароль приложения"), Style = (Style)FindResource("Muted"), Margin = new Thickness(2, 8, 0, 4) });
        stack.Children.Add(password);
        stack.Children.Add(new TextBlock
        {
            Text = L.T("Gmail, Яндекс и Mail.ru не пускают по обычному паролю: создайте «пароль приложения» в настройках безопасности почты и вставьте его сюда. Обычный пароль от аккаунта острову не нужен."),
            Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10),
        });

        // servers: guessed from the address, editable for a server of one's own
        var imapHost = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, Text = _settings.MailImapHost };
        var smtpHost = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, Text = _settings.MailSmtpHost };
        var servers = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        servers.ColumnDefinitions.Add(new ColumnDefinition());
        servers.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        servers.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = L.T("Сервер входящих (IMAP)"), Style = (Style)FindResource("Muted"), Margin = new Thickness(2, 0, 0, 4) });
        left.Children.Add(imapHost);
        var right = new StackPanel();
        right.Children.Add(new TextBlock { Text = L.T("Сервер исходящих (SMTP)"), Style = (Style)FindResource("Muted"), Margin = new Thickness(2, 0, 0, 4) });
        right.Children.Add(smtpHost);
        Grid.SetColumn(right, 2);
        servers.Children.Add(left);
        servers.Children.Add(right);
        stack.Children.Add(servers);

        email.LostFocus += (_, _) =>
        {
            if (MailAccount.Guess(email.Text.Trim()) is { } guess)
            {
                imapHost.Text = guess.ImapHost;
                smtpHost.Text = guess.SmtpHost;
                _settings.MailImapPort = guess.ImapPort;
                _settings.MailSmtpPort = guess.SmtpPort;
            }
        };

        var status = new TextBlock { Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Add(status);

        var signIn = new Button
        {
            Style = (Style)FindResource("AccentPill"), Content = L.T("Войти"),
            Padding = new Thickness(16, 7, 16, 7), HorizontalAlignment = HorizontalAlignment.Left,
        };
        signIn.Click += async (_, _) =>
        {
            string address = email.Text.Trim();
            if (address.Length == 0 || password.Password.Length == 0)
            {
                status.Text = L.T("Введите адрес почты и пароль приложения.");
                return;
            }
            if (imapHost.Text.Trim().Length == 0 && MailAccount.Guess(address) is { } g)
            {
                imapHost.Text = g.ImapHost;
                smtpHost.Text = g.SmtpHost;
                _settings.MailImapPort = g.ImapPort;
                _settings.MailSmtpPort = g.SmtpPort;
            }
            _settings.MailEmail = address;
            _settings.MailImapHost = imapHost.Text.Trim();
            _settings.MailSmtpHost = smtpHost.Text.Trim();
            _settings.MailPassword = password.Password;
            signIn.IsEnabled = false;
            status.Text = L.T("Проверяю вход…");
            try
            {
                DropMail();
                var client = await EnsureMailAsync();
                _mailList = await client.ListAsync(30, null);
                _settings.Save();
                ShowToast("\uE715", L.T("Почта подключена"), address);
                RenderMailPage();
                _ = PollMailBadgeAsync();
            }
            catch (Exception ex)
            {
                DropMail();
                _settings.MailPassword = "";
                status.Text = L.F("Не удалось войти: {0}", ex.Message);
                signIn.IsEnabled = true;
            }
        };
        stack.Children.Add(signIn);

        tile.Child = stack;
        MailPage.Children.Add(tile);
    }
}
