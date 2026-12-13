using System.Windows;
using System.Windows.Controls;

namespace Lagoon;

/// <summary>
/// The System page's own menus: Система (control centre + the PC's state), Обслуживание (fixes,
/// autostart, screen time, notifications, backup) and Сеть и файлы (network, Zapret, Wi-Fi
/// passwords, disk cleanup, duplicates) — instead of one long sheet of every card at once.
/// </summary>
public partial class MainWindow
{
    private void SystemSub_Checked(object sender, RoutedEventArgs e)
    {
        if (SystemMainPanel == null) return;   // during InitializeComponent
        SystemMainPanel.Visibility = SystemSubMain.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SystemCarePanel.Visibility = SystemSubCare.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SystemNetPanel.Visibility = SystemSubNet.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SystemTasksPanel.Visibility = SystemSubTasks.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TaskManagerVisible(SystemSubTasks.IsChecked == true);
        PagesScroll?.ScrollToTop();
        Remeasure();
    }
}
