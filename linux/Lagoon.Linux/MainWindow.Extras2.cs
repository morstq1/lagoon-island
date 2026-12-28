using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Phone mirror (scrcpy), startup programs, duplicate finder, password leak check and
/// OCR of a clipboard picture. Each says honestly in the UI where the free path ends.
/// </summary>
public partial class MainWindow
{
    // ------------------------------------------------------------------ phone mirror

    private bool _mirrorBusy;

    private async void MirrorUsb_Click(object sender, RoutedEventArgs e) => await MirrorAsync(null);

    private async void MirrorWifi_Click(object sender, RoutedEventArgs e)
    {
        var address = MirrorAddressBox.Text.Trim();
        if (!PhoneMirror.IsAddress(address))
        {
            MirrorStatus.Text = L.T("Введите адрес телефона, например 192.168.1.50 (Настройки → О телефоне → IP, отладка по Wi-Fi включена).");
            MirrorStatus.IsVisible = true;
            Remeasure();
            return;
        }
        await MirrorAsync(address);
    }

    private async Task MirrorAsync(string? wifiAddress)
    {
        if (_mirrorBusy) return;
        _mirrorBusy = true;
        MirrorStatus.IsVisible = true;
        try
        {
            var status = new Progress<string>(s => MirrorStatus.Text = s);
            await PhoneMirror.EnsureAsync(status);
            MirrorStatus.Text = L.T("Открываю экран телефона… Подтвердите отладку на телефоне, если спросит.");
            PhoneMirror.Start(wifiAddress);
        }
        catch (Exception ex)
        {
            Log.Write("phone mirror: " + ex.Message);
            MirrorStatus.Text = L.T("Не получилось. Проверьте кабель, включённую отладку по USB и интернет для первой загрузки scrcpy.");
        }
        finally { _mirrorBusy = false; Remeasure(); }
    }

    // ------------------------------------------------------------------ startup programs

    private void AutostartToggle_Click(object sender, RoutedEventArgs e) =>
        FoldToggle(AutostartToggle, AutostartBody, RefreshAutostart);

