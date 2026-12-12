using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>Download a video or its audio by link (Files tab), through yt-dlp fetched once on first use.</summary>
public partial class MainWindow
{
    private bool _downloadBusy;

    private void DownloadLink_TextChanged(object sender, TextChangedEventArgs e) =>
        DownloadLinkHint.Visibility = DownloadLinkBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void DownloadVideo_Click(object sender, RoutedEventArgs e) => _ = DownloadByLinkAsync(audioOnly: false);
    private void DownloadAudio_Click(object sender, RoutedEventArgs e) => _ = DownloadByLinkAsync(audioOnly: true);

    private async Task DownloadByLinkAsync(bool audioOnly)
    {
        if (_downloadBusy) return;
        var url = DownloadLinkBox.Text.Trim();
        if (!YtDlp.IsLink(url))
        {
            DownloadStatus.Text = L.T("Вставьте ссылку на видео (https://…).");
            DownloadStatus.Visibility = Visibility.Visible;
            Remeasure();
            return;
        }
        _downloadBusy = true;
        DownloadVideoButton.IsEnabled = DownloadAudioButton.IsEnabled = false;
        DownloadStatus.Visibility = Visibility.Visible;
        try
        {
            var status = new Progress<string>(s => DownloadStatus.Text = s);
            await YtDlp.EnsureAsync(status);
            DownloadStatus.Text = L.T("Скачиваю…");
            var percent = new Progress<int>(p => DownloadStatus.Text = L.F("Скачиваю… {0}%", p));
            var file = await YtDlp.DownloadAsync(url, audioOnly, percent);
            if (file == null)
            {
                DownloadStatus.Text = L.T("Не удалось скачать. Сайт мог не отдать видео или ссылка не на видео.");
            }
            else
            {
                DownloadStatus.Text = L.F("Готово: {0} (в Загрузки\\Lagoon)", Path.GetFileName(file));
                ShowToast("\uE896", L.T("Скачано"), Path.GetFileName(file));
            }
        }
        catch (Exception ex)
        {
            Log.Write("download by link: " + ex.GetType().Name + ": " + ex.Message);
            DownloadStatus.Text = L.T("Не удалось скачать. Проверьте интернет и ссылку.");
        }
        finally
        {
            _downloadBusy = false;
            DownloadVideoButton.IsEnabled = DownloadAudioButton.IsEnabled = true;
            Remeasure();
        }
    }
}
