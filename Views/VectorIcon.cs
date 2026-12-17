using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Lagoon.Views;

/// <summary>Legacy icon identifiers are data, not font characters. The template renders a Path.</summary>
public sealed class VectorIcon : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(VectorIcon), new PropertyMetadata(""));
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
}

public sealed class IconContentSelector : DataTemplateSelector
{
    public DataTemplate? VectorTemplate { get; set; }
    public override DataTemplate? SelectTemplate(object item, DependencyObject container) =>
        item is string s && VectorGeometry.IsIcon(s) ? VectorTemplate : base.SelectTemplate(item, container);
}

public sealed class VectorGeometry : IValueConverter
{
    private const string Circle = "M12 3 A9 9 0 1 1 12 21 A9 9 0 1 1 12 3 Z";
    private const string Sun = "M12 8 A4 4 0 1 1 12 16 A4 4 0 1 1 12 8 Z M12 2 V5 M12 19 V22 M2 12 H5 M19 12 H22 M5 5 L7 7 M17 17 L19 19 M19 5 L17 7 M7 17 L5 19";
    private const string Moon = "M19 15 A8 8 0 1 1 9 5 Q6 15 19 15 Z";
    private const string Cloud = "M6 17 A4 4 0 1 1 6 9 A6 6 0 0 1 17 10 A4 4 0 1 1 18 18 H6";
    private const string Folder = "M3 7 H9 L11 9 H21 V20 H3 Z M3 7 V5 H9 L11 7 H20 V9";
    private const string Note = "M5 3 H15 L19 7 V21 H5 Z M15 3 V7 H19 M8 11 H16 M8 15 H16 M8 18 H13";
    private const string Home = "M3 11 L12 3 L21 11 M5 10 V21 H10 V15 H14 V21 H19 V10";
    private const string Monitor = "M3 4 H21 V17 H3 Z M12 17 V21 M8 21 H16";
    private const string Lock = "M6 10 H18 V21 H6 Z M8 10 V7 A4 4 0 0 1 16 7 V10 M12 14 V17";
    private const string Check = "M5 12 L10 17 L19 7";
    private const string Cross = "M6 6 L18 18 M18 6 L6 18";
    private const string Refresh = "M21 11 A9 9 0 1 0 18 19 M21 4 V11 H14";
    private const string Music = "M9 18 V5 L20 3 V15 M9 18 A3 3 0 1 1 3 18 A3 3 0 0 1 9 18 M20 15 A3 3 0 1 1 14 15 A3 3 0 0 1 20 15";
    private const string Speaker = "M3 9 H7 L12 5 V19 L7 15 H3 Z";
    private const string Mic = "M9 5 A3 3 0 0 1 15 5 V12 A3 3 0 0 1 9 12 Z M6 11 V12 A6 6 0 0 0 18 12 V11 M12 18 V22 M8 22 H16";
    private const string Heart = "M12 20 L4 12 Q0 5 7 4 Q10 4 12 8 Q14 4 17 4 Q24 5 20 12 Z";
    private const string Gamepad = "M7 7 H17 Q20 7 21 11 L22 16 Q22 19 19 18 L16 15 H8 L5 18 Q2 19 2 16 L3 11 Q4 7 7 7 Z M6 11 H10 M8 9 V13 M16 11 H16.2 M19 13 H19.2";
    private const string GridIcon = "M3 3 H10 V10 H3 Z M14 3 H21 V10 H14 Z M3 14 H10 V21 H3 Z M14 14 H21 V21 H14 Z";
    private const string Up = "M5 15 L12 8 L19 15";
    private const string Down = "M5 9 L12 16 L19 9";
    private const string ArrowUp = "M12 21 V3 M5 10 L12 3 L19 10";
    private const string ArrowDown = "M12 3 V21 M5 14 L12 21 L19 14";
    private const string Camera = "M3 7 H7 L9 4 H15 L17 7 H21 V20 H3 Z M12 10 A4 4 0 1 1 12 18 A4 4 0 1 1 12 10 Z";
    private const string TextLines = "M3 5 H21 M3 10 H21 M3 15 H16 M3 20 H12";
    private const string Battery = "M2 7 H20 V17 H2 Z M22 10 V14 M5 10 H15";
    private const string Info = Circle + " M12 11 V17 M12 7 H12.1";
    private static readonly Dictionary<string, Geometry> Cache = new(StringComparer.Ordinal);

    public static bool IsIcon(string s) => s.Length == 1 && (s[0] is >= '\uE000' and <= '\uF8FF' || s is "☀" or "☾" or "⛅" or "☁" or "≋" or "☂" or "❄" or "⛈");

