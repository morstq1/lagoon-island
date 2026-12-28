// Подсказки в стиле WPF-инициализаторов: Tip(new Button { ... }, "текст")
// вместо несуществующего в Avalonia свойства ToolTip в object initializer.
namespace Lagoon.Compat;

public static class TipHelper
{
    public static T Tip<T>(T control, object? tip) where T : Avalonia.Controls.Control
    {
        Avalonia.Controls.ToolTip.SetTip(control, tip);
        return control;
    }
}
