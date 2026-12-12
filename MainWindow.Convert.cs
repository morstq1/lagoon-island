using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The file converter tile on the Files tab: pick (or drop) a picture, audio file or PDF, choose the
/// target format, the result lands in Downloads\Lagoon. See FileConvert for what is honest to offer.
/// </summary>
public partial class MainWindow
{
    private string? _convertFile;
    private bool _convertBusy;

    private void ConvertPick_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Файл для конвертации"),
            Filter = L.T("Картинки, аудио и PDF") +
                "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.heic;*.mp3;*.wav;*.ogg;*.m4a;*.flac;*.pdf",
        };
        if (dlg.ShowDialog(this) == true) SetConvertFile(dlg.FileName);
    }

    /// <summary>A file dropped on the island and sent here by the drop action.</summary>
    private void OpenConverterFor(string file)
    {
        OpenTab(TabFiles);
        SetConvertFile(file);
    }

    private void SetConvertFile(string file)
    {
        _convertFile = file;
        ConvertFileName.Text = Path.GetFileName(file);
        ConvertTargets.Children.Clear();
        foreach (var format in FileConvert.TargetsFor(file))
        {
            if (Path.GetExtension(file).TrimStart('.').Equals(format, StringComparison.OrdinalIgnoreCase)
                || (format == "jpg" && Path.GetExtension(file).Equals(".jpeg", StringComparison.OrdinalIgnoreCase)))
                continue;   // already that format
            var b = new Button
            {
                Style = (Style)FindResource("ToolChip"),
                Content = L.F("В {0}", format.ToUpperInvariant()),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 6, 6),
            };
            var target = format;
            b.Click += (_, _) => _ = ConvertPickedAsync(target);
            ConvertTargets.Children.Add(b);
        }
        ConvertStatus.Text = ConvertTargets.Children.Count == 0
            ? L.T("Для этого файла форматов нет.")
            : L.T("Выберите формат — результат ляжет в Загрузки\\Lagoon.");
        ConvertStatus.Visibility = Visibility.Visible;
        Remeasure();
    }

    private async Task ConvertPickedAsync(string format)
    {
        if (_convertBusy || _convertFile == null) return;
        _convertBusy = true;
        ConvertStatus.Visibility = Visibility.Visible;
        try
        {
            var status = new Progress<string>(s => ConvertStatus.Text = s);
            var made = await FileConvert.ConvertAsync(_convertFile, format, status);
            ConvertStatus.Text = L.F("Готово: {0} (в Загрузки\\Lagoon)", Path.GetFileName(made));
            ShowToast("", L.T("Сконвертировано"), Path.GetFileName(made));
        }
        catch (Exception ex)
        {
            Log.Write("convert: " + ex.Message);
            ConvertStatus.Text = ex.Message;
        }
        finally { _convertBusy = false; Remeasure(); }
    }
}