    internal static string? DataFor(string s) => s switch
    {
        "\uE701" => "M3 8 Q12 0 21 8 M6 12 Q12 6 18 12 M9 16 Q12 13 15 16 M12 20 H12.1",
        "\uE702" => "M12 2 V22 L19 15 L5 5 M12 2 L19 9 L5 19",
        "\uE705" or "\uE72E" => Lock,
        "\uE706" or "☀" => Sun,
        "\uE708" or "☾" => Moon,
        "\uE709" => "M3 12 L21 4 L16 21 L12 15 L3 12 Z M12 15 L21 4",
        "\uE70B" => Note,
        "\uE70D" => Down, "\uE70E" => Up,
        "\uE70F" or "\uE76D" => "M4 20 L8 19 L20 7 L16 3 L4 15 Z M14 5 L18 9",
        "\uE710" => "M12 4 V20 M4 12 H20", "\uE711" => Cross,
        "\uE713" => "M12 3 L15 5 L18 5 L19 9 L22 12 L19 15 L18 19 H15 L12 21 L9 19 H6 L5 15 L2 12 L5 9 L6 5 H9 Z M12 8 A4 4 0 1 1 12 16 A4 4 0 1 1 12 8 Z",
        "\uE714" or "\uE7C8" => Camera,
        "\uE715" => "M3 5 H21 V19 H3 Z M3 6 L12 13 L21 6",
        "\uE717" => "M7 2 H17 V22 H7 Z M10 18 H14",
        "\uE718" => "M8 3 H16 M9 3 V10 L5 14 H19 L15 10 V3 M12 14 V22",
        "\uE71A" => "M6 6 H18 V18 H6 Z",
        "\uE71B" or "\uE8C8" => "M8 8 H21 V21 H8 Z M16 8 V3 H3 V16 H8",
        "\uE71D" or "\uE8A9" or "\uECA0" => GridIcon,
        "\uE720" => Mic, "\uEC54" or "\uF781" => Mic + " M3 3 L21 21",
        "\uE721" => "M10 3 A7 7 0 1 1 10 17 A7 7 0 1 1 10 3 Z M15 15 L21 21",
        "\uE722" => "M3 4 H18 L21 7 V21 H3 Z M7 4 V11 H17 V4 M7 21 V15 H17 V21",
        "\uE728" => "M3 12 H21 M12 3 V21 M5 5 L19 19 M19 5 L5 19",
        "\uE72C" or "\uE777" or "\uE895" => Refresh,
        "\uE72D" => "M12 15 V3 M7 8 L12 3 L17 8 M5 12 V21 H19 V12",
        "\uE734" => "M12 2 L5 10 H9 L3 17 H21 L15 10 H19 Z M12 17 V22",
        "\uE736" => "M12 6 Q7 3 3 5 V20 Q8 17 12 20 Q16 17 21 20 V5 Q17 3 12 6 V20",
        "\uE738" => "M5 12 H19", "\uE73E" => Check,
        "\uE73F" => "M3 9 H9 V3 M15 3 V9 H21 M3 15 H9 V21 M21 15 H15 V21",
        "\uE740" or "\uE7A8" or "\uF406" => "M9 3 H3 V9 M15 3 H21 V9 M3 15 V21 H9 M21 15 V21 H15",
        "\uE74A" => ArrowUp, "\uE74B" or "\uE896" => ArrowDown + " M4 21 H20",
        "\uE74D" => "M3 6 H21 M6 6 L7 21 H17 L18 6 M9 6 V3 H15 V6 M10 10 V17 M14 10 V17",
        "\uE74F" => Speaker + " M16 9 L21 15 M21 9 L16 15",
        "\uE750" => "M9 5 H21 V19 H9 L2 12 Z M12 9 L18 15 M18 9 L12 15",
        "\uE753" or "☁" => Cloud, "⛅" => Cloud + " M7 7 L5 3 M12 5 V2 M3 8 H1",
        "\uE756" => "M3 4 H21 V20 H3 Z M7 9 L10 12 L7 15 M12 15 H17",
        "\uE75C" or "\uE7E6" => "M4 15 L13 4 L21 12 L13 21 H9 Z M10 8 L17 15",
        "\uE762" => "M3 6 L5 8 L8 4 M11 6 H21 M3 13 L5 15 L8 11 M11 13 H21 M3 20 H8 M11 20 H21",
        "\uE765" => "M3 5 H21 V19 H3 Z M6 9 H8 M11 9 H13 M16 9 H18 M6 13 H8 M11 13 H13 M16 13 H18 M7 16 H17",
        "\uE767" => "M4 13 V10 A8 8 0 0 1 20 10 V13 M4 12 H8 V20 H4 Z M16 12 H20 V20 H16 Z",
        "\uE768" => "M7 4 L20 12 L7 20 Z", "\uE769" => "M8 5 V19 M16 5 V19",
        "\uE76C" => "M9 4 L17 12 L9 20", "\uE76B" => "M15 4 L7 12 L15 20",
        "\uE774" => "M3 5 H13 M8 2 V5 M5 8 Q8 13 12 15 M11 5 Q10 11 3 15 M13 21 L17 10 L21 21 M15 17 H19",
        "\uE77B" => "M12 3 A4 4 0 1 1 12 11 A4 4 0 1 1 12 3 Z M4 21 V19 Q4 13 12 13 Q20 13 20 19 V21",
        "\uE77F" => "M7 4 H5 V21 H19 V4 H17 M9 3 H15 V7 H9 Z M8 11 H16 M8 15 H16",
        "\uE783" => Battery,
        "\uE787" => "M3 5 H21 V21 H3 Z M3 10 H21 M7 2 V7 M17 2 V7 M7 14 H9 M12 14 H14 M7 18 H9",
        "\uE789" => "M3 7 H21 V19 H3 Z M6 4 H18 M12 11 V15",
        "\uE790" => "M12 3 A9 9 0 1 0 12 21 Q15 21 14 18 Q13 15 17 15 Q21 15 21 12 A9 9 0 0 0 12 3 Z M7 8 H7.1 M12 6 H12.1 M17 8 H17.1 M6 13 H6.1",
        "\uE793" or "\uE7BA" => "M12 3 L22 21 H2 Z M12 9 V14 M12 17 H12.1",
        "\uE7A7" => "M9 4 L3 10 L9 16 M3 10 H15 Q21 10 21 16 V20",
        "\uE7B3" or "\uED1A" => "M2 12 Q12 1 22 12 Q12 23 2 12 Z M12 8 A4 4 0 1 1 12 16 A4 4 0 1 1 12 8 Z" + (s == "\uED1A" ? " M3 3 L21 21" : ""),
        "\uE7E8" => "M12 2 V12 M6 5 A9 9 0 1 0 18 5",
        "\uE7F5" => "M3 12 H21 M14 5 L21 12 L14 19",
        "\uE7F6" => "M6 3 Q3 3 3 7 Q3 15 14 21 Q19 23 21 18 L16 14 L13 17 Q7 13 7 10 L10 7 Z",
        "\uE7FC" => Gamepad,
        "\uE80F" => Home,
        // smart home: a house with signal arcs — not the same house as the Home tab
        "\uF08C" => "M3 12 L10 5 L17 12 M5 11 V20 H15 V11 M14 4 Q18 2 21 5 M15.5 7 Q18 5.5 19.5 7.5",
        "\uE823" => "M2 12 Q7 3 12 12 T22 12 M2 17 Q7 8 12 17 T22 17",
        "\uE838" => "M3 20 H21 M5 17 V12 M10 17 V5 M15 17 V9 M20 17 V3",
        "\uE83F" => "M12 2 L15 9 H22 L16 14 L18 21 L12 17 L6 21 L8 14 L2 9 H9 Z",
        "\uE84A" => "M3 5 H21 V19 H3 Z M3 12 H21 M8 8 H8.1 M8 16 H8.1",
        "\uE859" => "M3 3 H21 V21 H3 Z M7 12 H17 M12 7 V17",
        "\uE892" => "M18 5 L8 12 L18 19 Z M5 5 V19", "\uE893" => "M6 5 L16 12 L6 19 Z M19 5 V19",
        "\uE898" => "M3 12 H21 M12 3 V21", "\uE8A5" => TextLines,
        "\uE8A7" => "M3 6 H21 M6 12 H18 M9 18 H15",
        "\uE8AB" => "M3 3 H21 V21 H3 Z M3 9 H21 M9 9 V21",
        "\uE8B0" => "M3 7 H17 M13 3 L17 7 L13 11 M21 17 H7 M11 13 L7 17 L11 21",
        "\uE8B7" => Folder, "\uE8B8" or "\uEB9F" => "M3 3 H21 V21 H3 Z M3 17 L9 10 L14 15 L17 12 L21 17 M16 6 H16.1",
        "\uE8BB" => "M12 2 L21 6 V13 Q21 18 12 22 Q3 18 3 13 V6 Z",
        "\uE8BD" => "M3 4 H21 V17 H10 L5 21 V17 H3 Z M7 9 H17 M7 13 H14",
        "\uE8D2" => "M3 8 V3 H8 M16 3 H21 V8 M3 16 V21 H8 M21 16 V21 H16 M7 8 H17 M7 12 H17 M7 16 H14",
        "\uE8D6" => Music, "\uE8DA" => "M3 5 H21 V19 H3 Z M8 8 H16 V16 H8 Z",
        "\uE8E3" => "M3 3 H21 V21 H3 Z M12 6 V18 M6 12 H18",
        "\uE8ED" => "M3 4 H21 V20 H3 Z M8 7 V17 M12 7 V17 M16 7 V17",
        "\uE8EE" => "M3 20 H21 M4 17 L10 10 L14 14 L21 4",
        "\uE8EF" => "M3 5 H21 V19 H3 Z M6 8 H10 V16 H6 Z M14 9 H18 M14 13 H18",
        "\uE8FC" => "M4 18 L7 6 H17 L20 18 Z M8 12 H16",
        "\uE909" => "M3 6 H21 V18 H3 Z M9 6 V18 M15 6 V18",
        "\uE916" => Circle + " M12 6 V12 L16 14",
        "\uE91B" => "M3 3 H21 V21 H3 Z M7 7 H10 M7 12 H10 M7 17 H10 M14 7 H17 M14 12 H17 M14 17 H17",
        "\uE93E" => "M3 3 H21 V21 H3 Z M3 13 H21 M13 3 V13",
        "\uE945" => "M12 2 L14 9 L21 12 L14 15 L12 22 L10 15 L3 12 L10 9 Z",
        "\uE946" => Info,
        "\uE950" or "\uE964" => "M6 6 H18 V18 H6 Z M9 9 H15 V15 H9 Z M9 2 V6 M15 2 V6 M9 18 V22 M15 18 V22 M2 9 H6 M2 15 H6 M18 9 H22 M18 15 H22",
        "\uE95E" => "M12 2 Q4 12 4 15 A8 8 0 0 0 20 15 Q20 12 12 2 Z",
        "\uE962" => "M7 3 H17 Q20 3 20 6 V18 Q20 21 17 21 H7 Q4 21 4 18 V6 Q4 3 7 3 Z M12 3 V10 M4 10 H20",
        "\uE993" => Speaker + " M16 10 Q19 12 16 14",
        "\uE994" => Speaker + " M16 8 Q22 12 16 16",
        "\uE995" => Speaker + " M15 8 Q21 12 15 16 M18 5 Q26 12 18 19",
        "\uE9D9" => "M3 4 H21 V20 H3 Z M5 14 H8 L10 8 L13 17 L16 11 H19",
        "\uE9E9" => "M4 3 V21 M12 3 V21 M20 3 V21 M1 9 H7 M9 15 H15 M17 7 H23",
        "\uEA8F" => "M5 17 H19 L17 13 V9 A5 5 0 0 0 7 9 V13 Z M10 20 H14",
        "\uEB51" or "\uEB52" => Heart,
        "\uED14" => "M3 3 H9 V9 H3 Z M15 3 H21 V9 H15 Z M3 15 H9 V21 H3 Z M12 12 H15 V15 H21 V21 H15 V18 H12 Z",
        "\uEDA2" => "M3 5 H21 V19 H3 Z M3 13 H21 M7 16 H7.1 M10 16 H10.1",
        "\uEF3C" => "M4 20 L6 15 L16 5 L19 8 L9 18 Z M13 4 L20 11 M4 20 H8",
        "\uF012" => Folder + " M12 5 V7 M12 10 V12 M12 15 V17",
        "≋" => "M2 6 Q5 3 8 6 T14 6 T22 6 M2 12 Q5 9 8 12 T14 12 T22 12 M2 18 Q5 15 8 18 T14 18 T22 18",
        "☂" => "M2 12 A10 10 0 0 1 22 12 H2 Z M12 12 V19 Q12 23 16 20",
        "❄" => "M12 2 V22 M3 7 L21 17 M3 17 L21 7 M8 4 L12 8 L16 4 M8 20 L12 16 L16 20",
        "⛈" => Cloud + " M13 14 L9 19 H13 L11 23",
        _ => null,
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string s || s.Length == 0) return Geometry.Empty;
        if (Cache.TryGetValue(s, out var existing)) return existing;
        var data = DataFor(s);
        var geometry = data != null ? Geometry.Parse(data) : Geometry.Parse(Info);
        geometry.Freeze();
        Cache[s] = geometry;
        return geometry;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