    private void RefreshAutostart()
    {
        AutostartListHost.Children.Clear();
        var entries = AutostartList.List();
        if (entries.Count == 0)
            AutostartListHost.Children.Add(ExtraNote(L.T("Программ в автозагрузке не нашлось.")));
        foreach (var entry in entries)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var toggle = Tip(new CheckBox
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource("Switch"), IsChecked = entry.Enabled,
                IsEnabled = entry.CanToggle, VerticalAlignment = VerticalAlignment.Center,
                }, entry.CanToggle ? null : L.T("Запись для всех пользователей — меняется только от администратора"));
            DockPanel.SetDock(toggle, Dock.Right);
            toggle.Click += async (_, _) =>
            {
                bool want = toggle.IsChecked == true;
                if (await MessageBox.ShowAsync(this,
                        want ? L.F("Включить «{0}» в автозагрузке?", entry.Name)
                             : L.F("Выключить «{0}» в автозагрузке? Программа не удалится, её можно включить обратно.", entry.Name),
                        "Lagoon", MessageBoxButton.YesNo, MessageBoxImage.Question,
                        MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    toggle.IsChecked = entry.Enabled;
                    return;
                }
                if (!AutostartList.SetEnabled(entry, want))
                {
                    toggle.IsChecked = entry.Enabled;
                    ShowToast("", L.T("Не получилось"), L.T("Windows не дала изменить автозагрузку."));
                }
            };
            row.Children.Add(toggle);
            var body = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            body.Children.Add(new TextBlock { Text = entry.Name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
            body.Children.Add(new TextBlock
            {
                Text = entry.Source + " · " + entry.Command, Classes = { "Muted" },
                FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis,
            });
            row.Children.Add(body);
            AutostartListHost.Children.Add(row);
        }
        Remeasure();
    }

    // ------------------------------------------------------------------ duplicates

    private bool _dupBusy;

    private async void DuplicatesScan_Click(object sender, RoutedEventArgs e)
    {
        if (_dupBusy) return;
        _dupBusy = true;
        DuplicatesStatus.IsVisible = true;
        DuplicatesList.Children.Clear();
        try
        {
            var status = new Progress<string>(s => DuplicatesStatus.Text = s);
            var groups = await Duplicates.ScanAsync(status);
            if (groups.Count == 0)
            {
                DuplicatesStatus.Text = L.T("Дублей не нашлось.");
            }
            else
            {
                long saving = groups.Sum(g => g.Saving);
                DuplicatesStatus.Text = L.F("Групп дублей: {0}, можно освободить {1}. Удаление — только в Корзину и по подтверждению.",
                    groups.Count, DiskScan.SizeText(saving));
                foreach (var group in groups.Take(30))
                {
                    var head = ExtraNote(L.F("{0} × {1} — экономия {2}",
                        group.Files.Count, DiskScan.SizeText(group.Size), DiskScan.SizeText(group.Saving)));
                    DuplicatesList.Children.Add(head);
                    foreach (var file in group.Files.Skip(1))
                    {
                        var row = new DockPanel { Margin = new Thickness(12, 2, 0, 2) };
                        var del = new Button
                        {
                            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("ToolChip"), Content = L.T("В Корзину"),
                            Padding = new Thickness(10, 3, 10, 3),
                        };
                        DockPanel.SetDock(del, Dock.Right);
                        var path = file;
                        del.Click += async (_, _) =>
                        {
                            if (await MessageBox.ShowAsync(this,
                                    L.F("Отправить в Корзину?\n{0}", path), "Lagoon",
                                    MessageBoxButton.YesNo, MessageBoxImage.Question,
                                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
                            if (DiskScan.Recycle(path)) row.IsVisible = false;
                            else ShowToast("", L.T("Не получилось"), L.T("Файл не отправился в Корзину."));
                            Remeasure();
                        };
                        row.Children.Add(del);
                        row.Children.Add(new TextBlock
                        {
                            Text = file, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
                        });
                        DuplicatesList.Children.Add(row);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("duplicates: " + ex.Message);
            DuplicatesStatus.Text = L.T("Сканирование не удалось.");
        }
        finally { _dupBusy = false; Remeasure(); }
    }

    // ------------------------------------------------------------------ password leaks

    private async void CheckLeaks_Click(object? sender, RoutedEventArgs e)
    {
        TouchVault();
        var entries = _vault.Entries.Where(en => en.Password.Length > 0).ToList();
        if (entries.Count == 0)
        {
            ShowToast("", L.T("Проверка утечек"), L.T("В хранилище пока нет паролей."));
            return;
        }
        ShowToast("", L.T("Проверка утечек"), L.T("Проверяю по базе Have I Been Pwned…"));
        try
        {
            var leaked = new List<string>();
            foreach (var entry in entries)
            {
                int n = await PwnedPasswords.CheckAsync(entry.Password);
                if (n > 0) leaked.Add(L.F("{0} — встречался {1} раз", entry.Title, n));
            }
            ShowToast("", L.T("Проверка утечек"),
                leaked.Count == 0
                    ? L.T("Ни один пароль из хранилища в известных утечках не нашёлся.")
                    : L.F("В утечках нашлись: {0}. Эти пароли стоит сменить.", string.Join("; ", leaked.Take(5))),
                ms: 9000, keep: true);
        }
        catch (Exception ex)
        {
            Log.Write("pwned check: " + ex.GetType().Name);
            ShowToast("", L.T("Проверка утечек"), L.T("Нет связи с базой утечек — попробуйте позже."));
        }
    }

    // ------------------------------------------------------------------ OCR of a clipboard picture

    private async Task OcrClipboardAsync()
    {
        BitmapSource? img = null;
        try { if (System.Windows.Clipboard.ContainsImage()) img = System.Windows.Clipboard.GetImage(); } catch { /* clipboard busy */ }
        if (img == null)
        {
            ShowToast("", L.T("В буфере нет картинки"),
                L.T("Скопируйте картинку или скриншот, затем нажмите «Текст с картинки»."));
            return;
        }
        try
        {
            var text = await CaptureService.RecognizeTextAsync(img);
            if (text.Length == 0)
            {
                ShowToast("", L.T("Текст не найден"), L.T("На картинке из буфера текста не нашлось."));
                return;
            }
            OpenTab(TabClip);
            TextToolsBox.Text = text;
            TextToolsStatus.Text = L.T("Текст с картинки — можно скопировать кнопкой выше");
        }
        catch (Exception ex)
        {
            Log.Write("ocr clipboard: " + ex.Message);
            ShowToast("", L.T("Не получилось"), ex.Message);
        }
    }
}
