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
        SystemMainPanel.IsVisible = SystemSubMain.IsChecked == true;
        SystemCarePanel.IsVisible = SystemSubCare.IsChecked == true;
        SystemNetPanel.IsVisible = SystemSubNet.IsChecked == true;
        SystemTasksPanel.IsVisible = SystemSubTasks.IsChecked == true;
        TaskManagerVisible(SystemSubTasks.IsChecked == true);
        PagesScroll?.ScrollToTop();
        Remeasure();
    }
}
