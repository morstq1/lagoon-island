using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// One-button summary of a long text (clipboard or the text box) through the user's own "Свой ИИ"
/// (their Base URL / key / model — no other keys), plus saving a generated QR code as a picture.
/// </summary>
public partial class MainWindow
{
    private bool _summarizing;

    /// <summary>The prompt sent to the user's AI (pure, unit-tested): short, structured, same language.</summary>
    public static string SummaryPrompt(string text) =>
        "Сделай краткий пересказ текста ниже на том же языке, что и текст. " +
        "Сначала одно предложение — суть, затем главные пункты списком. Без вступлений вроде «Вот пересказ».\n\n" + text;

    /// <summary>Is "Свой ИИ" filled in enough to ask it anything?</summary>
    public static bool AiConfigured(string baseUrl, string apiKey, string model) =>
        !string.IsNullOrWhiteSpace(baseUrl) && !string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(model);

    private async Task SummarizeClipboardAsync()
    {
        string text = "";
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { /* clipboard busy */ }
        if (text.Trim().Length < 200)
        {
            ShowToast("", L.T("Нечего пересказывать"),
                L.T("Скопируйте длинный текст в буфер обмена и нажмите ещё раз."));
            return;
        }
        await SummarizeTextAsync(text);
    }

    private async Task SummarizeTextAsync(string text)
    {
        if (_summarizing) return;
        if (!AiConfigured(_settings.CustomAiBaseUrl, _settings.CustomAiApiKey, _settings.CustomAiModel))
        {
            ShowToast("", L.T("Свой ИИ не настроен"),
                L.T("Заполните Base URL, ключ API и модель: Настройки → ИИ-агенты. Пересказ делает ваш ИИ, чужих ключей у острова нет."));
            return;
        }
        _summarizing = true;
        TextToolsStatus.Text = L.T("Пересказываю…");
        try
        {
            var capped = text.Length > 24000 ? text[..24000] : text;   // keep the request sane
            var summary = await CustomAi.AskAsync(
                [new CustomAi.ChatMessage("user", SummaryPrompt(capped))],
                _settings.CustomAiBaseUrl, _settings.CustomAiApiKey, _settings.CustomAiModel);
            // the result lands in the text tools, where the Copy button already lives
            OpenTab(TabClip);
            TextToolsBox.Text = summary;
            TextToolsStatus.Text = L.T("Готово — пересказ можно скопировать кнопкой выше");
            ShowToast("", L.T("Пересказ готов"), L.T("Он во вкладке «Буфер → Текст», там же кнопка копирования."));
        }
        catch (Exception ex)
        {
            Log.Write("summarize: " + ex.Message);
            TextToolsStatus.Text = ex.Message;
            ShowToast("", L.T("Не получилось пересказать"), ex.Message);
        }
        finally { _summarizing = false; Remeasure(); }
    }

    private void Summarize_Click(object sender, RoutedEventArgs e)
    {
        var text = TextToolsBox.Text;
        if (text.Trim().Length < 200)
        {
            TextToolsStatus.Text = L.T("Сначала вставьте длинный текст (или скопируйте его и нажмите действие на Главной)");
            return;
        }
        _ = SummarizeTextAsync(text);
    }

    // ------------------------------------------------------------------ QR: save the picture

    private void QrSave_Click(object sender, RoutedEventArgs e)
    {
        if (QrImage.Source is not BitmapSource bmp) return;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = L.T("Сохранить QR-код"),
            Filter = "PNG|*.png",
            FileName = "lagoon-qr.png",
            InitialDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(dlg.FileName);
            enc.Save(fs);
            TextToolsStatus.Text = L.F("QR-код сохранён: {0}", Path.GetFileName(dlg.FileName));
        }
        catch (Exception ex) { TextToolsStatus.Text = L.T("Не получилось: ") + ex.Message; }
    }
}
