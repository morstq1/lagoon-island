using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lagoon.Services;
using Lagoon.Views;

namespace Lagoon;

/// <summary>
/// The island lock screen morstq asked for: press the button, set a code
/// (not the Windows one), and a beautiful island-themed screen covers every
/// monitor until that code is typed. Honest limits, written in the UI too:
/// this is a light lock against casual eyes - Ctrl+Alt+Del / Win+L stay
/// Windows' own and are never blocked or hooked.
/// </summary>
public partial class MainWindow
{
    private readonly List<Window> _lockWindows = [];
    private bool _locked;
    private string _lockHash = "";
    private int _lockMisses;
    private DateTime _lockPauseUntil = DateTime.MinValue;

    /// <summary>Home action / hotkey / command bar entry.</summary>
    private async Task LockIslandAsync(bool forceAsk = false)
    {
        if (_locked) return;
        if (!forceAsk && _settings.LockCodeHash.Length > 0)
        {
            _lockHash = _settings.LockCodeHash;
            ShowLockScreen();
            return;
        }
        // ask for a code for this time, with an option to remember it (hashed)
        var (code, remember) = await AskLockCodeAsync();
        if (code == null) return;
        _lockHash = LockCode.Hash(code);
        if (remember)
        {
            _settings.LockCodeHash = _lockHash;
            string recovery = LockCode.NewRecoveryCode();
            _settings.LockRecoveryHash = LockCode.Hash(recovery);
            _settings.Save();
            ShowToast("\uE72E", L.T("Экран блокировки"),
                L.F("Код запомнен. Код восстановления на случай, если забудете: {0} — запишите его.", recovery), ms: 12000);
            await Task.Delay(600);
        }
        ShowLockScreen();
    }

