namespace Lagoon;

/// <summary>
/// Linux-специфика главного окна: WPF-свойства Left/Top/WindowStyle/ResizeMode,
/// которых у Avalonia Window нет, выражены через Position/SystemDecorations/CanResize.
/// Позиция на Wayland — на усмотрение композитора (честно: там остров может не встать
/// сверху по центру, полноценная пилюля — X11 или layer-shell композиторы).
/// </summary>
public partial class MainWindow
{
    /// <summary>Масштаб экрана (WPF DpiScaleX): RenderScaling окна Avalonia.</summary>
    private double DpiScale => RenderScaling <= 0 ? 1 : RenderScaling;

    // Avalonia Position обновляется только по ConfigureNotify от WM: пара
    // Left=…; Top=… подряд затирала X старым значением. Держим желаемую
    // позицию сами и синхронизируемся по PositionChanged.
    private Avalonia.PixelPoint? _desiredPos;
    private bool _posWatching;

    private void WatchPosition()
    {
        if (_posWatching) return;
        _posWatching = true;
        PositionChanged += (_, e) => _desiredPos = e.Point;
    }

    public double Left
    {
        get => (_desiredPos?.X ?? Position.X) / DpiScale;
        set
        {
            WatchPosition();
            _desiredPos = new Avalonia.PixelPoint((int)Math.Round(value * DpiScale), _desiredPos?.Y ?? Position.Y);
            Position = _desiredPos.Value;
        }
    }

    public double Top
    {
        get => (_desiredPos?.Y ?? Position.Y) / DpiScale;
        set
        {
            WatchPosition();
            _desiredPos = new Avalonia.PixelPoint(_desiredPos?.X ?? Position.X, (int)Math.Round(value * DpiScale));
            Position = _desiredPos.Value;
        }
    }

    public System.Windows.WindowStyle WindowStyle
    {
        get => SystemDecorations == Avalonia.Controls.SystemDecorations.None
            ? System.Windows.WindowStyle.None : System.Windows.WindowStyle.SingleBorderWindow;
        set => SystemDecorations = value == System.Windows.WindowStyle.None
            ? Avalonia.Controls.SystemDecorations.None : Avalonia.Controls.SystemDecorations.Full;
    }

    public System.Windows.ResizeMode ResizeMode
    {
        get => CanResize ? System.Windows.ResizeMode.CanResize : System.Windows.ResizeMode.NoResize;
        set => CanResize = value != System.Windows.ResizeMode.NoResize;
    }
}

public partial class MainWindow
{
    // Именованные трансформы из WPF XAML (x:Name на Transform в Avalonia не работает):
    // достаём те же объекты из TransformGroup хостов в том же порядке, что в оригинале.
    private Avalonia.Media.ScaleTransform IslandScale =>
        (Avalonia.Media.ScaleTransform)((Avalonia.Media.TransformGroup)Island.RenderTransform!).Children[0];
    private Avalonia.Media.SkewTransform IslandSkew =>
        (Avalonia.Media.SkewTransform)((Avalonia.Media.TransformGroup)Island.RenderTransform!).Children[1];
    private Avalonia.Media.TranslateTransform IslandShift =>
        (Avalonia.Media.TranslateTransform)((Avalonia.Media.TransformGroup)Island.RenderTransform!).Children[2];
    private Avalonia.Media.ScaleTransform EyesScale =>
        (Avalonia.Media.ScaleTransform)((Avalonia.Media.TransformGroup)Eyes.RenderTransform!).Children[0];
    private Avalonia.Media.TranslateTransform EyesShift =>
        (Avalonia.Media.TranslateTransform)((Avalonia.Media.TransformGroup)Eyes.RenderTransform!).Children[1];
    private Avalonia.Media.TranslateTransform LyricCurShift =>
        (Avalonia.Media.TranslateTransform)LyricCur.RenderTransform!;
}

public partial class MainWindow
{
    /// <summary>WPF BitmapImage с DecodePixelWidth: декодирование сразу в нужную ширину.</summary>
    private static Avalonia.Media.Imaging.Bitmap LoadBitmap(string path, int decodeWidth = 0)
    {
        using var fs = System.IO.File.OpenRead(path);
        return decodeWidth > 0
            ? Avalonia.Media.Imaging.Bitmap.DecodeToWidth(fs, decodeWidth)
            : new Avalonia.Media.Imaging.Bitmap(fs);
    }

    private static Avalonia.Media.Imaging.Bitmap LoadBitmapUri(Uri uri, int decodeWidth = 0)
    {
        if (uri.IsFile) return LoadBitmap(uri.LocalPath, decodeWidth);
        using var stream = Avalonia.Platform.AssetLoader.Open(uri);
        return decodeWidth > 0
            ? Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, decodeWidth)
            : new Avalonia.Media.Imaging.Bitmap(stream);
    }
}

public partial class MainWindow
{
    /// <summary>Avalonia Key → Windows virtual-key code (формат хранения сочетаний тот же, что в Windows).</summary>
    private static uint VirtualKeyFromAvalonia(Avalonia.Input.Key key)
    {
        var name = key.ToString();
        if (name.Length == 2 && name[0] == 'D' && char.IsDigit(name[1])) name = name[1].ToString();
        name = name switch
        {
            "Back" => "Backspace",
            "Return" => "Enter",
            "Escape" => "Esc",
            "OemSemicolon" or "Oem1" => ";",
            "OemPlus" => "=",
            "OemComma" => ",",
            "OemMinus" => "-",
            "OemPeriod" => ".",
            "OemQuestion" or "Oem2" => "/",
            "OemTilde" or "Oem3" => "`",
            "OemOpenBrackets" or "Oem4" => "[",
            "OemPipe" or "Oem5" => "\\",
            "OemCloseBrackets" or "Oem6" => "]",
            "OemQuotes" or "Oem7" => "'",
            "Multiply" => "Num*",
            "Add" => "Num+",
            "Subtract" => "Num-",
            "Decimal" => "Num.",
            "Divide" => "Num/",
            _ => name,
        };
        return Services.Hotkeys.TryKeyCode(name, out var vk) ? vk : 0;
    }

    private static Avalonia.Input.KeyGesture? ParseGesture(string text)
    {
        try { return Avalonia.Input.KeyGesture.Parse(text.Replace("Win+", "Meta+")); }
        catch { return null; }
    }
}
