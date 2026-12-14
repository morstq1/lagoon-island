using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The ping monitor: a live graph and number in the folded pill, made for games.
/// One small probe a second to the chosen host (or the network gateway), ICMP with a
/// TCP fallback — the settings say honestly which one answered. Off by default.
/// </summary>
public partial class MainWindow
{
    private readonly PingMonitor _ping = new();
    private bool _pingWired;

    private void InitPing()
    {
        if (!_pingWired)
        {
            _pingWired = true;
            _ping.Sampled += _ => Dispatcher.BeginInvoke(UpdatePingSlot);
        }
        ApplyPingSettings();
    }

    private void ApplyPingSettings()
    {
        if (_settings.PingEnabled && !IsToolRun)
        {
            string host = _settings.PingHost.Trim();
            if (host.Length == 0) host = PingMonitor.DefaultGateway() ?? "1.1.1.1";
            _ping.Start(host, 1000);
        }
        else _ping.Stop();
        UpdatePingSlot();
    }

    private void UpdatePingSlot()
    {
        bool show = _settings.PingEnabled && (_settings.PingAlways || _gameMode || _gameFront);
        PingSlot.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        var history = _ping.History;
        double? last = _ping.Last;
        PingText.Text = last is { } ms ? L.F("{0:0} мс", ms) : L.T("нет ответа");
        PingText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
            last == null ? "Danger" : last > 120 ? "Warm" : "Fg");
        PingSlot.ToolTip = L.F("Пинг до {0} · {1} · средний {2} · потери {3}%",
            _ping.Host, _ping.Method,
            _ping.Average is { } avg ? L.F("{0:0} мс", avg) : "—", _ping.LossPercent);

        // the little graph: last samples as a line, losses as red ticks at the top
        PingGraph.Children.Clear();
        if (history.Count < 2) return;
        double w = PingGraph.Width, h = PingGraph.Height;
        double max = Math.Max(50, history.Where(v => v != null).Select(v => v!.Value).DefaultIfEmpty(50).Max() * 1.15);
        var points = new PointCollection();
        for (int i = 0; i < history.Count; i++)
        {
            double x = w * i / Math.Max(1, history.Count - 1);
            if (history[i] is { } v)
                points.Add(new Point(x, h - 2 - (h - 4) * Math.Min(1, v / max)));
            else
            {
                var tick = new Line { X1 = x, X2 = x, Y1 = 1, Y2 = 5, StrokeThickness = 1.6 };
                tick.SetResourceReference(Shape.StrokeProperty, "Danger");
                PingGraph.Children.Add(tick);
            }
        }
        if (points.Count > 1)
        {
            var line = new Polyline { Points = points, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
            line.SetResourceReference(Shape.StrokeProperty, "Accent");
            PingGraph.Children.Add(line);
        }
        if (_mode == Mode.Compact) MorphTo(TargetSize(Mode.Compact));
    }
}
