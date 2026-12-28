// Остальные WPF-имена, нужные корню MainWindow: SystemParameters (экраны),
// VisualTreeHelper/LogicalTreeHelper, EventManager, AutomationProperties,
// TextElement, DragDropEffects/DataFormats, RoutedEventHandler.
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Lagoon.Compat
{
    public delegate void RoutedEventHandler(object sender, Avalonia.Interactivity.RoutedEventArgs e);

    [Flags]
    public enum DragDropEffects { None = 0, Copy = 1, Move = 2, Link = 4, Scroll = unchecked((int)0x80000000), All = Copy | Move | Link }

    public static class DataFormats
    {
        public const string FileDrop = "FileDrop";
        public const string Text = "Text";
        public const string UnicodeText = "UnicodeText";
    }
}

namespace System.Windows
{
    /// <summary>Экраны как в WPF SystemParameters, но из Avalonia Screens главного окна.
    /// До открытия окна — честные нули/1920×1080 запасной вариант не выдумываем: 0.</summary>
    public static class SystemParameters
    {
        private static Avalonia.Platform.Screen? Primary =>
            (Avalonia.Application.Current?.ApplicationLifetime
                as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)
                ?.MainWindow?.Screens is { } screens
                ? screens.Primary ?? screens.All.FirstOrDefault()   // Xvfb/некоторые WM не помечают primary
                : null;
        private static IReadOnlyList<Avalonia.Platform.Screen> All =>
            (Avalonia.Application.Current?.ApplicationLifetime
                as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)
                ?.MainWindow?.Screens?.All ?? Array.Empty<Avalonia.Platform.Screen>();

        public static double PrimaryScreenWidth => Primary is { } p ? p.Bounds.Width / p.Scaling : 0;
        public static double PrimaryScreenHeight => Primary is { } p ? p.Bounds.Height / p.Scaling : 0;
        public static double VirtualScreenLeft => All.Count == 0 ? 0 : All.Min(s => s.Bounds.X / s.Scaling);
        public static double VirtualScreenTop => All.Count == 0 ? 0 : All.Min(s => s.Bounds.Y / s.Scaling);
        public static double VirtualScreenWidth => All.Count == 0 ? 0
            : All.Max(s => (s.Bounds.X + s.Bounds.Width) / s.Scaling) - VirtualScreenLeft;
        public static double VirtualScreenHeight => All.Count == 0 ? 0
            : All.Max(s => (s.Bounds.Y + s.Bounds.Height) / s.Scaling) - VirtualScreenTop;
        public static Rect WorkArea => Primary is { } p
            ? new Rect(p.WorkingArea.X / p.Scaling, p.WorkingArea.Y / p.Scaling,
                       p.WorkingArea.Width / p.Scaling, p.WorkingArea.Height / p.Scaling)
            : new Rect();
    }

    public static class LogicalTreeHelper
    {
        public static DependencyObject? GetParent(DependencyObject current) =>
            (current as Avalonia.LogicalTree.ILogical)?.LogicalParent as DependencyObject;
        public static System.Collections.IEnumerable GetChildren(DependencyObject current) =>
            (current as Avalonia.LogicalTree.ILogical)?.LogicalChildren ?? Enumerable.Empty<object>();
    }

    public static class EventManager
    {
        private static readonly List<(Type Type, Avalonia.Interactivity.RoutedEvent Event, Delegate Handler)> Handlers = new();

        /// <summary>WPF class handler: Avalonia не имеет точного аналога; подписываемся
        /// на событие у уже существующих окон и у будущих через AttachedToVisualTree
        /// на уровне приложения — здесь храним и применяем к главному окну и его дереву
        /// при регистрации и при открытии меню (ContextMenu.OpenedEvent ловится через
        /// глобальную подписку Avalonia на RoutedEvent у типа).</summary>
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, HashSet<int>> Attached = new();

