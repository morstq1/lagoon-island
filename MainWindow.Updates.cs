using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Automatic updates: a quiet check shortly after start and every 30 minutes. A newer release shows a
/// notification on the island; one click downloads the verified installer and updates in place.
/// </summary>
public partial class MainWindow
{
    private Updater.UpdateInfo? _update;
    private bool _updating;
    private bool _updateCheckFailed;

    /// <summary>The island can update itself: installed copy via the setup, portable via the zip swap.</summary>
    private bool CanUpdateInPlace => _update != null &&
        (Updater.CanSelfUpdate ? _update.SetupUrl != null : !Updater.IsDevBuild && _update.ZipUrl != null);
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
            if (found != null && (manual || isNew))
                ShowToast("", L.F("Доступна версия {0}", found.Version.ToString(3)),
                    CanUpdateInPlace ? L.T("Нажмите, чтобы обновить") : L.T("Нажмите, чтобы скачать"),
                    () => _ = StartUpdate(), (Brush)FindResource("AccentBlue"), ms: 9000, keep: true);
        }
        catch (Exception ex)
        {
            Log.Write("update check: " + ex.Message);
            _updateCheckFailed = true;
            if (manual) { UpdateStatus.Text = L.T("Нет связи с GitHub"); return; }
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

    private async Task StartUpdate()
    {
        if (_update == null || _updating) return;
        if (!CanUpdateInPlace)
        {
            SafeShell.OpenUrl(_update.PageUrl);   // no in-place route: get the new version from the release page
            return;
        }
        _updating = true;
        UpdateButton.IsEnabled = false;
        HomeUpdateButton.IsEnabled = false;   // the banner must not start a second download either
        HomeUpdateLater.IsEnabled = false;
        var progress = new Progress<double>(p =>
            UpdateStatus.Text = HomeUpdateSub.Text = L.F("Скачиваю обновление… {0:0}%", p * 100));
        try
        {
            ShowToast("", L.F("Скачиваю Lagoon {0}…", _update.Version.ToString(3)), null);
            if (Updater.CanSelfUpdate)
            {
                var setup = await Updater.DownloadAsync(_update, progress);
                UpdateStatus.Text = HomeUpdateSub.Text = L.T("Устанавливаю…");
                Updater.Install(setup);   // the installer closes the island and starts the new version
            }
            else
            {
                // portable: download the zip, hand over to the unpacked helper, then exit —
                // it swaps the files and starts the new version, nothing to close by hand
                var zip = await Updater.DownloadZipAsync(_update, progress);
                UpdateStatus.Text = HomeUpdateSub.Text = L.T("Устанавливаю…");
                Updater.ApplyPortableUpdate(zip);
                Application.Current.Shutdown();
            }
        }
        catch (Exception ex)
        {
            Log.Write("update: " + ex.Message);
            UpdateStatus.Text = HomeUpdateSub.Text = L.T("Не получилось: ") + ex.Message;
            UpdateButton.IsEnabled = true;
            HomeUpdateButton.IsEnabled = true;
            HomeUpdateLater.IsEnabled = true;
            _updating = false;
        }
    }

    private void UpdateNow_Click(object sender, RoutedEventArgs e) => _ = StartUpdate();

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(manual: true);

    private void AutoUpdate_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoUpdateCheck = AutoUpdateSwitch.IsChecked == true;
        _settings.Save();
    }
}
