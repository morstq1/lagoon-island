using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Lagoon.Services;

namespace Lagoon;

/// <summary>Wi-Fi QR for guests (Files tab). The password lives only in the box - never saved, never logged.</summary>
public partial class MainWindow
{
    private BitmapSource? _wifiQr;

    private BitmapSource? BuildWifiQr()
    {
        string ssid = WifiSsidBox.Text.Trim();
        if (ssid.Length == 0)
        {
            ShowToast("\uE7BA", L.T("QR для Wi-Fi"), L.T("Введите название сети (SSID)."));
            return null;
        }
        string security = WifiWep.IsChecked == true ? "WEP" : WifiOpen.IsChecked == true ? "nopass" : "WPA";
        _wifiQr = TextTools.QrCode(WifiQr.Payload(ssid, WifiPassBox.Password, security));
        WifiQrImage.Source = _wifiQr;
        WifiQrFrame.Visibility = Visibility.Visible;
        Remeasure();
        return _wifiQr;
    }

    private void WifiQrShow_Click(object sender, RoutedEventArgs e) => BuildWifiQr();

    private void WifiQrSave_Click(object sender, RoutedEventArgs e)
    {
        if (BuildWifiQr() is not { } qr) return;
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Lagoon");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "wifi-qr.png");
            using var fs = File.Create(path);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(qr));
            enc.Save(fs);
            ShowToast("\uE73E", L.T("QR для Wi-Fi"), L.F("Сохранено: {0}", path));
        }
        catch (Exception ex)
        {
            ShowToast("\uE7BA", L.T("QR для Wi-Fi"), L.F("Не удалось сохранить: {0}", ex.Message));
        }
    }

    private void WifiQrCopy_Click(object sender, RoutedEventArgs e)
    {
        if (BuildWifiQr() is not { } qr) return;
        try
        {
            Clipboard.SetImage(qr);
            ShowToast("\uE73E", L.T("QR для Wi-Fi"), L.T("Картинка QR скопирована."));
        }
        catch (Exception ex)
        {
            ShowToast("\uE7BA", L.T("QR для Wi-Fi"), L.F("Не удалось скопировать: {0}", ex.Message));
        }
    }
}
