using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Automatic updates: a quiet check shortly after start and every 30 minutes. A newer release shows a
/// notification on the island; one click downloads the verified zip while the island stays on screen
/// showing the progress, swaps its own files in place (no installer, installed copies too) and hands
/// over to the new version. The silent installer is only the fallback.
/// </summary>
public partial class MainWindow
{
    private Updater.UpdateInfo? _update;
    private bool _updating;
    private bool _updateCheckFailed;
    private CancellationTokenSource? _updateCts;

    private Updater.Route UpdateRoute => _update == null
        ? Updater.Route.ReleasePage
        : Updater.ChooseRoute(_update, Updater.IsDevBuild, Updater.CanSelfUpdate);

    /// <summary>The island can update itself in place (zip swap, or the installer as fallback).</summary>
    private bool CanUpdateInPlace => UpdateRoute != Updater.Route.ReleasePage;
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMinutes(30) };

    internal static bool IsToolRun => Environment.GetCommandLineArgs()
        .Any(a => a is "--snapshot" or "--promo" or "--tiktok" or "--tiktok-screen" or "--review" or "--brand" or "--live-demo" or "--cover");

    private void InitUpdates()
    {
        AutoUpdateSwitch.IsChecked = _settings.AutoUpdateCheck;
        if (AppPackage.IsPackaged) { UpdatesTile.Visibility = Visibility.Collapsed; return; }   // the Store updates it
        RefreshUpdateUi();
        if (IsToolRun) return;   // no network checks while filming or rendering
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync(manual: false);
        _updateTimer.Start();
        Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(25));   // let the island settle first
            await CheckForUpdatesAsync(manual: false);
        });
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (!manual && !_settings.AutoUpdateCheck) return;
        if (manual) UpdateStatus.Text = L.T("Проверяю…");
        try
        {
            var found = await Updater.CheckAsync();
            _updateCheckFailed = false;
            bool isNew = found != null && found.Tag != _update?.Tag;
            _update = found;
            if (found != null && isNew && !manual) FireEventFx(IslandEvent.UpdateReady);
            if (found != null && (manual || isNew))
                ShowToast("", L.F("Доступна версия {0}", found.Version.ToString(3)),
                    CanUpdateInPlace ? L.T("Нажмите, чтобы обновить") : L.T("Нажмите, чтобы скачать"),
                    () => _ = StartUpdate(), (Brush)FindResource("AccentBlue"), ms: 9000, keep: true);
            else if (found == null && manual)
                // a hand check always answers out loud, wherever it was started from
                // (the settings tile, Alt+Space): silence reads as "it did nothing".
                // The automatic check stays quiet when there is nothing new.
                ShowToast("\uE73E", L.T("Обновлений нет"),
                    L.F("У тебя последняя версия {0}", Updater.Current.ToString(3)), ms: 4000);
        }
        catch (Exception ex)
        {
            Log.Write("update check: " + ex.Message);
            _updateCheckFailed = true;
            if (manual)
            {
                UpdateStatus.Text = L.T("Нет связи с GitHub");
                ShowToast("\uE7BA", L.T("Не удалось проверить обновления"), L.T("Нет связи с GitHub"), ms: 5000);
                return;
            }
        }
        RefreshUpdateUi();
    }

    private void RefreshUpdateUi()
    {
        RefreshHomeUpdateBanner();
        var current = Updater.Current.ToString(3);
        if (_updateCheckFailed)
        {
            UpdateStatus.Text = L.T("Не удалось проверить обновления");
            UpdateButton.Visibility = Visibility.Collapsed;
            return;
        }
        if (_update == null)
        {
            UpdateStatus.Text = L.F("Установлена последняя версия · {0}", current);
            UpdateButton.Visibility = Visibility.Collapsed;
            return;
        }
        UpdateStatus.Text = L.F("Доступна версия {0} (у вас {1})", _update.Version.ToString(3), current);
        UpdateButton.Content = CanUpdateInPlace
            ? L.F("Обновить до {0}", _update.Version.ToString(3))
            : L.T("Скачать с GitHub");
        UpdateButton.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// The "Вышло обновление" banner on top of Home: shown once a check has found a newer release,
    /// hidden when there is none, the check failed, or this version was put off with "Позже"
    /// (a still newer release shows it again). One XAML element, refreshed with the settings tile,
    /// so it appears even while Home is already open and never twice.
    /// </summary>
    private void RefreshHomeUpdateBanner()
    {
        bool putOff = _update != null
            && Version.TryParse(_settings.DismissedUpdateVersion, out var dismissed)
            && dismissed >= _update.Version;
        bool show = _update != null && !putOff && !AppPackage.IsPackaged
            && (!_updateCheckFailed || _updating);   // a failed re-check must not hide a download in flight
        HomeUpdateBanner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || _update == null) return;
        HomeUpdateTitle.Text = L.F("Вышло обновление Lagoon {0}", _update.Version.ToString(3));
        if (_updating) return;   // while updating, StartUpdate owns the subtitle and the buttons
        HomeUpdateSub.Text = L.T(CanUpdateInPlace ? "Нажмите, чтобы обновить" : "Нажмите, чтобы скачать");
        HomeUpdateButton.Content = CanUpdateInPlace ? L.T("Обновить сейчас") : L.T("Скачать с GitHub");
        HomeUpdateButton.IsEnabled = true;
        HomeUpdateLater.IsEnabled = true;
    }

    private void HomeUpdateLater_Click(object sender, RoutedEventArgs e)
    {
        if (_update == null) return;
        _settings.DismissedUpdateVersion = _update.Version.ToString(3);
        _settings.Save();
        RefreshHomeUpdateBanner();
    }

    /// <summary>One progress readout for the pill, the Home banner and the settings tile.</summary>
    private void ShowUpdateProgress(string stage, double? fraction)
    {
        UpdateStatus.Text = HomeUpdateSub.Text = stage;
        foreach (var bar in new[] { HomeUpdateProgress, SettingsUpdateProgress, ToastProgress })
        {
            bar.Visibility = Visibility.Visible;
            bar.IsIndeterminate = fraction == null;
            if (fraction != null) bar.Value = Math.Clamp(fraction.Value, 0, 1);
        }
        if (_mode == Mode.Toast) ToastText.Text = stage;
    }

    private void HideUpdateProgress()
    {
        foreach (var bar in new[] { HomeUpdateProgress, SettingsUpdateProgress, ToastProgress })
        {
            bar.Visibility = Visibility.Collapsed;
            bar.IsIndeterminate = false;
            bar.Value = 0;
        }
        ShowUpdateCancel(false);
    }

    /// <summary>The cancel button right in the update pill: stop the download with one click,
    /// without opening the island. Shown only while downloading — once the swap starts it
    /// is quick and cannot be cancelled safely, so the button goes away.</summary>
    private void ShowUpdateCancel(bool show)
    {
        ToastCancelButton.Content = L.T("Отмена");
        ToastCancelButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (_mode == Mode.Toast) MorphTo(TargetSize(Mode.Toast));   // the pill widens for the button
    }

    private void CancelUpdate_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;   // not a click on the toast itself
        _updateCts?.Cancel();
    }

    private async Task StartUpdate() => await StartUpdate(retried: false);

    private async Task StartUpdate(bool retried)
    {
        if (_update == null || _updating) return;
        if (!CanUpdateInPlace)
        {
            SafeShell.OpenUrl(_update.PageUrl);   // no in-place route: get the new version from the release page
            return;
        }
        var info = _update;
        // releases are replaced in place (only the latest stays on GitHub): a cached
        // UpdateInfo can point at a deleted asset and the download answers 404.
        // Re-check right before downloading and take the fresh release if it moved.
        try
        {
            var fresh = await Updater.CheckAsync();
            if (fresh != null && fresh.Tag != info.Tag) { _update = fresh; info = fresh; }
        }
        catch { /* offline/rate-limited: try the cached info, the retry below covers a 404 */ }
        _updating = true;
        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;
        // while downloading, both update buttons are the cancel button
        UpdateButton.Content = HomeUpdateButton.Content = L.T("Отмена");
        UpdateButton.IsEnabled = HomeUpdateButton.IsEnabled = true;
        HomeUpdateLater.IsEnabled = false;
        var progress = new Progress<double>(p =>
            ShowUpdateProgress(L.F("Скачиваю обновление… {0:0}%", p * 100), p));
        try
        {
            // the island stays on screen the whole time: a pill with the progress,
            // the banner and the settings tile show the same bar
            ShowToast("", L.F("Обновление Lagoon {0}", info.Version.ToString(3)),
                L.F("Скачиваю обновление… {0:0}%", 0), null,
                (Brush)FindResource("AccentBlue"), ms: 10 * 60_000);
            ShowUpdateProgress(L.F("Скачиваю обновление… {0:0}%", 0), 0);
            ShowUpdateCancel(true);

            if (UpdateRoute == Updater.Route.ZipSwap)
            {
                // fast route first: only the changed files of the zip (about a megabyte
                // instead of 87); null means it cannot be used here — full zip below
                var delta = await Updater.TryDownloadDeltaAsync(info, progress, ct);
                string? zip = null;
                if (delta == null)
                {
                    ShowUpdateProgress(L.F("Скачиваю обновление… {0:0}%", 0), 0);
                    zip = await Updater.DownloadZipAsync(info, progress, ct);   // SHA-256 verified inside
                }
                ShowUpdateCancel(false);   // the swap itself is quick and not cancellable
                ShowUpdateProgress(L.T("Устанавливаю…"), null);
                try
                {
                    // swap in place while this island is still showing the animation,
                    // then hand over: the new version starts, this one exits
                    await Task.Run(() =>
                    {
                        if (delta != null) Updater.ApplyDeltaUpdate(delta);
                        else Updater.ApplyZipUpdate(zip!);
                    }, ct);
                    ShowUpdateProgress(L.T("Готово, перезапускаю остров…"), 1);
                    (Application.Current as App)?.ReleaseSingleInstance();
                    Application.Current.Shutdown();
                    return;
                }
                catch (Exception swapEx) when (!ct.IsCancellationRequested)
                {
                    // the old files were restored by the swap; an installed copy can
                    // still go the old way through the silent installer
                    Log.Write("update zip swap: " + swapEx.Message);
                    if (!Updater.CanSelfUpdate || info.SetupUrl == null) throw;
                    ShowToast("", L.T("Не получилось без установщика"),
                        L.T("Пробую через установщик…"), null, ms: 6000);
                }
            }
            ShowUpdateCancel(true);   // the installer download is cancellable too
            var setup = await Updater.DownloadAsync(info, progress, ct);
            ShowUpdateCancel(false);
            ShowUpdateProgress(L.T("Устанавливаю…"), null);
            Updater.Install(setup);   // fallback: the installer closes the island and starts the new version
        }
        catch (OperationCanceledException)
        {
            UpdateStatus.Text = HomeUpdateSub.Text = L.T("Обновление отменено");
            ShowToast("", L.T("Обновление отменено"), null);
            ResetUpdateUi();
        }
        catch (System.Net.Http.HttpRequestException ex) when (!retried &&
               ex.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Gone)
        {
            // the release we cached was replaced and its asset deleted (404): one
            // fresh check and one retry with the current release instead of failing
            Log.Write("update: cached release gone (" + (int?)ex.StatusCode + "), re-checking");
            ResetUpdateUi();
            try { _update = await Updater.CheckAsync() ?? _update; } catch { }
            await StartUpdate(retried: true);
        }
        catch (Exception ex)
        {
            Log.Write("update: " + ex.Message);
            UpdateStatus.Text = HomeUpdateSub.Text = L.T("Не получилось: ") + ex.Message;
            ShowToast("", L.T("Не получилось обновить"), ex.Message, null, ms: 6000);
            ResetUpdateUi();
        }
    }

    private void ResetUpdateUi()
    {
        _updating = false;
        _updateCts?.Dispose();
        _updateCts = null;
        HideUpdateProgress();
        UpdateButton.IsEnabled = true;
        HomeUpdateButton.IsEnabled = true;
        HomeUpdateLater.IsEnabled = true;
        RefreshUpdateUi();
    }

    private void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (_updating) _updateCts?.Cancel();   // the button is "Отмена" while downloading
        else _ = StartUpdate();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(manual: true);

    private void AutoUpdate_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoUpdateCheck = AutoUpdateSwitch.IsChecked == true;
        _settings.Save();
    }
}
