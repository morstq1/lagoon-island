using System.Windows;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Game mode WITH A SWITCH (morstq: "конечно же с переключателем"). Switch on: a full-screen game
/// hides the island and silences Windows notifications (Do Not Disturb) until the game ends, then
/// everything comes back. Switch off: it does nothing at all. A manual "right now" button does the
/// same until pressed again. The state is always visible on the System tile.
/// </summary>
public partial class MainWindow
{
    private bool _gameModeActive;      // auto: a full-screen game is in front right now
    private bool _gameModeManual;      // manual: switched on by hand until switched off
    private bool _gameDndByUs;         // we started Do Not Disturb, so we end it

    /// <summary>Pure decision (unit-tested): should the island be in game mode right now?</summary>
    public static bool GameModeWanted(bool switchOn, bool fullscreenFront, bool manual) =>
        manual || (switchOn && fullscreenFront);

    private void GameModeSwitch_Click(object sender, RoutedEventArgs e)
    {
        _settings.GameModeAuto = GameModeSwitch.IsChecked == true;
        _settings.Save();
        RefreshGameModeTile();
        WatchFullscreen();   // apply at once if a game is already in front
    }

    private void GameModeNow_Click(object sender, RoutedEventArgs e)
    {
        _gameModeManual = !_gameModeManual;
        ApplyGameMode();
        RefreshGameModeTile();
        if (_gameModeManual)
            ShowToast("", L.T("Игровой режим включён"),
                L.T("Остров спрячется, уведомления замолчат. Выключить — этой же кнопкой на вкладке «Система» или Ctrl+Alt+I."));
    }

    /// <summary>Called from WatchFullscreen with the current full-screen state.</summary>
    private void UpdateGameMode(bool fullscreenFront)
    {
        bool want = GameModeWanted(_settings.GameModeAuto, fullscreenFront, _gameModeManual);
        if (want == _gameModeActive) return;
        _gameModeActive = want;
        ApplyGameMode();
        RefreshGameModeTile();
    }

    private void ApplyGameMode()
    {
        if (_gameModeActive)
        {
            if (!FocusMode.IsOn) { FocusMode.Start(TimeSpan.FromHours(12)); _gameDndByUs = true; }
        }
        else if (_gameDndByUs)
        {
            FocusMode.End();
            _gameDndByUs = false;
        }
    }

    /// <summary>Game mode also hides the island (folded into the full-screen watch).</summary>
    private bool GameModeHides => _gameModeActive;

    private void RefreshGameModeTile()
    {
        GameModeSwitch.IsChecked = _settings.GameModeAuto;
        GameModeStatus.Text = _gameModeManual
            ? L.T("Включён вручную: остров спрятан, уведомления замолчали.")
            : _gameModeActive
                ? L.T("Игра запущена: остров спрятан, уведомления замолчали.")
                : _settings.GameModeAuto
                    ? L.T("Включён: полноэкранная игра спрячет остров и заглушит уведомления, после игры всё вернётся.")
                    : L.T("Выключен: остров ничего не делает при запуске игр.");
        GameModeNowButton.Content = _gameModeManual ? L.T("Выключить сейчас") : L.T("Включить сейчас");
    }

    // ------------------------------------------------------------------ restart explorer / audio

    private bool _fixArmed;

    private void RestartExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (!_fixArmed)
        {
            _fixArmed = true;
            FixStatus.Text = L.T("Окна проводника закроются, панель задач и рабочий стол моргнут. Нажмите ещё раз, чтобы перезапустить.");
            FixStatus.Visibility = Visibility.Visible;
            Remeasure();
            return;
        }
        _fixArmed = false;
        FixStatus.Text = WindowsFix.RestartExplorer()
            ? L.T("Проводник перезапущен.")
            : L.T("Не получилось перезапустить проводник.");
        Remeasure();
    }

    private bool _netFixArmed;

    private async void NetworkFix_Click(object sender, RoutedEventArgs e)
    {
        if (!_netFixArmed)
        {
            _netFixArmed = true;
            FixStatus.Text = L.T("Соединение на минуту пропадёт. Сначала сброшу кэш DNS, затем Windows попросит разрешение администратора для сброса Winsock и IP. Нажмите ещё раз, чтобы начать.");
            FixStatus.Visibility = Visibility.Visible;
            Remeasure();
            return;
        }
        _netFixArmed = false;
        FixStatus.Text = L.T("Сбрасываю кэш DNS…");
        var dns = await Task.Run(NetworkFix.FlushDns);
        FixStatus.Text = dns + " " + L.T("Теперь сброс Winsock и IP — подтвердите запрос Windows…");
        Remeasure();
        var error = await Task.Run(NetworkFix.AdminSteps);
        FixStatus.Text = dns + " " + (error ?? L.T("Winsock и IP сброшены. Если интернет не вернулся, перезагрузите компьютер — Winsock просит этого."));
        Remeasure();
    }

    private bool _driverFixArmed;

    private void RestartDrivers_Click(object sender, RoutedEventArgs e)
    {
        if (!_driverFixArmed)
        {
            _driverFixArmed = true;
            FixStatus.Text = L.T("Экран мигнёт на секунду: графический драйвер перезапустится (Win+Ctrl+Shift+B). Нажмите ещё раз, чтобы перезапустить.");
            FixStatus.Visibility = Visibility.Visible;
            Remeasure();
            return;
        }
        _driverFixArmed = false;
        FixStatus.Text = WindowsFix.RestartGraphicsDriver()
            ? L.T("Драйверы перезапускаются: экран мигнёт.")
            : L.T("Не получилось перезапустить драйверы.");
        Remeasure();
    }

    private async void RestartAudio_Click(object sender, RoutedEventArgs e)
    {
        FixStatus.Text = L.T("Перезапускаю службу звука…");
        FixStatus.Visibility = Visibility.Visible;
        var error = await Task.Run(WindowsFix.RestartAudio);
        FixStatus.Text = error ?? L.T("Служба звука перезапущена.");
        Remeasure();
    }
}
