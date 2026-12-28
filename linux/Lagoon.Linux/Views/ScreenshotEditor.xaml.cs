using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using System.Windows.Controls;
using System.Windows.Ink;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// Screenshot editor: pen/marker/eraser over the frozen picture, OCR, translate, QR — as on Windows.
/// Linux additions the task asked for: arrows, text labels and crop (Arrow_Click/Text_Click/Crop_Click,
/// SetTool, AddTextAnnotation); the .axaml toolbar does not have buttons for them yet, so they are
/// reachable from code until the toolbar grows them. The axaml's Ink is a plain Canvas, so the shim
/// InkCanvas (Compat/WpfControls.cs) lives inside it.
/// </summary>
public partial class ScreenshotEditor : Window
{
    private BitmapSource _image;
    private readonly InkCanvas _ink = new();
    private readonly Stack<object> _undo = new();   // Stroke or TextAnnotation
    private Color _color = Color.FromRgb(0xFF, 0x45, 0x3A);
    private bool _marker;
    private string? _ocrText;
    private string? _link;

    public ScreenshotEditor() : this(new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(1, 1))) { }

    public ScreenshotEditor(BitmapSource image)
    {
        InitializeComponent();
        Loc.TranslateTree(this);
        _image = image;

        Picture.Source = image;
        Surface.Width = Picture.Width = Ink.Width = _ink.Width = image.PixelSize.Width;
        Surface.Height = Picture.Height = Ink.Height = _ink.Height = image.PixelSize.Height;
        Ink.Children.Add(_ink);

        // fit the picture into ~80% of the screen
        var screen = Screens.Primary;
        var work = screen?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
        double scaling = screen?.Scaling ?? 1;
        double w = image.PixelSize.Width / scaling, h = image.PixelSize.Height / scaling;
        double k = Math.Min(1, Math.Min(work.Width / scaling * 0.8 / w, (work.Height / scaling * 0.8 - 120) / h));
        // the toolbar needs ~640 px; small crops are centred inside
        CanvasHost.Width = Math.Max(640, w * k);
        CanvasHost.Height = Math.Max(160, h * k);
        Zoom.MaxWidth = w * Math.Max(k, 1);
        Zoom.MaxHeight = h * Math.Max(k, 1);

        _ink.StrokeCollected += (_, e) => _undo.Push(e.Stroke);
        _ink.TextPlaced += note => _undo.Push(note);
        _ink.CropSelected += ApplyCrop;
        ApplyPen();

        KeyDown += OnKeyDown;
        Loaded += (_, _) => Activate();
    }

    private double PixelsPerScreenUnit => _image.PixelSize.Width / Math.Max(1, CanvasHost.Width);

    private void ApplyPen()
    {
        _ink.EditingMode = InkCanvasEditingMode.Ink;
        _ink.Tool = _marker ? InkTool.Marker : InkTool.Pen;
        double size = (_marker ? 18 : 4) * PixelsPerScreenUnit;
        _ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = _marker ? Color.FromArgb(0x70, _color.R, _color.G, _color.B) : _color,
            Width = size,
            Height = size,
            FitToCurve = true,
            IsHighlighter = _marker,
            StylusTip = _marker ? StylusTip.Rectangle : StylusTip.Ellipse,
        };
        PenButton.Opacity = _marker ? 0.5 : 1;
        MarkerButton.Opacity = _marker ? 1 : 0.5;
        EraserButton.Opacity = 0.5;
    }

    /// <summary>Switch tool from code (the toolbar has no arrow/text/crop buttons yet).</summary>
    public void SetTool(InkTool tool, string? text = null)
    {
        switch (tool)
        {
            case InkTool.Pen: _marker = false; ApplyPen(); break;
            case InkTool.Marker: _marker = true; ApplyPen(); break;
            case InkTool.Eraser: Eraser_Click(this, new RoutedEventArgs()); break;
            case InkTool.Arrow:
                ApplyPen();
                _ink.Tool = InkTool.Arrow;
                break;
            case InkTool.Text:
                ApplyPen();
                _ink.Tool = InkTool.Text;
                _ink.PendingText = text ?? "";
                _ink.PendingTextSize = 28 * PixelsPerScreenUnit;
                break;
            case InkTool.Crop:
                _ink.EditingMode = InkCanvasEditingMode.Ink;
                _ink.Tool = InkTool.Crop;
                break;
        }
    }

    /// <summary>Put a text label on the picture at picture-pixel coordinates.</summary>
    public void AddTextAnnotation(string text, Point at)
    {
        var note = new TextAnnotation(text, at, _color, 28 * PixelsPerScreenUnit);
        _ink.Texts.Add(note);
        _undo.Push(note);
        _ink.InvalidateVisual();
    }

    private void ApplyCrop(Rect rect)
    {
        var px = new PixelRect(
            Math.Clamp((int)Math.Round(rect.X), 0, _image.PixelSize.Width - 1),
            Math.Clamp((int)Math.Round(rect.Y), 0, _image.PixelSize.Height - 1),
            Math.Clamp((int)Math.Round(rect.Width), 1, _image.PixelSize.Width),
            Math.Clamp((int)Math.Round(rect.Height), 1, _image.PixelSize.Height));
        px = px.Intersect(new PixelRect(_image.PixelSize));
        if (px.Width < 4 || px.Height < 4) return;

        var cropped = new RenderTargetBitmap(px.Size);
        using (var dc = cropped.CreateDrawingContext())
            dc.DrawImage(new CroppedBitmap(_image, px), new Rect(0, 0, px.Width, px.Height));
        _image = cropped;
        Picture.Source = _image;
        Surface.Width = Picture.Width = Ink.Width = _ink.Width = px.Width;
        Surface.Height = Picture.Height = Ink.Height = _ink.Height = px.Height;

        // drawings move with the picture
        foreach (var stroke in _ink.Strokes)
            for (int i = 0; i < stroke.Points.Count; i++)
                stroke.Points[i] = new Point(stroke.Points[i].X - px.X, stroke.Points[i].Y - px.Y);
        foreach (var note in _ink.Texts)
            note.Position = new Point(note.Position.X - px.X, note.Position.Y - px.Y);
        _ink.InvalidateVisual();
        ApplyPen();
    }

    private void Color_Click(object sender, RoutedEventArgs e)
    {
        _color = (Color)ColorConverter.ConvertFromString((string)((Button)sender).Tag!);
        ApplyPen();
    }

    private void Pen_Click(object sender, RoutedEventArgs e) { _marker = false; ApplyPen(); }
    private void Marker_Click(object sender, RoutedEventArgs e) { _marker = true; ApplyPen(); }
    private void Arrow_Click(object sender, RoutedEventArgs e) => SetTool(InkTool.Arrow);
    private void Text_Click(object sender, RoutedEventArgs e) => SetTool(InkTool.Text, ResultText.Text);
    private void Crop_Click(object sender, RoutedEventArgs e) => SetTool(InkTool.Crop);

    private void Eraser_Click(object sender, RoutedEventArgs e)
    {
        _ink.EditingMode = InkCanvasEditingMode.EraseByStroke;
        _ink.Tool = InkTool.Eraser;
        EraserButton.Opacity = 1;
        PenButton.Opacity = MarkerButton.Opacity = 0.5;
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        while (_undo.Count > 0)
        {
            switch (_undo.Pop())
            {
                case Stroke s when _ink.Strokes.Contains(s):
                    _ink.Strokes.Remove(s);
                    _ink.InvalidateVisual();
                    return;
                case TextAnnotation note when _ink.Texts.Contains(note):
                    _ink.Texts.Remove(note);
                    _ink.InvalidateVisual();
                    return;
            }
        }
    }

    /// <summary>Picture + drawings at full resolution.</summary>
    private BitmapSource Render()
    {
        var rtb = new RenderTargetBitmap(_image.PixelSize);
        using (var dc = rtb.CreateDrawingContext())
        {
            dc.DrawImage(_image, new Rect(0, 0, _image.PixelSize.Width, _image.PixelSize.Height));
            _ink.DrawInk(dc);
        }
        return rtb;
    }

    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        // Avalonia's clipboard has no SetImage; offer PNG bytes as image/png.
        // Whether the receiving app accepts that target depends on the X11/Wayland
        // clipboard bridge — untested live, hence the honest failure toast.
        try
        {
            using var ms = new MemoryStream();
            Render().Save(ms);
            var data = new DataObject();
            data.Set("image/png", ms.ToArray());
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard
                ?? throw new InvalidOperationException("no clipboard");
            await clipboard.SetDataObjectAsync(data);
            Flash(L.T("Скопировано"));
        }
        catch { Flash(L.T("Буфер обмена занят")); }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var path = CaptureService.SavePng(Render());
        Flash(L.T("Сохранено"));
        if (Settings.Current.ScreenshotReveal) CaptureService.Reveal(path);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Ocr_Click(object sender, RoutedEventArgs e) => await RunOcrAsync();

    public async Task RunOcrAsync()
    {
        ShowResult(L.T("ТЕКСТ"), L.T("Распознаю…"));
        try
        {
            _ocrText = await CaptureService.RecognizeTextAsync(_image);
            ShowResult(L.T("ТЕКСТ"), _ocrText.Length > 0 ? _ocrText : L.T("Текст не найден"));
        }
        catch (Exception ex) { ShowResult(L.T("ТЕКСТ"), ex.Message); }
    }

    private async void Translate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_ocrText)) await RunOcrAsync();
        if (string.IsNullOrEmpty(_ocrText)) return;
        var to = Settings.Current.TranslateTarget;
        ShowResult(L.T("ПЕРЕВОД"), L.T("Перевожу…"));
        try
        {
            var (text, from, target) = await CaptureService.TranslateDetailedAsync(_ocrText, to);
            ShowResult(L.F("ПЕРЕВОД {0} → {1}", from.ToUpperInvariant(), target.ToUpperInvariant()), text);
        }
        catch { ShowResult(L.T("ПЕРЕВОД"), L.T("Нет связи с сервисом перевода")); }
    }

    private void Qr_Click(object sender, RoutedEventArgs e)
    {
        var text = CaptureService.DecodeQr(_image);
        _link = Services.SafeShell.IsWebUrl(text) ? text : null;
        ShowResult(L.T("QR-КОД"), text ?? L.T("QR-код не найден"));
    }

    private void ShowResult(string title, string text)
    {
        ResultPanel.IsVisible = true;
        ResultTitle.Text = title;
        ResultText.Text = text;
        OpenLinkButton.IsVisible = _link != null && title.StartsWith("QR");
    }

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        try { this.SetClipboardText(ResultText.Text ?? ""); Flash(L.T("Скопировано")); }
        catch (Exception ex) { Log.Write("screenshot editor: copy text: " + ex.GetType().Name + ": " + ex.Message); }
    }

    private void OpenLink_Click(object sender, RoutedEventArgs e)
    {
        Services.SafeShell.OpenUrl(_link);
    }

    private void Flash(string text) =>
        ((Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow)
            ?.ShowToast("", text, null);

    private void Toolbar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.Source is Control c && c.FindAncestorOfType<Button>() != null) return;
        BeginMoveDrag(e);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.Z && ctrl) Undo_Click(this, e);
        else if (e.Key == Key.C && ctrl && !ResultText.IsKeyboardFocusWithin) Copy_Click(this, e);
        else if (e.Key == Key.S && ctrl) Save_Click(this, e);
    }
}
