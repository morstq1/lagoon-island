using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The island's own task manager: the "Процессы" menu inside System. Apps with windows first,
/// background processes after, same-name processes folded into one group with sums (click to
/// unfold). Refreshes every 1.5 s only while the menu is open; at rest it costs nothing.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _taskTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private bool _taskBuilt, _taskPaused, _taskBusy, _taskDesc = true;
    private TaskManager.SortKey _taskSort = TaskManager.SortKey.Cpu;
    private readonly HashSet<string> _taskOpen = new(StringComparer.OrdinalIgnoreCase);
    private TaskManager.Proc? _taskSelected;
    private bool _taskKillArmed;
    private StackPanel _taskRows = null!;
    private TextBox _taskSearch = null!;
    private TextBlock _taskHead = null!, _taskNote = null!;
    private StackPanel _taskActions = null!;
    private readonly Series _taskCpuHist = new(60), _taskRamHist = new(60), _taskNetHist = new(60);
    private long _taskNetPrev;
    private DateTime _taskNetAt;
    private Canvas _taskCpuGraph = null!, _taskRamGraph = null!, _taskNetGraph = null!;
    private TextBlock _taskCpuVal = null!, _taskRamVal = null!, _taskNetVal = null!;

    private void OpenTaskManager()
    {
        OpenTab(TabSystem);
        SystemSubTasks.IsChecked = true;
    }

    /// <summary>Called from the System menu switch: build once, run only while visible.</summary>
    private void TaskManagerVisible(bool visible)
    {
        if (visible && !_taskBuilt) BuildTaskManager();
        if (visible)
        {
            _taskTimer.Tick -= TaskTick;
            _taskTimer.Tick += TaskTick;
            _taskTimer.Start();
            _ = RefreshTasksAsync();
        }
        else _taskTimer.Stop();
    }

    private void TaskTick(object? sender, EventArgs e)
    {
        if (_taskPaused || _mode != Mode.Expanded || TabSystem.IsChecked != true
            || SystemSubTasks.IsChecked != true) return;
        _ = RefreshTasksAsync();
    }

    private FrameworkElement GraphTile(string caption, out Canvas graph, out TextBlock value)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = caption, Style = (Style)FindResource("Caption") });
        value = new TextBlock { Text = "—", FontSize = 15, Margin = new Thickness(0, 2, 0, 2) };
        stack.Children.Add(value);
        graph = new Canvas { Height = 34 };
        stack.Children.Add(graph);
        return new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(3, 0, 3, 8), Child = stack };
    }

    private void BuildTaskManager()
    {
        _taskBuilt = true;
        var root = SystemTasksPanel;
        root.Children.Clear();

        var graphs = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 0, -3, 0) };
        graphs.Children.Add(GraphTile(L.T("ПРОЦЕССОР"), out _taskCpuGraph, out _taskCpuVal));
        graphs.Children.Add(GraphTile(L.T("ПАМЯТЬ"), out _taskRamGraph, out _taskRamVal));
        graphs.Children.Add(GraphTile(L.T("СЕТЬ"), out _taskNetGraph, out _taskNetVal));
        root.Children.Add(graphs);

        var bar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _taskSearch = new TextBox { Height = 30 };
        _taskSearch.TextChanged += (_, _) => _ = RefreshTasksAsync(keepData: true);
        bar.Children.Add(_taskSearch);
        var pause = Ghost(L.T("Пауза"));
        pause.Margin = new Thickness(8, 0, 0, 0);
        pause.Click += (_, _) =>
        {
            _taskPaused = !_taskPaused;
            pause.Content = _taskPaused ? L.T("Продолжить") : L.T("Пауза");
        };
        Grid.SetColumn(pause, 1);
        bar.Children.Add(pause);
        var startup = Ghost(L.T("Автозагрузка"));
        startup.Margin = new Thickness(8, 0, 0, 0);
        startup.Click += (_, _) => SystemSubCare.IsChecked = true;
        Grid.SetColumn(startup, 2);
        bar.Children.Add(startup);
        root.Children.Add(bar);

        _taskHead = new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11, Margin = new Thickness(0, 0, 0, 4) };
        root.Children.Add(_taskHead);

        var head = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var _ in new[] { 1, 2, 3 }) head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        void HeadBtn(int col, string text, TaskManager.SortKey key)
        {
            var b = new Button
            {
                Content = text, Style = (Style)FindResource("GhostPill"),
                Padding = new Thickness(6, 3, 6, 3), HorizontalAlignment = HorizontalAlignment.Right,
            };
            b.Click += (_, _) =>
            {
                if (_taskSort == key) _taskDesc = !_taskDesc;
                else { _taskSort = key; _taskDesc = key != TaskManager.SortKey.Name; }
                _ = RefreshTasksAsync(keepData: true);
            };
            Grid.SetColumn(b, col);
            head.Children.Add(b);
        }
        HeadBtn(0, L.T("Имя"), TaskManager.SortKey.Name);
        ((FrameworkElement)head.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
        HeadBtn(1, "CPU %", TaskManager.SortKey.Cpu);
        HeadBtn(2, L.T("Память"), TaskManager.SortKey.Mem);
        var pidHead = new TextBlock
        {
            Text = "PID", Style = (Style)FindResource("Muted"), FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(pidHead, 3);
        head.Children.Add(pidHead);
        root.Children.Add(head);

        _taskActions = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8) };
        root.Children.Add(_taskActions);

        _taskRows = new StackPanel();
        root.Children.Add(_taskRows);
        _taskNote = new TextBlock
        {
            Style = (Style)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
            Text = L.T("Диск и сеть по процессам Windows без прав администратора не отдаёт, поэтому здесь только процессор и память — честные цифры."),
        };
        root.Children.Add(_taskNote);
    }

    private List<TaskManager.Proc> _taskData = new();

    private async Task RefreshTasksAsync(bool keepData = false)
    {
        if (!_taskBuilt || _taskBusy) return;
        _taskBusy = true;
        try
        {
            if (!keepData)
            {
                var (procs, net) = await Task.Run(() => (TaskManager.Snapshot(), TaskManager.NetBytesTotal()));
                _taskData = procs;
                var now = DateTime.UtcNow;
                if (_taskNetPrev > 0 && now > _taskNetAt)
                    _taskNetHist.Add(Math.Max(0, net - _taskNetPrev) / (now - _taskNetAt).TotalSeconds);
                _taskNetPrev = net;
                _taskNetAt = now;
                if (_stats.Last is { } s)
                {
                    _taskCpuHist.Add(s.Cpu);
                    _taskRamHist.Add(s.Ram);
                    _taskCpuVal.Text = $"{s.Cpu:0}%";
                    _taskRamVal.Text = $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0} GB";
                }
                _taskNetVal.Text = TaskManager.FormatMem((long)_taskNetHist.Last) + "/s";
                DrawGraph(_taskCpuGraph, _taskCpuHist, 100);
                DrawGraph(_taskRamGraph, _taskRamHist, 100);
                DrawGraph(_taskNetGraph, _taskNetHist, Math.Max(1024, _taskNetHist.ToArray().DefaultIfEmpty(0).Max()));
            }
            RenderTaskRows();
        }
        catch (Exception ex) { Log.Write("task manager: " + ex.Message); }
        finally { _taskBusy = false; }
    }

    private void DrawGraph(Canvas canvas, Series series, double max)
    {
        canvas.Children.Clear();
        var values = series.ToArray();
        if (values.Length < 2 || canvas.ActualWidth < 10) return;
        double w = canvas.ActualWidth, h = canvas.ActualHeight;
        var line = new Polyline
        {
            Stroke = (Brush)FindResource("AccentBlue"), StrokeThickness = 1.6,
        };
        for (int i = 0; i < values.Length; i++)
            line.Points.Add(new Point(w * i / (values.Length - 1), h - 2 - (h - 4) * Math.Clamp(values[i] / max, 0, 1)));
        canvas.Children.Add(line);
    }

    private void RenderTaskRows()
    {
        var groups = TaskManager.GroupUp(_taskData, _taskSort, _taskDesc, _taskSearch.Text);
        _taskHead.Text = string.Format(L.T("Процессов: {0} · групп: {1}"), _taskData.Count, groups.Count);
        _taskRows.Children.Clear();
        bool appsHeaderShown = false, bgHeaderShown = false;
        int shown = 0;
        foreach (var g in groups)
        {
            if (shown >= 120) break;
            if (g.IsApp && !appsHeaderShown) { _taskRows.Children.Add(SectionHead(L.T("ПРИЛОЖЕНИЯ"))); appsHeaderShown = true; }
            if (!g.IsApp && !bgHeaderShown) { _taskRows.Children.Add(SectionHead(L.T("ФОНОВЫЕ ПРОЦЕССЫ"))); bgHeaderShown = true; }
            _taskRows.Children.Add(GroupRow(g));
            shown++;
            if (_taskOpen.Contains(g.Name))
                foreach (var p in g.Items)
                {
                    _taskRows.Children.Add(ProcRow(p, child: true));
                    shown++;
                }
        }
        RenderTaskActions();
    }

    private TextBlock SectionHead(string text) => new()
    {
        Text = text, Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 8, 0, 4),
    };

    private Grid RowGrid()
    {
        var grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var _ in new[] { 1, 2, 3 }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        return grid;
    }

    private static TextBlock Cell(string text, int col, bool muted = false, double size = 12)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = col >= 2 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        };
        if (muted) t.Opacity = 0.65;
        Grid.SetColumn(t, col);
        return t;
    }

    private FrameworkElement GroupRow(TaskManager.Group g)
    {
        var grid = RowGrid();
        var icon = new Image { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        if (g.Path.Length > 0) icon.Source = ShellIcons.Get(g.Path, 32);
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);
        string label = g.Title.Length > 0 ? g.Title : g.Name;
        if (g.Count > 1) label += $"  ({g.Count})";
        if (g.Items.Any(p => p.IsSelf)) label += " · Lagoon";
        grid.Children.Add(Cell(label, 1));
        grid.Children.Add(Cell($"{g.Cpu:0.0}", 2));
        grid.Children.Add(Cell(TaskManager.FormatMem(g.Mem), 3));
        grid.Children.Add(Cell(g.Count > 1 ? "—" : g.Items[0].Pid.ToString(), 4, muted: true));
        var border = new Border
        {
            Child = grid, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 4, 6, 4),
            Cursor = Cursors.Hand,
        };
        border.MouseLeftButtonUp += (_, _) =>
        {
            if (g.Count > 1)
            {
                if (!_taskOpen.Remove(g.Name)) _taskOpen.Add(g.Name);
                RenderTaskRows();
            }
            else SelectTask(g.Items[0]);
        };
        return border;
    }

    private FrameworkElement ProcRow(TaskManager.Proc p, bool child)
    {
        var grid = RowGrid();
        grid.Margin = new Thickness(child ? 22 : 0, 1, 0, 1);
        string label = p.Title.Length > 0 ? p.Title : p.Name;
        if (p.IsSelf) label += " · Lagoon";
        grid.Children.Add(Cell(label, 1, size: 11.5));
        grid.Children.Add(Cell($"{p.Cpu:0.0}", 2, size: 11.5));
        grid.Children.Add(Cell(TaskManager.FormatMem(p.Mem), 3, size: 11.5));
        grid.Children.Add(Cell(p.Pid.ToString(), 4, muted: true, size: 11.5));
        var border = new Border
        {
            Child = grid, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 3, 6, 3),
            Cursor = Cursors.Hand,
            Background = _taskSelected?.Pid == p.Pid ? (Brush)FindResource("ChipBg") : Brushes.Transparent,
        };
        border.MouseLeftButtonUp += (_, _) => SelectTask(p);
        return border;
    }

    private void SelectTask(TaskManager.Proc p)
    {
        _taskSelected = p;
        _taskKillArmed = false;
        RenderTaskRows();
    }

    private void RenderTaskActions()
    {
        _taskActions.Children.Clear();
        if (_taskSelected is not { } p) { _taskActions.Visibility = Visibility.Collapsed; return; }
        _taskActions.Visibility = Visibility.Visible;
        var tile = new StackPanel();
        tile.Children.Add(new TextBlock
        {
            Text = $"{p.Name} · PID {p.Pid}" + (p.Session >= 0 ? $" · {L.T("сеанс")} {p.Session}" : "")
                + (p.Priority.Length > 0 ? $" · {L.T("приоритет")}: {p.Priority}" : ""),
            FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
        });
        if (p.Path.Length > 0)
            tile.Children.Add(new TextBlock
            {
                Text = p.Path, Style = (Style)FindResource("Muted"), FontSize = 11,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
            });
        var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };

        if (TaskManager.IsCritical(p))
        {
            tile.Children.Add(new TextBlock
            {
                Text = L.T("Системный процесс: завершать нельзя, Windows упадёт."),
                Style = (Style)FindResource("Muted"), FontSize = 11.5, Margin = new Thickness(0, 6, 0, 0),
            });
        }
        else
        {
            var kill = Ghost(_taskKillArmed
                ? (TaskManager.IsPainful(p)
                    ? L.T("Точно завершить? Это может сломать работу Windows или закрыть остров.")
                    : L.T("Нажмите ещё раз, чтобы завершить"))
                : L.T("Завершить задачу"));
            kill.Margin = new Thickness(0, 0, 8, 8);
            kill.Click += async (_, _) =>
            {
                if (!_taskKillArmed) { _taskKillArmed = true; RenderTaskActions(); return; }
                var err = await Task.Run(() => TaskManager.Kill(p.Pid));
                ShowToast("", L.T("Диспетчер задач"),
                    err == null ? string.Format(L.T("Завершено: {0}"), p.Name)
                                : string.Format(L.T("Не получилось завершить: {0}"), err));
                _taskSelected = null;
                _taskKillArmed = false;
                await RefreshTasksAsync();
            };
            row.Children.Add(kill);
        }

        if (p.Path.Length > 0)
        {
            var open = Ghost(L.T("Открыть расположение файла"));
            open.Margin = new Thickness(0, 0, 8, 8);
            open.Click += (_, _) =>
            {
                try { Process.Start("explorer.exe", $"/select,\"{p.Path}\""); } catch { }
            };
            row.Children.Add(open);
        }

        foreach (var (label, level) in new[]
        {
            (L.T("Приоритет: обычный"), ProcessPriorityClass.Normal),
            (L.T("Приоритет: высокий"), ProcessPriorityClass.High),
            (L.T("Приоритет: низкий"), ProcessPriorityClass.BelowNormal),
        })
        {
            var b = Ghost(label);
            b.Margin = new Thickness(0, 0, 8, 8);
            b.Click += async (_, _) =>
            {
                var err = await Task.Run(() => TaskManager.SetPriority(p.Pid, level));
                ShowToast("", L.T("Диспетчер задач"),
                    err == null ? L.T("Приоритет изменён.") : string.Format(L.T("Не получилось: {0}"), err));
                await RefreshTasksAsync();
            };
            row.Children.Add(b);
        }

        if (p.HasWindow)
        {
            var pin = Ghost(L.T("Окно поверх всех"));
            pin.Margin = new Thickness(0, 0, 8, 8);
            pin.Click += (_, _) =>
            {
                try
                {
                    using var proc = Process.GetProcessById(p.Pid);
                    var result = _pinned.Pin(proc.MainWindowHandle, PinAccent());
                    ShowToast("", L.T("Диспетчер задач"),
                        result.Ok ? L.T("Окно закреплено поверх всех.") : L.T("Не получилось закрепить окно."));
                }
                catch { ShowToast("", L.T("Диспетчер задач"), L.T("Не получилось закрепить окно.")); }
            };
            row.Children.Add(pin);
        }

        tile.Children.Add(row);
        _taskActions.Children.Add(TileOf(tile));
    }

}
