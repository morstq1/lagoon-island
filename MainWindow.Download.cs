using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Download a TikTok/YouTube video by link (Files tab): paste a link, see the title, preview and the
/// real qualities with approximate sizes, pick one, watch progress in the card and in the pill.
/// yt-dlp (and ffmpeg for merging) are fetched once on first use, verified by hash.
/// </summary>
public partial class MainWindow
{
    private CancellationTokenSource? _videoCts;
    private YtDlp.VideoInfo? _videoInfo;
    private YtDlp.Quality? _videoQuality;
    private string _videoUrl = "";
    private string? _videoFile;
    private int? _videoPercent;   // live activity in the pill while downloading

    private void DownloadLink_TextChanged(object sender, TextChangedEventArgs e) =>
        DownloadLinkHint.Visibility = DownloadLinkBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void DownloadLink_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { DownloadFind_Click(sender, e); e.Handled = true; }
    }

    private void DownloadPaste_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText() && Clipboard.GetText().Trim() is { Length: > 0 } text)
                DownloadLinkBox.Text = text;
        }
        catch { /* clipboard busy: the field is still there to paste into by hand */ }
        DownloadLinkBox.Focus();
    }

    /// <summary>Home action / Alt+Space: open the card, and if a link is already copied, look it up.</summary>
    private void OpenVideoDownload()
    {
        OpenTab(TabFiles);
        try
        {
            if (Clipboard.ContainsText() && YtDlp.IsLink(Clipboard.GetText().Trim()))
            {
                DownloadLinkBox.Text = Clipboard.GetText().Trim();
                DownloadFind_Click(this, new RoutedEventArgs());
                return;
            }
        }
        catch { /* clipboard busy */ }
        DownloadLinkBox.Focus();
    }

    private void DownloadFind_Click(object sender, RoutedEventArgs e)
    {
        if (_videoCts != null) return;
        var url = DownloadLinkBox.Text.Trim();
        if (!YtDlp.IsLink(url))
        {
            DownloadSay(L.T("Вставьте ссылку на видео TikTok или YouTube (https://…)."));
            return;
        }
        _ = ProbeVideoAsync(url);
    }

    private async Task ProbeVideoAsync(string url)
    {
        _videoCts = new CancellationTokenSource();
        var cancel = _videoCts.Token;
        DownloadBusyUi(true);
        DownloadInfo.Visibility = Visibility.Collapsed;
        _videoInfo = null;
        _videoFile = null;
        DownloadOpenButton.Visibility = DownloadFolderButton.Visibility = Visibility.Collapsed;
        try
        {
            var status = new Progress<string>(DownloadSay);
            await YtDlp.EnsureAsync(status, cancel);
            DownloadSay(L.T("Смотрю, что по ссылке…"));
            var info = await YtDlp.ProbeAsync(url, cancel);
            _videoInfo = info;
            _videoUrl = url;
            RenderVideoInfo(info);
            DownloadSay(null);
        }
        catch (OperationCanceledException) { DownloadSay(L.T("Отменено.")); }
        catch (YtDlp.RefusedException ex) { DownloadSay(L.T(ex.Message)); }
        catch (Exception ex)
        {
            Log.Write("video probe: " + ex.GetType().Name + ": " + ex.Message);
            DownloadSay(L.T("Нет связи с сайтом. Проверьте интернет и попробуйте ещё раз."));
        }
        finally
        {
            _videoCts.Dispose();
            _videoCts = null;
            DownloadBusyUi(false);
            Remeasure();
        }
    }

    private void RenderVideoInfo(YtDlp.VideoInfo info)
    {
        DownloadTitle.Text = info.Title;
        var meta = new List<string>();
        if (info.DurationSeconds is { } d) meta.Add(YtDlp.FormatDuration(d));
        if (info.IsTikTok) meta.Add("TikTok");
        else if (info.Extractor.Contains("youtube", StringComparison.OrdinalIgnoreCase)) meta.Add("YouTube");
        else if (info.Extractor.Length > 0) meta.Add(info.Extractor);
        DownloadMeta.Text = string.Join(" · ", meta);
        DownloadThumb.Source = null;
        if (info.Thumbnail is { } thumb && Uri.TryCreate(thumb, UriKind.Absolute, out var uri) &&
            (uri.Scheme == "https" || uri.Scheme == "http"))
        {
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = uri;
                img.DecodePixelWidth = 192;
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                DownloadThumb.Source = img;
            }
            catch { /* no preview is fine */ }
        }

        // default pick: the best video quality up to 1080p, else the best there is
        _videoQuality = info.Qualities.FirstOrDefault(q => !q.AudioOnly && q.Height <= 1080)
                        ?? info.Qualities.FirstOrDefault(q => !q.AudioOnly)
                        ?? info.Qualities.FirstOrDefault();
        DownloadQualities.Children.Clear();
        foreach (var q in info.Qualities)
        {
            string label = q.AudioOnly ? L.T("Только аудио MP3") : $"{q.Height}p";
            if (q.ApproxBytes is { } bytes) label += " · ~" + DownloadWatcher.FormatBytes(bytes);
            var chip = new Button { Content = label, Margin = new Thickness(0, 0, 6, 6), Tag = q };
            chip.Click += (_, _) => { _videoQuality = q; PaintQualityChips(); };
            DownloadQualities.Children.Add(chip);
        }
        PaintQualityChips();

        bool anyClean = info.Qualities.Any(q => !q.AudioOnly && !q.Watermark);
        DownloadWatermark.Visibility = info.IsTikTok ? Visibility.Visible : Visibility.Collapsed;
        DownloadWatermark.Text = anyClean
            ? L.T("TikTok отдаёт это видео без водяного знака — скачается чистым.")
            : L.T("TikTok отдаёт это видео только с водяным знаком.");
        DownloadInfo.Visibility = Visibility.Visible;
        Remeasure();
    }

    private void PaintQualityChips()
    {
        foreach (var child in DownloadQualities.Children.OfType<Button>())
        {
            bool picked = ReferenceEquals(child.Tag, _videoQuality);
            child.Style = (Style)FindResource(picked ? "AccentPill" : "GhostPill");
            child.Padding = picked ? new Thickness(16, 7, 16, 7) : new Thickness(12, 6, 12, 6);
        }
    }

    private void DownloadStart_Click(object sender, RoutedEventArgs e)
    {
        if (_videoCts != null || _videoInfo == null || _videoQuality == null) return;
        _ = DownloadVideoAsync(_videoUrl, _videoQuality);
    }

    private async Task DownloadVideoAsync(string url, YtDlp.Quality quality)
    {
        _videoCts = new CancellationTokenSource();
        var cancel = _videoCts.Token;
        DownloadBusyUi(true);
        _videoFile = null;
        DownloadOpenButton.Visibility = DownloadFolderButton.Visibility = Visibility.Collapsed;
        DownloadProgress.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        _videoPercent = 0;
        try
        {
            var status = new Progress<string>(DownloadSay);
            await YtDlp.EnsureAsync(status, cancel);
            if (quality.NeedsMerge || quality.AudioOnly)
                await Ffmpeg.EnsureAsync(status, cancel);   // joins video+audio / makes the mp3
            DownloadSay(L.T("Скачиваю…"));
            var percent = new Progress<int>(p =>
            {
                _videoPercent = p;
                DownloadProgress.Value = p;
                DownloadSay(L.F("Скачиваю… {0}%", p));
            });
            var file = await YtDlp.DownloadAsync(url, quality, percent, cancel);
            _videoFile = file;
            DownloadSay(L.F("Готово: {0} (в Загрузки\\Lagoon)", Path.GetFileName(file)));
            DownloadOpenButton.Visibility = DownloadFolderButton.Visibility = Visibility.Visible;
            ShowToast("\uE896", L.T("Скачано"), Path.GetFileName(file),
                () => RevealDownloaded(), (System.Windows.Media.Brush)FindResource("Accent"), ms: 6000, keep: true);
        }
        catch (OperationCanceledException) { DownloadSay(L.T("Отменено.")); }
        catch (YtDlp.RefusedException ex) { DownloadSay(L.T(ex.Message)); }
        catch (Exception ex)
        {
            Log.Write("video download: " + ex.GetType().Name + ": " + ex.Message);
            DownloadSay(L.T("Нет связи с сайтом. Проверьте интернет и попробуйте ещё раз."));
        }
        finally
        {
            _videoPercent = null;
            DownloadProgress.Visibility = Visibility.Collapsed;
            _videoCts.Dispose();
            _videoCts = null;
            DownloadBusyUi(false);
            Remeasure();
        }
    }

    private void DownloadCancel_Click(object sender, RoutedEventArgs e) => _videoCts?.Cancel();

    private void DownloadOpen_Click(object sender, RoutedEventArgs e)
    {
        if (_videoFile != null && File.Exists(_videoFile))
            Process.Start(new ProcessStartInfo(_videoFile) { UseShellExecute = true });
    }

    private void DownloadFolder_Click(object sender, RoutedEventArgs e) => RevealDownloaded();

    private void RevealDownloaded()
    {
        if (_videoFile != null && File.Exists(_videoFile))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_videoFile}\"") { UseShellExecute = true });
    }

    private void DownloadBusyUi(bool busy)
    {
        DownloadFindButton.IsEnabled = !busy;
        DownloadStartButton.IsEnabled = !busy;
        DownloadCancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        foreach (var chip in DownloadQualities.Children.OfType<Button>()) chip.IsEnabled = !busy;
    }

    private void DownloadSay(string? text)
    {
        DownloadStatus.Text = text ?? "";
        DownloadStatus.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