        /// <summary>Прикрепить зарегистрированные class handlers ко всем уже
        /// существующим экземплярам в дереве root (меню из XAML и т.п.).</summary>
        public static void AttachAll(Avalonia.Interactivity.Interactive root)
        {
            var all = new List<object> { root };
            if (root is Avalonia.LogicalTree.ILogical logical)
                all.AddRange(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(logical));
            foreach (var obj in all)
            {
                for (int i = 0; i < Handlers.Count; i++)
                {
                    var (type, ev, handler) = Handlers[i];
                    if (!type.IsInstanceOfType(obj) || obj is not Avalonia.Interactivity.Interactive interactive) continue;
                    var set = Attached.GetOrCreateValue(obj);
                    if (!set.Add(i)) continue;
                    interactive.AddHandler(ev, (object? s, Avalonia.Interactivity.RoutedEventArgs e) =>
                    {
                        if (s != null && type.IsInstanceOfType(s)) handler.DynamicInvoke(s, e);
                    }, Avalonia.Interactivity.RoutingStrategies.Bubble | Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
                }
            }
        }

        public static void RegisterClassHandler(Type classType, Avalonia.Interactivity.RoutedEvent routedEvent, Delegate handler)
        {
            Handlers.Add((classType, routedEvent, handler));
            // Avalonia: подписка на событие для всех элементов типа через
            // InputElement.AddHandler на главном окне с bubble/tunnel не ловит чужие
            // popup-окна; поэтому вешаем обработчик на событие самого типа, если это
            // ContextMenu: Avalonia поднимает Opened/Closed как RoutedEvent от меню.
            if (Avalonia.Application.Current?.ApplicationLifetime
                    is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime life
                && life.MainWindow is { } main)
            {
                main.AddHandler(routedEvent, (object? s, Avalonia.Interactivity.RoutedEventArgs e) =>
                {
                    if (s != null && classType.IsInstanceOfType(s))
                        handler.DynamicInvoke(s, e);
                }, Avalonia.Interactivity.RoutingStrategies.Bubble | Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
            }
        }
    }
}

namespace System.Windows.Media
{
    public static class VisualTreeHelper
    {
        public static DependencyObject? GetParent(DependencyObject reference) =>
            (reference as Visual)?.GetVisualParent();
        public static int GetChildrenCount(DependencyObject reference) =>
            reference is Visual v ? v.GetVisualChildren().Count() : 0;
        public static DependencyObject GetChild(DependencyObject reference, int childIndex) =>
            ((Visual)reference).GetVisualChildren().ElementAt(childIndex);
        public static Vector GetOffset(Visual reference) => new(reference.Bounds.X, reference.Bounds.Y);
        public static DpiScale GetDpi(Visual reference) =>
            new(TopLevel.GetTopLevel(reference)?.RenderScaling ?? 1);
    }

    public readonly struct DpiScale
    {
        public DpiScale(double scale) { DpiScaleX = scale; DpiScaleY = scale; }
        public double DpiScaleX { get; }
        public double DpiScaleY { get; }
    }
}

namespace System.Windows.Automation
{
    public static class AutomationProperties
    {
        public static void SetName(AvaloniaObject element, string name)
        {
            if (element is Avalonia.StyledElement styled)
                Avalonia.Automation.AutomationProperties.SetName(styled, name);
        }
        public static string? GetName(AvaloniaObject element) =>
            element is Avalonia.StyledElement styled ? Avalonia.Automation.AutomationProperties.GetName(styled) : null;
    }
}

namespace System.Windows.Media.Imaging
{
    public enum BitmapCacheOption { Default, OnLoad, OnDemand, None }
    [Flags]
    public enum BitmapCreateOptions { None = 0, PreservePixelFormat = 1, DelayCreation = 2, IgnoreColorProfile = 4, IgnoreImageCache = 8 }
}

namespace System.Windows.Media
{
    /// <summary>WPF render tier: на Linux tier 2, если есть GPU-устройство /dev/dri, иначе 0.</summary>
    public static class RenderCapability
    {
        public static int Tier => Directory.Exists("/dev/dri") ? 2 << 16 : 0;
    }
}
