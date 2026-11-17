using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Controls;

/// <summary>
/// The last four seconds of pulses, scrolling right to left: one bar per pulse in its waveform's color, as tall as its intensity.
/// Solid bars were sent to the device; faint bars were muted by the Haptics switch; grey ticks were held back by the timing rules.
/// It shows the rhythm the hand feels, so a demo reads on any PC and on a projector.
/// </summary>
internal sealed class PulseMonitor : Grid
{
    internal const double WindowMs = 4000;
    private const double LaneHeight = 40;

    private readonly HapticBus _bus;
    private readonly Canvas _lane = new() { Height = LaneHeight, Background = Transparent };
    private readonly List<Rectangle> _bars = [];
    private readonly TextBlock _summary = Id(Text("", 12, NightMuted), "monitor-summary");
    private readonly TextBlock _last = Id(Text("No pulses yet", 12, White, FontWeights.SemiBold), "monitor-last");
    private readonly SolidColorBrush _held = Brush(0x6E, 0x70, 0x85);
    private int _visible;
    private long _lastSequence;
    private double _lastSummaryMs = double.NegativeInfinity;
    private bool _blind;

    internal PulseMonitor(HapticBus bus)
    {
        _bus = bus;
        Background = Night;
        Padding = new Thickness(20, 8, 20, 8);
        ColumnSpacing = 18;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });

        var title = Stack(1,
            Set(Text("PULSE MONITOR", 11, White, FontWeights.SemiBold), t => t.CharacterSpacing = 80),
            Text("last 4 seconds", 11, NightMuted));
        title.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(title);

        var laneFrame = new Border
        {
            Child = _lane,
            BorderBrush = NightLine,
            BorderThickness = new Thickness(0, 0, 0, 1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _lane.SizeChanged += (_, _) => _lane.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, -2, _lane.ActualWidth, LaneHeight + 4) };
        SetColumn(laneFrame, 1);
        Children.Add(Named(laneFrame, "pulse-monitor", "Pulse monitor"));

        _last.TextWrapping = TextWrapping.NoWrap;
        _last.TextTrimming = TextTrimming.CharacterEllipsis;
        _summary.TextWrapping = TextWrapping.NoWrap;
        var right = Stack(1, _last, _summary);
        right.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(right, 2);
        Children.Add(right);
        _summary.Text = "Pulses appear here as they fire";
    }

    /// <summary>Bars drawn on the last update.</summary>
    internal int VisibleBars => _visible;

    /// <summary>
    /// Blind: every pulse is drawn as the same neutral bar and the last one isn't named, so the monitor shows the rhythm without
    /// giving away which pulse was the answer (Safe Cracker's Expert mode).
    /// </summary>
    internal bool Blind
    {
        get => _blind;
        set
        {
            if (_blind == value) return;
            _blind = value;
            _lastSequence = 0;
            if (value)
            {
                _last.Text = "Pulses hidden: feel for it";
                _last.Foreground = NightMuted;
            }
            else
            {
                _last.Text = "No recent pulses";
                _last.Foreground = White;
            }
        }
    }

    /// <summary>Redraws for this frame. Returns true while any pulse is still on screen, so the frame loop keeps running.</summary>
    internal bool Update(double nowMs)
    {
        var recent = _bus.Recent(WindowMs);
        double width = _lane.ActualWidth;
        int used = 0;
        if (width > 0)
        {
            foreach (var e in recent)
            {
                double age = nowMs - e.TimeMs;
                if (age < 0 || age > WindowMs) continue;
                var bar = Bar(used++);
                if (_blind)
                {
                    bool shown = e.Sent || e.Outcome == PulseOutcome.Muted;
                    bar.Width = 2;
                    bar.Height = shown ? LaneHeight / 2 : 5;
                    bar.Fill = _held;
                    bar.Opacity = shown ? 0.9 : 0.5;
                    Canvas.SetTop(bar, LaneHeight - bar.Height);
                }
                else if (e.Sent || e.Outcome == PulseOutcome.Muted)
                {
                    double height = 6 + (LaneHeight - 8) * Math.Clamp(e.Intensity, 0, 1);
                    bar.Width = e.Kind == PulseKind.Event ? 4 : 2;
                    bar.Height = height;
                    bar.Fill = Wave(e.Waveform);
                    bar.Opacity = e.Outcome == PulseOutcome.Muted ? 0.35 : 1;
                    Canvas.SetTop(bar, LaneHeight - height);
                }
                else
                {
                    bar.Width = 2;
                    bar.Height = 5;
                    bar.Fill = _held;
                    bar.Opacity = 0.9;
                    Canvas.SetTop(bar, LaneHeight - 5);
                }
                Canvas.SetLeft(bar, width * (1 - age / WindowMs) - bar.Width / 2);
                bar.Visibility = Visibility.Visible;
            }
        }
        for (int i = used; i < _visible; i++) _bars[i].Visibility = Visibility.Collapsed;
        _visible = used;

        if (!_blind && recent.Count > 0 && recent[^1].Sequence != _lastSequence)
        {
            _lastSequence = recent[^1].Sequence;
            var last = recent.LastOrDefault(e => e.Sent || e.Outcome == PulseOutcome.Muted);
            if (last.Sequence > 0)
            {
                _last.Text = $"{Waveforms.Info(last.Waveform).Name}  ·  {last.Source}";
                _last.Foreground = Wave(last.Waveform);
            }
        }
        if (nowMs - _lastSummaryMs > 120)
        {
            _lastSummaryMs = nowMs;
            int sent = 0, felt = 0, held = 0, muted = 0;
            foreach (var e in recent)
            {
                if (e.Outcome == PulseOutcome.Delivered) felt++;
                if (e.Sent) sent++;
                else if (e.Outcome == PulseOutcome.Muted) muted++;
                else held++;
            }
            _summary.Text = recent.Count == 0
                ? _bus.Stats.Sent == 0 ? "Pulses appear here as they fire" : $"This session: {_bus.Stats.Delivered:N0} felt of {_bus.Stats.Sent:N0} sent"
                : muted > 0 ? $"{muted} muted (Haptics off) · {held} held back" : $"{sent} sent · {felt} felt · {held} held back";
        }
        return recent.Count > 0;
    }

    private Rectangle Bar(int index)
    {
        while (_bars.Count <= index)
        {
            var bar = new Rectangle { RadiusX = 1, RadiusY = 1, Visibility = Visibility.Collapsed };
            _bars.Add(bar);
            _lane.Children.Add(bar);
        }
        return _bars[index];
    }
}