    private Task<(string? Code, bool Remember)> AskLockCodeAsync()
    {
        var tcs = new TaskCompletionSource<(string?, bool)>();
        var win = new Window
        {
            Title = L.T("Экран блокировки"), Width = 380, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true,
            CanResize = false, ShowInTaskbar = false,
        };
        win.SetResourceReference(Window.BackgroundProperty, "IslandBg");
        win.SetResourceReference(Window.ForegroundProperty, "Fg");
        var stack = new StackPanel { Margin = new Thickness(22) };
        stack.Children.Add(new TextBlock
        {
            Text = L.T("Задайте код блокировки"), FontSize = 17, FontWeight = FontWeights.SemiBold,
        });
        stack.Children.Add(new TextBlock
        {
            Text = L.T("Этот код нужно будет ввести, чтобы разблокировать экран. Это не код Windows. Лёгкая блокировка от случайных глаз: настоящая — Win+L."),
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.75,
        });
        var box = new PasswordBox { Margin = new Thickness(0, 14, 0, 0), FontSize = 16, Padding = new Thickness(10, 8, 10, 8) };
        var again = new PasswordBox { Margin = new Thickness(0, 8, 0, 0), FontSize = 16, Padding = new Thickness(10, 8, 10, 8) };
        stack.Children.Add(new TextBlock { Text = L.T("Код"), FontSize = 11.5, Margin = new Thickness(0, 12, 0, 0), Opacity = 0.75 });
        stack.Children.Add(box);
        stack.Children.Add(new TextBlock { Text = L.T("Ещё раз"), FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.75 });
        stack.Children.Add(again);
        var remember = new CheckBox
        {
            Content = L.T("Запомнить код (хранится только его хэш)"), IsChecked = true,
            Margin = new Thickness(0, 14, 0, 0),
        };
        stack.Children.Add(remember);
        var hint = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0), Foreground = Brushes.IndianRed };
        stack.Children.Add(hint);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        var ok = new Button { Content = L.T("Заблокировать"), Theme = (Avalonia.Styling.ControlTheme)this.FindResource("AccentPill"), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 10, 0) };
        var cancel = new Button { Content = L.T("Отмена"), Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"), Padding = new Thickness(16, 8, 16, 8) };
        ok.Click += (_, _) =>
        {
            if (box.Password.Length < 4) { hint.Text = L.T("Код — хотя бы 4 символа."); return; }
            if (box.Password != again.Password) { hint.Text = L.T("Коды не совпадают."); return; }
            tcs.TrySetResult((box.Password, remember.IsChecked == true));
            win.Close();
        };
        cancel.Click += (_, _) => { tcs.TrySetResult((null, false)); win.Close(); };
        win.Closed += (_, _) => tcs.TrySetResult((null, false));
        row.Children.Add(ok);
        row.Children.Add(cancel);
        stack.Children.Add(row);
        win.Content = stack;
        win.Loaded += (_, _) => box.Focus();
        win.Show();
        return tcs.Task;
    }

    private void ShowLockScreen()
    {
        _locked = true;
        _lockMisses = 0;
        _lockPauseUntil = DateTime.MinValue;
        var screens = Screens.All;
        for (int i = 0; i < screens.Count; i++)
        {
            var b = screens[i].Bounds;
            bool main = screens[i].IsPrimary;
            var win = new Window
            {
                SystemDecorations = Avalonia.Controls.SystemDecorations.None, CanResize = false,
                ShowInTaskbar = false, Topmost = true,
                Position = new PixelPoint(b.X, b.Y), Width = b.Width / screens[i].Scaling, Height = b.Height / screens[i].Scaling,
                Background = LockBackground(),
                Content = main ? LockContent() : LockSideContent(),
            };
            win.Deactivated += (_, _) =>
            {
                // gently come back - but never fight Windows itself
                if (!_locked) return;
                Dispatcher.UIThread.BeginInvoke(() =>
                {
                    if (!_locked) return;
                    win.Topmost = true;
                    if (main) win.Activate();
                }, Avalonia.Threading.DispatcherPriority.Background);
            };
            _lockWindows.Add(win);
            win.Show();
            if (main) win.Activate();
        }
    }

    private Brush LockBackground()
    {
        // island theme colours if the resources carry them, deep blue otherwise
        Color top = this.TryFindResource("IslandTop") is SolidColorBrush t ? t.Color : Color.FromRgb(0x14, 0x1B, 0x2E);
        Color bottom = this.TryFindResource("IslandBottom") is SolidColorBrush b ? b.Color : Color.FromRgb(0x05, 0x08, 0x14);
        var brush = WpfBrush.Linear(top, bottom, 90);
        brush.Freeze();
        return brush;
    }

    private FrameworkElement LockSideContent()
    {
        var pet = new CharacterView { Kind = _settings.Character, Width = 90, Height = 66, Mood = CharacterMood.Sleep };
        return new Grid { Children = { pet } };
    }

    private FrameworkElement LockContent()
    {
        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Width = 420,
        };
        var pet = new CharacterView
        {
            Kind = _settings.Character, Width = 120, Height = 88,
            HorizontalAlignment = HorizontalAlignment.Center, Mood = CharacterMood.Sleep,
        };
        stack.Children.Add(pet);
        var clock = new TextBlock
        {
            FontSize = 76, FontWeight = FontWeights.Light, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0),
        };
        var date = new TextBlock
        {
            FontSize = 16, Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        void Tick()
        {
            clock.Text = DateTime.Now.ToString("HH:mm");
            date.Text = DateTime.Now.ToString("dddd, d MMMM");
        }
        Tick();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => { if (!_locked) timer.Stop(); else Tick(); };
        timer.Start();
        stack.Children.Add(clock);
        stack.Children.Add(date);
        if (!string.IsNullOrWhiteSpace(CompactTemp.Text))
            stack.Children.Add(new TextBlock
            {
                Text = CompactTemp.Text, FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0),
            });

        var box = new PasswordBox
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("BarePasswordBox"),
            FontSize = 20, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 34, 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            Foreground = Brushes.White, BorderThickness = new Thickness(0),
        };
        var hint = new TextBlock
        {
            FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0),
            Text = L.T("Введите код и нажмите Enter"),
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (DateTime.Now < _lockPauseUntil)
            {
                hint.Text = L.F("Пауза после неверных попыток — подождите {0} с.",
                    (int)Math.Ceiling((_lockPauseUntil - DateTime.Now).TotalSeconds));
                return;
            }
            string entered = box.Password;
            bool ok = LockCode.Verify(entered, _lockHash) ||
                      (_settings.LockRecoveryHash.Length > 0 && LockCode.Verify(entered, _settings.LockRecoveryHash));
            if (ok) { UnlockIsland(); return; }
            _lockMisses++;
            box.Clear();
            var pause = LockCode.PauseAfter(_lockMisses);
            if (pause > TimeSpan.Zero) _lockPauseUntil = DateTime.Now + pause;
            hint.Text = _lockMisses >= 3
                ? L.T("Неверный код. Забыли? Введите код восстановления — он показывался при задании кода.")
                : L.T("Неверный код, попробуйте ещё.");
            // shake
            var shift = new TranslateTransform();
            box.RenderTransform = shift;
            shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(360),
                KeyFrames =
                {
                    new LinearDoubleKeyFrame(-10, KeyTime.FromPercent(0.2)),
                    new LinearDoubleKeyFrame(10, KeyTime.FromPercent(0.4)),
                    new LinearDoubleKeyFrame(-6, KeyTime.FromPercent(0.6)),
                    new LinearDoubleKeyFrame(6, KeyTime.FromPercent(0.8)),
                    new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)),
                },
            });
        };
        stack.Children.Add(box);
        stack.Children.Add(hint);
        stack.Children.Add(new TextBlock
        {
            Text = L.T("Лёгкая блокировка острова от случайных глаз. Настоящая блокировка Windows — Win+L."),
            FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(130, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 0),
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
        });
        var grid = new Grid { Children = { stack } };
        grid.Loaded += (_, _) => box.Focus();
        return grid;
    }

    private void UnlockIsland()
    {
        _locked = false;
        foreach (var w in _lockWindows) w.Close();
        _lockWindows.Clear();
        ShowToast("\uE73E", L.T("Экран блокировки"), L.T("Разблокировано."));
    }

    /// <summary>Forget the saved code (Settings) - next lock asks again.</summary>
    private void ForgetLockCode()
    {
        _settings.LockCodeHash = "";
        _settings.LockRecoveryHash = "";
        _settings.Save();
    }
}
