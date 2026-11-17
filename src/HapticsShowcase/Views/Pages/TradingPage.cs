using HapticsShowcase.App.Views.Controls;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Draw;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Commercial prototype 2, Trading Desk: the tape and the order ticket by feel. Moving the crosshair across a session of one-minute
/// bars ticks each bar past (stronger the wider its range, so volatility is felt), clicks sharply on bars testing support or
/// resistance and swells on the news bar, so the trader's eyes stay on the price. The ticket makes its risk limits physical: a Step
/// every 1,000 shares (firmer past the desk limit), an Align at the desk limit, a Collide against a hard limit the slider won't pass,
/// and hold-to-send, with a Grow as it arms and Success or Error as the risk checks route or block the order. Synthetic data: not
/// market data and not advice.
/// </summary>
internal sealed class TradingPage : ShowcasePage
{
    private const double CanvasW = 720, CanvasH = 440;
    private const double PlotL = 8, PlotR = 650, AxisX = 656;
    private const double PriceTop = 48, PriceBottom = 328, VolTop = 342, VolBottom = 406, TimeY = 414;
    /// <summary>Two-finger scroll in wheel units a bar; a mouse wheel notch (120) is one bar.</summary>
    private const double UnitsPerBar = 20;
    private const double FlashMs = 250, OrderShowMs = 1500;
    private const string Passed = "\uE73E", Failed = "\uE711";

    private static readonly SolidColorBrush Up = Hex("#26A69A");
    private static readonly SolidColorBrush Down = Hex("#EF5350");
    private static readonly SolidColorBrush UpVolume = Hex("#26A69A", 0x66);
    private static readonly SolidColorBrush DownVolume = Hex("#EF5350", 0x66);
    private static readonly SolidColorBrush VwapBrush = Hex("#F5C451");
    private static readonly SolidColorBrush GridLine = Brush(0xFF, 0xFF, 0xFF, 0x12);
    private static readonly SolidColorBrush CrossBrush = Brush(0xFF, 0xFF, 0xFF, 0x9A);
    private static readonly SolidColorBrush AmberZone = Brush(0xF2, 0xB1, 0x34, 0x66);
    private static readonly SolidColorBrush RedZone = Brush(0xE0, 0x4B, 0x50, 0x55);
    private static readonly SolidColorBrush AmberFill = Hex("#E8A317");
    private static readonly SolidColorBrush RedFill = Hex("#D9434B");
    private static readonly SolidColorBrush ProgressFill = Brush(0xFF, 0xFF, 0xFF, 0x48);
    private static readonly SolidColorBrush Slate = Hex("#3A3C4A");

    private readonly MarketSeries _series = MarketSeries.Generate();
    private readonly ChartScrubber _chart;
    private readonly OrderTicket _ticket;
    private readonly double _barW, _lo, _hi, _medianVolume, _maxVolume;

    // The chart: everything drawn sits in a layer that ignores the pointer, so only the surface itself raises enter and exit.
    private readonly Canvas _surface = new() { Width = CanvasW, Height = CanvasH, Background = Transparent };
    private readonly Canvas _ink = new() { Width = CanvasW, Height = CanvasH, IsHitTestVisible = false };
    private readonly Shapes.Polyline _vwap = new() { Stroke = VwapBrush, StrokeThickness = 1.4 };
    private readonly Shapes.Rectangle _crossLine = new() { Width = 1, Height = VolBottom - PriceTop + 4, Fill = CrossBrush };
    private readonly Shapes.Line _priceLine = new() { X1 = PlotL, X2 = PlotR, Stroke = CrossBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 } };
    private readonly TextBlock _priceTagText = Tiny("", 11, Night, FontWeights.SemiBold);
    private readonly TextBlock _timeTagText = Set(Tiny("", 11, Night, FontWeights.SemiBold), t => t.HorizontalAlignment = HorizontalAlignment.Center);
    private readonly Border _priceTag, _timeTag;
    private readonly StackPanel _closeStat = Stat("", "close", "trade-close", White);
    private readonly StackPanel _speedStat = Stat("0", "bars a second", "trade-speed", White);
    private readonly StackPanel _levelsStat = Stat("0", "level tests felt", "trade-levels", White);
    private readonly Border _chartPill = Id(Pill("Move across the chart to feel the tape", NightCard, NightMuted), "trade-felt");
    private readonly TextBlock _readout = Id(Set(Code("", 12, White), t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }), "trade-readout");
    private readonly TextBlock _context = Id(Set(Small("", NightMuted), t => { t.MaxLines = 2; t.Height = 34; t.TextTrimming = TextTrimming.CharacterEllipsis; }), "trade-context");
    private ContentControl? _host;
    private int _candles;
    private double _drawMs;

    // The ticket.
    private readonly DragTrack _quantity = new DragTrack(0, OrderTicket.MaxQuantity, 5_000, OrderTicket.QuantityStep, "ticket-quantity", "Quantity in shares")
        .AddZone(OrderTicket.SoftLimit, OrderTicket.HardLimit, AmberZone)
        .AddZone(OrderTicket.HardLimit, OrderTicket.MaxQuantity, RedZone)
        .AddMarker(OrderTicket.SoftLimit, "desk limit", AmberInk)
        .AddMarker(OrderTicket.HardLimit, "hard limit", RedInk);
    private readonly DragTrack _offset = new DragTrack(-OrderTicket.MaxOffsetBps, OrderTicket.MaxOffsetBps, 0, OrderTicket.OffsetStep, "ticket-offset", "Limit offset from last, in basis points") { Origin = 0 }
        .AddZone(-OrderTicket.MaxOffsetBps, -OrderTicket.FatFingerBps, RedZone)
        .AddZone(OrderTicket.FatFingerBps, OrderTicket.MaxOffsetBps, RedZone)
        .AddMarker(-OrderTicket.FatFingerBps, "−25", RedInk)
        .AddMarker(0, "last", Ink)
        .AddMarker(OrderTicket.FatFingerBps, "+25", RedInk);
    private readonly Button _buy = SideButton("Buy", "ticket-buy");
    private readonly Button _sell = SideButton("Sell", "ticket-sell");
    private readonly TextBox _typed = Named(new TextBox { PlaceholderText = "Type shares", HorizontalAlignment = HorizontalAlignment.Stretch },
        "ticket-typed", "Type a share quantity, then press Enter");
    private readonly TextBlock _qtyText = Tiny("", 14, Ink, FontWeights.SemiBold);
    private readonly TextBlock _limitText = Tiny("", 14, Ink, FontWeights.SemiBold);
    private readonly Shapes.Rectangle _sendProgress = new() { HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Fill = ProgressFill, RadiusX = 8, RadiusY = 8 };
    private readonly TextBlock _sendLabel = Set(Tiny("", 14, White, FontWeights.SemiBold), t =>
    {
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.VerticalAlignment = VerticalAlignment.Center;
    });
    private readonly Border _sendFace;
    private readonly ContentControl _send;
    private readonly TextBlock _message = Id(Set(Small(""), t => { t.MaxLines = 2; t.Height = 34; t.TextTrimming = TextTrimming.CharacterEllipsis; }), "ticket-message");
    private readonly Border _ticketPill = Id(Pill("Drag to feel the limits", Faint, Muted), "ticket-felt");
    private readonly List<(FontIcon Glyph, TextBlock Detail)> _checkRows = [];
    private readonly StackPanel _blotter = new() { Spacing = 10 };
    private readonly TextBlock _blotterEmpty = Small("No orders yet: hold Send to route one.");

    private int _scrubFrom;
    private int _levelsFelt;
    private bool _pressed;
    private string? _note;
    private Order? _lastOrder;
    private string? _blockedBy;
    private double _lastScrubMs = double.NegativeInfinity;
    private double _flashMs = double.NegativeInfinity;
    private double _orderMs = double.NegativeInfinity;
    private double _quantityMs = double.NegativeInfinity;

    internal TradingPage(Services services) : base(services)
    {
        _chart = new ChartScrubber(Bus, _series);
        _ticket = new OrderTicket(Bus, () => _series.Last);
        _barW = (PlotR - PlotL) / _series.Bars.Count;
        _lo = _series.Bars.Min(b => b.Low) - 0.35;
        _hi = _series.Bars.Max(b => b.High) + 0.35;
        var volumes = _series.Bars.Select(b => (double)b.Volume).Order().ToArray();
        _medianVolume = (volumes[(volumes.Length - 1) / 2] + volumes[volumes.Length / 2]) / 2;
        _maxVolume = _series.Bars.Where(b => b.Index != _series.NewsBar).Max(b => b.Volume);
        // The crosshair starts on the last bar, at rest: the first move from there is felt.
        _chart.ScrubTo(_series.Bars.Count - 1, Bus.Now);
        _chart.Leave();
        _scrubFrom = _chart.Bar;
        _priceTag = AxisTag(_priceTagText, White);
        _timeTag = AxisTag(_timeTagText, White, 44);
        Bus.Pulsed += OnPulsed;

        _quantity.Dragged += DragQuantity;
        _quantity.Released += _ticket.EndQuantityDrag;
        _quantity.Entered += Services.WarmUp;
        _offset.Dragged += DragOffset;
        _offset.Entered += Services.WarmUp;
        _buy.Click += (_, _) => SetSide(Side.Buy);
        _sell.Click += (_, _) => SetSide(Side.Sell);
        _typed.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            SubmitTyped();
        };

        var face = new Grid();
        face.Children.Add(_sendProgress);
        face.Children.Add(_sendLabel);
        _sendFace = new Border { Height = 46, CornerRadius = new CornerRadius(8), Background = GreenInk, Child = face };
        _send = Named(new ContentControl
        {
            Content = _sendFace,
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        }, "ticket-send", "Hold to send: press and hold for 0.8 seconds, or hold Space");
        _send.PointerEntered += (_, _) => Services.WarmUp();
        _send.PointerPressed += (_, e) =>
        {
            _send.Focus(FocusState.Pointer);
            _send.CapturePointer(e.Pointer);
            Services.WarmUp();
            PressSend();
            e.Handled = true;
        };
        _send.PointerReleased += (_, e) =>
        {
            ReleaseSend();
            _send.ReleasePointerCapture(e.Pointer);
        };
        _send.PointerCanceled += (_, _) => ReleaseSend();
        _send.PointerCaptureLost += (_, _) => ReleaseSend();
        _send.KeyDown += (_, e) =>
        {
            if (e.Key is not (VirtualKey.Space or VirtualKey.Enter)) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) PressSend();
        };
        _send.KeyUp += (_, e) =>
        {
            if (e.Key is not (VirtualKey.Space or VirtualKey.Enter)) return;
            e.Handled = true;
            ReleaseSend();
        };
    }

    internal override string Tag => "trading";

    internal override bool WantsFrames
    {
        get
        {
            double now = Bus.Now;
            return _ticket.HoldProgress(now) is not null || now - _flashMs < 400 || now - _lastScrubMs < 300 || now - _orderMs < OrderShowMs + 100;
        }
    }

    protected override FrameworkElement Build()
    {
        var body = Columns(20, [-1, 340], BuildChart(), BuildTicket());
        var stage = Stage("Commercial · prototype 2", "Trading Desk",
            "Feel the tape as the crosshair moves: each bar ticks past, stronger when it's wide; a bar testing support or resistance clicks " +
            "sharply and the news bar swells. On the ticket, feel every 1,000 shares, the desk limit and a hard wall, then hold to send.",
            body);
        UpdateCrosshair();
        Refresh();
        UpdateStats(Bus.Now);
        return stage;
    }

    private static TextBlock Tiny(string text, double size, Brush color, Windows.UI.Text.FontWeight? weight = null) =>
        Set(Text(text, size, color, weight), t => { t.TextWrapping = TextWrapping.NoWrap; t.IsHitTestVisible = false; });

    private static Border AxisTag(TextBlock text, Brush background, double width = double.NaN) => new()
    {
        Background = background,
        CornerRadius = new CornerRadius(3),
        Padding = double.IsNaN(width) ? new Thickness(5, 1, 5, 2) : new Thickness(0, 1, 0, 2),
        Width = width,
        Child = text,
        IsHitTestVisible = false,
    };

    private static Button SideButton(string label, string id) => Named(new Button
    {
        Content = label,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        Padding = new Thickness(12, 6, 12, 7),
        CornerRadius = new CornerRadius(8),
        FontWeight = FontWeights.SemiBold,
        BorderThickness = new Thickness(1.5),
    }, id, label);

    private double X(double bar) => PlotL + (bar + 0.5) * _barW;

    private double Y(double price) => PriceTop + (_hi - price) / (_hi - _lo) * (PriceBottom - PriceTop);

    private static string Time(Bar bar) => bar.Time.ToString(@"h\:mm", CultureInfo.InvariantCulture);

    private FrameworkElement BuildChart()
    {
        DrawChart();
        _surface.Children.Add(_ink);
        var host = Named(new ContentControl
        {
            Content = new Viewbox { Child = _surface, Stretch = Stretch.Uniform },
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        }, "trade-chart", "Price chart: move the pointer, scroll with two fingers or use the arrow keys to move the crosshair across the bars");
        _host = host;
        host.KeyDown += (_, e) => e.Handled = Key(e.Key);
        _surface.PointerEntered += (_, _) => Services.WarmUp();
        _surface.PointerMoved += (_, e) => ScrubAt(e.GetCurrentPoint(_surface).Position.X);
        _surface.PointerPressed += (_, e) =>
        {
            host.Focus(FocusState.Pointer);
            ScrubAt(e.GetCurrentPoint(_surface).Position.X);
            e.Handled = true;
        };
        _surface.PointerExited += (_, _) => _chart.Leave();
        _surface.PointerCanceled += (_, _) => _chart.Leave();
        _surface.PointerWheelChanged += (_, e) =>
        {
            e.Handled = true;
            var point = e.GetCurrentPoint(_surface);
            WheelBy(Services.WheelUnits(point), Services.IsNotch(point));
        };

        var hud = Trail(16, Columns(14, [-1, -1, -1], _closeStat, _speedStat, _levelsStat), _chartPill);
        var card = CardBorder(Rows(12, [0, -1, 0], hud, host, Stack(4, _readout, _context)), 18, Night, NightLine);
        card.RequestedTheme = ElementTheme.Dark;
        return card;
    }

    private void DrawChart()
    {
        long start = Stopwatch.GetTimestamp();
        var c = _ink.Children;
        // A whole-dollar grid with prices on the axis (the two levels carry their own tags), and the times along the bottom.
        for (double p = Math.Ceiling(_lo); p <= _hi; p++)
        {
            double y = Y(p);
            c.Add(Box(PlotL, y, PlotR - PlotL, 1, GridLine));
            if (Math.Abs(p - _series.Support) < 0.35 || Math.Abs(p - _series.Resistance) < 0.35) continue;
            c.Add(Place(Tiny(p.ToString("0.00", CultureInfo.InvariantCulture), 11, NightMuted), AxisX, y - 8));
        }
        c.Add(Box(PlotL, VolTop - 6, PlotR - PlotL, 1, GridLine));
        for (int i = 30; i < _series.Bars.Count; i += 30) c.Add(Label(Time(_series.Bars[i]), X(i), TimeY + 7, 11, NightMuted, 50));

        var align = Wave(Waveform.Align);
        // The session opens between the two levels, so their names sit at the left: resistance above its line, support below.
        foreach (var (level, name, above) in new[] { (_series.Resistance, "resistance", true), (_series.Support, "support", false) })
        {
            double y = Y(level);
            c.Add(new Shapes.Line { X1 = PlotL, X2 = PlotR, Y1 = y, Y2 = y, Stroke = align, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 5, 4 } });
            c.Add(Place(Tiny(name, 10.5, align), PlotL + 4, above ? y - 15 : y + 2));
            c.Add(Place(AxisTag(Tiny(level.ToString("0.00", CultureInfo.InvariantCulture), 11, White, FontWeights.SemiBold), align), AxisX - 2, y - 9));
        }

        var grow = Wave(Waveform.Grow);
        double nx = X(_series.NewsBar);
        c.Add(new Shapes.Line { X1 = nx, X2 = nx, Y1 = PriceTop - 6, Y2 = VolBottom, Stroke = grow, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 4 } });
        c.Add(Place(AxisTag(Tiny("NEWS " + Time(_series.Bars[_series.NewsBar]), 10.5, Night, FontWeights.SemiBold), grow), nx - 34, PriceTop - 24));

        for (int i = 0; i < _series.Bars.Count; i++)
        {
            var b = _series.Bars[i];
            bool up = b.Close >= b.Open;
            double x = X(i), top = Y(Math.Max(b.Open, b.Close)), bottom = Y(Math.Min(b.Open, b.Close));
            c.Add(Box(x - 0.5, Y(b.High), 1, Math.Max(1, Y(b.Low) - Y(b.High)), up ? Up : Down));
            c.Add(Box(x - 0.33 * _barW, top, 0.66 * _barW, Math.Max(1, bottom - top), up ? Up : Down));
            double h = (VolBottom - VolTop) * Math.Min(1, b.Volume / _maxVolume);
            c.Add(Box(x - 0.4 * _barW, VolBottom - h, 0.8 * _barW, h, i == _series.NewsBar ? grow : up ? UpVolume : DownVolume));
            _vwap.Points.Add(new Point(x, Y(_series.Vwap[i])));
            _candles++;
        }
        c.Add(_vwap);

        c.Add(Place(Tiny($"{_series.Symbol} · Contoso Robotics", 13, White, FontWeights.SemiBold), PlotL, 2));
        c.Add(Place(Tiny("Synthetic 1-minute bars: not market data, not advice", 11, NightMuted), PlotL, 21));
        Legend(c, 452, VwapBrush, false, "VWAP");
        Legend(c, 520, align, true, "Levels");
        Legend(c, 590, grow, true, "News");

        c.Add(_priceLine);
        c.Add(_crossLine);
        c.Add(_priceTag);
        c.Add(_timeTag);
        _drawMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static void Legend(UIElementCollection c, double x, Brush color, bool dashed, string label)
    {
        var line = new Shapes.Line { X1 = x, X2 = x + 16, Y1 = 12, Y2 = 12, Stroke = color, StrokeThickness = dashed ? 1 : 1.6 };
        if (dashed) line.StrokeDashArray = new DoubleCollection { 3, 2 };
        c.Add(line);
        c.Add(Place(Tiny(label, 11, NightMuted), x + 21, 4));
    }

    private FrameworkElement BuildTicket()
    {
        var ticket = CardBorder(Stack(10,
            Trail(12, Stack(0, H3("Order ticket"), Small($"{_series.Symbol} · last {_series.Last:0.00}")), _ticketPill),
            Columns(8, [-1, -1, -1.2], _buy, _sell, _typed),
            Stack(2, Trail(8, H3("Quantity"), _qtyText), _quantity),
            Stack(2, Trail(8, H3("Limit"), _limitText), _offset),
            _send,
            _message), 16);

        var checks = new List<UIElement> { H3("Risk checks") };
        foreach (var check in _ticket.Checks())
        {
            var glyph = Set(Glyph(Passed, 14, GreenInk), g => g.VerticalAlignment = VerticalAlignment.Top);
            var detail = Small(check.Detail);
            _checkRows.Add((glyph, detail));
            checks.Add(Columns(8, [16, 64, -1], glyph, Set(Text(check.Name, 13, Ink, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap), detail));
        }

        var legend = FeelLegend("trading");

        var why = Stack(6,
            Bullet("The tape is felt as well as read: the levels and the headline register while your eyes stay on the price."),
            Bullet($"Sweep faster than {ChartScrubber.FastBarsPerSecond:0} bars a second and the bar ticks drop away, but the levels and the news still land."),
            Bullet("Fat-finger protection you can feel: the desk limit clicks, the hard limit pushes back, and nothing sends without a deliberate hold."));

        var tips = Stack(6,
            Bullet("Move the pointer across the chart or scroll with two fingers. Click it to use the arrow keys; Page Up and Page Down move ten bars."),
            Bullet("Drag the quantity past 20,000 toward 40,000 and keep pushing. Or type a quantity and press Enter."),
            Bullet($"Hold Send (or Space) for {OrderTicket.HoldMs / 1000:0.0} s. Try 30,000 shares: it trips the {OrderTicket.FatFingerNotional:C0} notional check."),
            Bullet("A synthetic session for a fictional company: not market data, and not advice."));

        // Only text scrolls here: the chart, the faders and Send stay outside any ScrollViewer.
        var scroller = new ScrollViewer
        {
            Content = Stack(12,
                CardBorder(Stack(8, checks.ToArray()), 16),
                CardBorder(Stack(8, H3("Blotter"), _blotterEmpty, _blotter), 16),
                CardBorder(Stack(10, H3("What you feel"), legend), 16),
                CardBorder(Stack(6, H3("Why it matters"), why), 16),
                CardBorder(Stack(6, H3("Try it"), tips), 16)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        return Rows(12, [0, -1], ticket, scroller);
    }

    private void ScrubAt(double x) => ScrubTo((x - PlotL) / _barW - 0.5);

    /// <summary>Moves the crosshair to a bar position (fractional: the bars arrive as it passes their centers).</summary>
    internal void ScrubTo(double bar)
    {
        _scrubFrom = _chart.Bar;
        _chart.ScrubTo(bar, Bus.Now);
        _lastScrubMs = Bus.Now;
        UpdateCrosshair();
        Services.WantFrames();
    }

    /// <summary>Two-finger scroll in wheel units (positive is forward: later bars).</summary>
    internal void WheelBy(double units, bool notch) => MoveBy(notch ? units / 120 : units / UnitsPerBar);

    internal void MoveBy(double bars)
    {
        if (bars == 0 || double.IsNaN(bars)) return;
        // From rest, start as if the crosshair had been moving slowly, so the first key press or notch is felt as a bar.
        if (!_chart.Active) _chart.ScrubTo(_chart.Position, Bus.Now - 250);
        ScrubTo(_chart.Position + bars);
    }

    /// <summary>Home and End: straight to the first or last bar, silently (a jump isn't a scrub).</summary>
    private void JumpTo(int bar)
    {
        _chart.Leave();
        ScrubTo(bar);
    }

    /// <summary>Left and Right move a bar, Page Up and Page Down ten, Home and End jump to the ends.</summary>
    internal bool Key(VirtualKey key)
    {
        switch (key)
        {
            case VirtualKey.Left: MoveBy(-1); return true;
            case VirtualKey.Right: MoveBy(1); return true;
            case VirtualKey.PageUp: MoveBy(-10); return true;
            case VirtualKey.PageDown: MoveBy(10); return true;
            case VirtualKey.Home: JumpTo(0); return true;
            case VirtualKey.End: JumpTo(_series.Bars.Count - 1); return true;
            default: return false;
        }
    }

    private void UpdateCrosshair()
    {
        int i = _chart.Bar;
        var bar = _series.Bars[i];
        double x = X(i), y = Y(bar.Close);
        Place(_crossLine, x - 0.5, PriceTop - 4);
        _priceLine.Y1 = _priceLine.Y2 = y;
        SetText(_priceTagText, bar.Close.ToString("0.00", CultureInfo.InvariantCulture));
        Place(_priceTag, AxisX - 2, y - 9);
        SetText(_timeTagText, Time(bar));
        Place(_timeTag, Math.Clamp(x - 22, PlotL, PlotR - 44), TimeY - 1);
        SetText(_readout, $"{Time(bar)}  O {bar.Open:0.00}  H {bar.High:0.00}  L {bar.Low:0.00}  C {bar.Close:0.00}  Vol {bar.Volume:N0}  VWAP {_series.Vwap[i]:0.00}");
        SetText(_context, Context(i));
        SetText(StatValue(_closeStat), bar.Close.ToString("0.00", CultureInfo.InvariantCulture));
        SetText((TextBlock)_closeStat.Children[1], "close at " + Time(bar));
    }

    private string Context(int i)
    {
        var bar = _series.Bars[i];
        if (i == _series.NewsBar)
            return $"News at {Time(bar)}: {_series.Headline}. {(bar.Close - bar.Open) / bar.Open:+0.0%;−0.0%} in the minute on {bar.Volume / _medianVolume:0.0}× the median volume.";
        if (_series.TestsLevel(i)) return $"Tests {LevelName(bar)} (high {bar.High:0.00}, low {bar.Low:0.00}).";
        return $"Range {bar.Range:0.00}, {bar.Range / _series.AverageRange:0.0}× the average bar.";
    }

    private string LevelName(Bar bar) => bar.High >= _series.Resistance - MarketSeries.LevelTolerance
        ? $"resistance {_series.Resistance:0.00}"
        : $"support {_series.Support:0.00}";

    /// <summary>The level-testing bar the last move arrived on or passed, nearest where it ended.</summary>
    private Bar? LevelTested()
    {
        int to = _chart.Bar, from = _scrubFrom, lo = Math.Min(from, to), hi = Math.Max(from, to);
        return Enumerable.Range(lo, hi - lo + 1)
            .Where(i => (i != from || from == to) && i != _series.NewsBar && _series.TestsLevel(i))
            .OrderBy(i => Math.Abs(i - to))
            .Select(i => _series.Bars[i])
            .FirstOrDefault();
    }

    internal void DragQuantity(double requested)
    {
        double now = Bus.Now;
        // The wheel has no release: a pause between pushes ends one, so pushing past the hard limit again Collides again.
        if (!_quantity.IsDragging && now - _quantityMs > 300) _ticket.EndQuantityDrag();
        _quantityMs = now;
        _note = null;
        _ticket.DragQuantity(requested, now);
        _quantity.SetValue(_ticket.Quantity);
        Refresh();
    }

    internal void DragOffset(double requested)
    {
        _note = null;
        _ticket.DragOffset(requested, Bus.Now);
        _offset.SetValue(_ticket.OffsetBps);
        Refresh();
    }

    internal void SetSide(Side side)
    {
        if (_ticket.Side == side) return;
        _ticket.Side = side;
        _note = null;
        Refresh();
    }

    /// <summary>Enter in the box: a valid quantity is taken (and the box cleared); anything else is refused or clamped, with an Error.</summary>
    internal void SubmitTyped()
    {
        string text = _typed.Text.Trim();
        if (text.Length == 0) return;
        _note = null;
        if (_ticket.TypeQuantity(text, Bus.Now)) _typed.Text = "";
        _quantity.SetValue(_ticket.Quantity);
        Refresh();
    }

    /// <summary>Send pressed (pointer or Space): the hold arms. It ignores repeats until released, so holding on never sends twice.</summary>
    internal void PressSend()
    {
        if (_pressed) return;
        _pressed = true;
        _note = null;
        // A new hold replaces the last order's result on the button.
        _orderMs = double.NegativeInfinity;
        _ticket.BeginHold(Bus.Now);
        Refresh();
        Services.WantFrames();
    }

    internal void ReleaseSend()
    {
        if (!_pressed) return;
        _pressed = false;
        double now = Bus.Now;
        // Let go just after the hold completed but before the next frame: the order still goes.
        if (_ticket.UpdateHold(now) is { } order)
        {
            OnOrder(order, now);
            return;
        }
        if (_ticket.HoldProgress(now) is null) return;
        _ticket.CancelHold();
        _note = "Let go early: nothing was sent.";
        Refresh();
    }

    private void OnOrder(Order order, double now)
    {
        _orderMs = now;
        _lastOrder = order;
        _blockedBy = order.Accepted ? null : _ticket.Checks().FirstOrDefault(c => !c.Passed)?.Name;
        _note = order.Accepted
            ? $"#{order.Id} routed: {order.Side} {order.Quantity:N0} at {order.LimitPrice:0.00}, {order.Notional:C0} notional."
            : $"#{order.Id} {order.Reason}.";
        var row = Trail(10,
            Stack(1,
                Set(Text($"#{order.Id} {order.Side} {order.Quantity:N0} @ {order.LimitPrice:0.00}", 13, Ink, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap),
                Small(order.Accepted ? $"{order.Notional:C0} notional, routed" : order.Reason)),
            order.Accepted ? Pill("Routed", GreenTint, GreenInk) : Pill("Blocked", RedTint, RedInk));
        _blotter.Children.Insert(0, row);
        while (_blotter.Children.Count > 5) _blotter.Children.RemoveAt(_blotter.Children.Count - 1);
        _blotterEmpty.Visibility = Visibility.Collapsed;
        Refresh();
    }

    private void OnPulsed(HapticEvent e)
    {
        if (!(e.Sent || e.Outcome == PulseOutcome.Muted)) return;
        string name = Waveforms.Info(e.Waveform).Name;
        if (e.Source == "trading.chart")
        {
            _flashMs = e.TimeMs;
            _crossLine.Fill = Wave(e.Waveform);
            if (e.Waveform == Waveform.Align) _levelsFelt++;
            string what = e.Waveform switch
            {
                Waveform.Grow => "the news",
                Waveform.Align => LevelTested() is { } level ? LevelName(level) : "a level",
                _ => $"range {_series.Bars[_chart.Bar].Range:0.00}",
            };
            SetPill(_chartPill, $"{name}: {what}", WaveTint(e.Waveform), Wave(e.Waveform));
            Services.WantFrames();
        }
        else if (e.Source.StartsWith("ticket.", StringComparison.Ordinal))
        {
            string what = (e.Source, e.Waveform) switch
            {
                ("ticket.quantity", Waveform.Collide) => "hard limit",
                ("ticket.quantity", Waveform.Align) => "desk limit",
                ("ticket.quantity", _) => $"{Math.Round(_ticket.Quantity / (double)OrderTicket.QuantityStep) * OrderTicket.QuantityStep:N0} shares",
                ("ticket.offset", Waveform.Align) => "at last",
                ("ticket.offset", _) => Bps(Math.Round(_ticket.OffsetBps / OrderTicket.OffsetStep) * OrderTicket.OffsetStep),
                ("ticket.typed", _) => "refused",
                ("ticket.hold", _) => "arming",
                (_, Waveform.Success) => "routed",
                _ => "blocked",
            };
            SetPill(_ticketPill, $"{name}: {what}", WaveTint(e.Waveform), Ink);
        }
    }

    private static string Bps(double bps) => bps == 0 ? "at last" : bps.ToString("+0.#;−0.#", CultureInfo.InvariantCulture) + " bps";

    internal override void Tick(double nowMs)
    {
        if (_ticket.UpdateHold(nowMs) is { } order) OnOrder(order, nowMs);
        UpdateSend(nowMs);
        if (nowMs - _flashMs > FlashMs && !ReferenceEquals(_crossLine.Fill, CrossBrush)) _crossLine.Fill = CrossBrush;
        UpdateStats(nowMs);
    }

    protected override void OnShown()
    {
        UpdateCrosshair();
        Refresh();
    }

    protected override void OnHidden()
    {
        _pressed = false;
        _ticket.CancelHold();
        _chart.Leave();
    }

    private void Refresh()
    {
        int q = _ticket.Quantity;
        SetText(_qtyText, $"{q:N0} · {_ticket.Notional:C0}");
        Fill(_quantity, q >= OrderTicket.HardLimit ? RedFill : q > OrderTicket.SoftLimit ? AmberFill : Accent);
        SetText(_limitText, $"{Bps(_ticket.OffsetBps)} · {_ticket.LimitPrice:0.00}");
        Fill(_offset, Math.Abs(_ticket.OffsetBps) > OrderTicket.FatFingerBps ? RedFill : Accent);
        StyleSide(_buy, _ticket.Side == Side.Buy, GreenTint, GreenInk);
        StyleSide(_sell, _ticket.Side == Side.Sell, RedTint, RedInk);
        var checks = _ticket.Checks();
        for (int i = 0; i < _checkRows.Count && i < checks.Count; i++)
        {
            var (glyph, detail) = _checkRows[i];
            string mark = checks[i].Passed ? Passed : Failed;
            if (glyph.Glyph != mark)
            {
                glyph.Glyph = mark;
                glyph.Foreground = checks[i].Passed ? GreenInk : RedInk;
            }
            SetText(detail, checks[i].Detail);
        }
        SetText(_message, _note ?? _ticket.Message ?? $"Hold for {OrderTicket.HoldMs / 1000:0.0} s to send; let go early to cancel.");
        UpdateSend(Bus.Now);
    }

    private static void Fill(DragTrack track, Brush brush)
    {
        if (!ReferenceEquals(track.FillBrush, brush)) track.FillBrush = brush;
    }

    private static void StyleSide(Button button, bool on, Brush tint, Brush ink)
    {
        button.Background = on ? tint : Card;
        button.Foreground = on ? ink : Ink;
        button.BorderBrush = on ? ink : Line;
    }

    private Brush SideBrush => _ticket.Side == Side.Buy ? GreenInk : RedInk;

    private void UpdateSend(double now)
    {
        double? progress = _ticket.HoldProgress(now);
        Brush face;
        string label;
        if (progress is not null)
        {
            face = SideBrush;
            label = "Keep holding…";
        }
        else if (_lastOrder is { } order && now - _orderMs < OrderShowMs)
        {
            face = order.Accepted ? GreenInk : Slate;
            label = order.Accepted ? $"Routed: #{order.Id} {order.Side} {order.Quantity:N0}" : $"Blocked by the {_blockedBy} check";
        }
        else
        {
            face = SideBrush;
            label = $"Hold to {(_ticket.Side == Side.Buy ? "buy" : "sell")} {_ticket.Quantity:N0} at {_ticket.LimitPrice:0.00}";
        }
        if (!ReferenceEquals(_sendFace.Background, face)) _sendFace.Background = face;
        SetText(_sendLabel, label);
        double width = (progress ?? 0) * _sendFace.ActualWidth;
        if (Math.Abs(_sendProgress.Width - width) > 0.25) _sendProgress.Width = width;
    }

    private void UpdateStats(double now)
    {
        double speed = now - _lastScrubMs < 250 ? _chart.Speed : 0;
        SetText(StatValue(_speedStat), speed.ToString("0", CultureInfo.InvariantCulture));
        SetText(StatValue(_levelsStat), _levelsFelt.ToString(CultureInfo.InvariantCulture));
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    private static string PillText(Border pill) => (pill.Child as TextBlock)?.Text ?? "";

    /// <summary>
    /// Fills the quantity box the way typing would leave it. No keys are injected; WinUI 3's text box peer offers no Value pattern
    /// to call from inside the app, so the text is set directly and Enter's handler runs as the key would run it.
    /// </summary>
    private void Type(string text) => _typed.Text = text;

    /// <summary>Holds Send until an order goes (or 2 s pass), then lets go.</summary>
    private async Task<(Order? Order, double Ms)> HoldUntilSent()
    {
        int count = _ticket.Orders.Count;
        double start = Bus.Now;
        PressSend();
        while (_ticket.Orders.Count == count && Bus.Now - start < 2000) await Smoke.Wait(15);
        double ms = Bus.Now - start;
        ReleaseSend();
        return (_ticket.Orders.Count > count ? _ticket.Orders[^1] : null, ms);
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        var root = Root;
        smoke.Visible("chart.visible", _host, root);
        smoke.Visible("quantity.visible", _quantity, root);
        smoke.Visible("offset.visible", _offset, root);
        smoke.Visible("send.visible", _send, root);
        smoke.Visible("typed.visible", _typed, root);
        smoke.Check("chart.drawn", _candles == _series.Bars.Count && _vwap.Points.Count == _series.Bars.Count,
            $"{_candles} candles, a {_vwap.Points.Count}-point VWAP and {_ink.Children.Count} shapes drawn in {_drawMs:0.0} ms");

        string At(int i) => Time(_series.Bars[Math.Clamp(i, 0, _series.Bars.Count - 1)]);

        // Reading the tape slowly (about 14 bars a second) through the breakout: a Hover a bar, stronger on wide bars, an Align on
        // each of the nine bars testing resistance, and a Grow on the news.
        _chart.Leave();
        ScrubTo(95);
        await Smoke.Wait(300);
        long mark = Bus.Mark;
        int levels = _levelsFelt;
        for (int i = 96; i <= 125; i++)
        {
            ScrubTo(i);
            await Smoke.Wait(70);
        }
        var slow = smoke.Sent(mark).Where(e => e.Source == "trading.chart").ToList();
        var hovers = slow.Where(e => e.Waveform == Waveform.Hover).Select(e => e.Requested).ToList();
        int aligns = slow.Count(e => e.Waveform == Waveform.Align), grows = slow.Count(e => e.Waveform == Waveform.Grow);
        smoke.Check("scrub.slow", hovers.Count == 20 && aligns == 9 && grows == 1 && _levelsFelt - levels == 9,
            $"{At(96)} → {At(125)} at 70 ms a bar: {smoke.Summary(mark)}; {StatValue(_levelsStat).Text} level tests felt");
        smoke.Check("scrub.volatility", hovers.Count > 0 && hovers.Max() - hovers.Min() > 0.2,
            hovers.Count == 0 ? "no Hovers" : $"bar Hovers from {hovers.Min():0.00} to {hovers.Max():0.00} strength: the wide bars are felt harder");

        // Back onto the news bar: the pill and the context say what was felt.
        await Smoke.Wait(250);
        ScrubTo(_series.NewsBar);
        smoke.Check("news.context", PillText(_chartPill) == "Grow: the news" && _context.Text.Contains(_series.Headline, StringComparison.Ordinal)
            && _readout.Text.StartsWith(At(_series.NewsBar), StringComparison.Ordinal), $"{PillText(_chartPill)} | {_context.Text}");

        // A fast sweep across the whole session: the bar ticks drop away, but the news still lands.
        _chart.Leave();
        await Smoke.Wait(300);
        ScrubTo(0);
        mark = Bus.Mark;
        double peak = 0;
        for (int i = 1; i <= 45; i++)
        {
            ScrubTo(4 * i);
            peak = Math.Max(peak, _chart.Speed);
            await Smoke.Wait(16);
        }
        var fast = smoke.Sent(mark).Where(e => e.Source == "trading.chart").ToList();
        smoke.Check("scrub.fast", fast.Count(e => e.Waveform == Waveform.Hover) <= 3 && fast.Count(e => e.Waveform == Waveform.Grow) == 1 && peak > ChartScrubber.FastBarsPerSecond,
            $"{At(0)} → {At(_chart.Bar)} at up to {peak:0} bars a second: {smoke.Summary(mark)}; the HUD read {StatValue(_speedStat).Text}");

        // Keys: Home jumps silently and each arrow is a bar. A wheel notch is a bar; two fingers move a bar every 20 units.
        Key(VirtualKey.Home);
        await Smoke.Wait(300);
        mark = Bus.Mark;
        for (int i = 0; i < 3; i++)
        {
            Key(VirtualKey.Right);
            await Smoke.Wait(120);
        }
        smoke.Check("keys.scrub", _chart.Bar == 3 && smoke.Count(mark, Waveform.Hover, "trading.chart") == 3 && smoke.Sent(mark).Count == 3,
            $"Home, then Right ×3: {At(_chart.Bar)}; {smoke.Summary(mark)}");
        int before = _chart.Bar;
        WheelBy(120, notch: true);
        smoke.Check("wheel.notch", _chart.Bar == before + 1, $"a notch moved {At(before)} → {At(_chart.Bar)}");
        await Smoke.Wait(60);
        mark = Bus.Mark;
        before = _chart.Bar;
        for (int i = 0; i < 10; i++)
        {
            WheelBy(UnitsPerBar / 2, notch: false);
            await Smoke.Wait(40);
        }
        smoke.Check("wheel.touchpad", _chart.Bar == before + 5 && smoke.Count(mark, Waveform.Hover, "trading.chart") == 5,
            $"ten 10-unit scrolls: {At(before)} → {At(_chart.Bar)}; {smoke.Summary(mark)}");

        // The quantity, dragged from 5,000 up past the hard limit: a Step every 1,000 shares (firmer past the desk limit), an Align
        // at the desk limit and one Collide as the hand keeps pushing against 40,000. A pause, then another push, Collides again.
        await Smoke.Wait(300);
        mark = Bus.Mark;
        for (int q = 5_250; q <= 45_000; q += 250)
        {
            _quantity.Request(q);
            await Smoke.Wait(20);
        }
        var drag = smoke.Sent(mark).Where(e => e.Source == "ticket.quantity").ToList();
        int steps = drag.Count(e => e.Waveform == Waveform.Step), firm = drag.Count(e => e.Waveform == Waveform.Step && e.Requested > 0.7);
        smoke.Check("quantity.drag", steps == 34 && firm == 20 && drag.Count(e => e.Waveform == Waveform.Align) == 1 && drag.Count(e => e.Waveform == Waveform.Collide) == 1
            && _ticket.Quantity == OrderTicket.HardLimit && _quantity.Value == OrderTicket.HardLimit && ReferenceEquals(_quantity.FillBrush, RedFill),
            $"5,000 → 45,000 asked: {smoke.Summary(mark)}, {firm} of the Steps firm; {_qtyText.Text}");
        await Smoke.Wait(350);
        mark = Bus.Mark;
        _quantity.Request(OrderTicket.MaxQuantity);
        smoke.Check("quantity.repush", smoke.Count(mark, Waveform.Collide, "ticket.quantity") == 1 && _ticket.Quantity == OrderTicket.HardLimit && PillText(_ticketPill) == "Collide: hard limit",
            $"a pause, then pushing to 50,000 again: {smoke.Summary(mark)}; {PillText(_ticketPill)}");

        // Typing: a word is refused with an Error and changes nothing; a quantity with a separator is taken.
        await Smoke.Wait(350);
        mark = Bus.Mark;
        Type("lots");
        SubmitTyped();
        smoke.Check("typed.refused", smoke.Count(mark, Waveform.Error, "ticket.typed") == 1 && _ticket.Quantity == OrderTicket.HardLimit && _typed.Text == "lots"
            && _message.Text.Contains("isn't a share quantity", StringComparison.Ordinal), $"\"lots\" + Enter: {smoke.Summary(mark)}; {_message.Text}");
        Type("12,500");
        SubmitTyped();
        smoke.Check("typed.accepted", _ticket.Quantity == 12_500 && _quantity.Value == 12_500 && _typed.Text.Length == 0
            && _qtyText.Text.StartsWith("12,500", StringComparison.Ordinal) && _checkRows.All(r => r.Glyph.Glyph == Passed), $"\"12,500\" + Enter: {_qtyText.Text}; {_message.Text}");

        // The limit: a Step every 5 bps out to +20, then back through last (an Align) to −10.
        await Smoke.Wait(300);
        mark = Bus.Mark;
        for (double bps = 0.5; bps <= 20; bps += 0.5)
        {
            _offset.Request(bps);
            await Smoke.Wait(20);
        }
        smoke.Check("offset.drag", smoke.Count(mark, Waveform.Step, "ticket.offset") == 4 && _ticket.OffsetBps == 20 && _ticket.LimitPrice > _series.Last
            && _limitText.Text == $"+20 bps · {_ticket.LimitPrice:0.00}", $"0 → +20 bps: {smoke.Summary(mark)}; {_limitText.Text}");
        mark = Bus.Mark;
        for (double bps = 19.5; bps >= -10; bps -= 0.5)
        {
            _offset.Request(bps);
            await Smoke.Wait(20);
        }
        string back = string.Join(",", smoke.Sent(mark).Where(e => e.Source == "ticket.offset").Select(e => e.Waveform));
        smoke.Check("offset.last", back == "Step,Step,Step,Align,Step,Step" && _limitText.Text.StartsWith("−10 bps", StringComparison.Ordinal), $"+20 → −10 bps: {back}; {_limitText.Text}");

        // Sell: the button takes the side's color, and Send says what it will do.
        Smoke.Invoke(_sell);
        await Smoke.Wait(60);
        smoke.Check("side.sell", _ticket.Side == Side.Sell && _ticket.LimitPrice < _series.Last && _sendLabel.Text == $"Hold to sell 12,500 at {_ticket.LimitPrice:0.00}"
            && ReferenceEquals(_sendFace.Background, RedInk) && ReferenceEquals(_sell.BorderBrush, RedInk), _sendLabel.Text);
        Smoke.Invoke(_buy);
        _offset.Request(0);
        _quantity.Request(1_000);
        await Smoke.Wait(400);

        // Hold to send 1,000 shares: a Grow as it arms, then Success as it routes, and a row in the blotter.
        mark = Bus.Mark;
        var (order, ms) = await HoldUntilSent();
        smoke.Check("send.routed", order is { Accepted: true, Quantity: 1_000, Side: Side.Buy } && ms >= OrderTicket.HoldMs - 20 && smoke.Count(mark, Waveform.Grow, "ticket.hold") == 1
            && smoke.Count(mark, Waveform.Success, "ticket.send") == 1 && _blotter.Children.Count == 1 && _sendLabel.Text.StartsWith("Routed", StringComparison.Ordinal),
            $"held {ms:0} ms: {smoke.Summary(mark)}; {_message.Text}");

        // 30,000 shares is over the fat-finger notional: the check turns red before sending, and the hold ends in an Error.
        await Smoke.Wait(400);
        Type("30000");
        SubmitTyped();
        bool notionalRed = _checkRows[1].Glyph.Glyph == Failed;
        mark = Bus.Mark;
        (order, ms) = await HoldUntilSent();
        smoke.Check("send.blocked", order is { Accepted: false } && order.Reason.Contains("Notional", StringComparison.Ordinal) && notionalRed
            && smoke.Count(mark, Waveform.Error, "ticket.send") == 1 && smoke.Count(mark, Waveform.Success) == 0 && _sendLabel.Text == "Blocked by the Notional check"
            && _blotter.Children.Count == 2, $"held {ms:0} ms: {smoke.Summary(mark)}; {_message.Text}");

        // Letting go early sends nothing.
        await Smoke.Wait(400);
        mark = Bus.Mark;
        int count = _ticket.Orders.Count;
        PressSend();
        await Smoke.Wait(300);
        double midway = _sendProgress.Width;
        ReleaseSend();
        await Smoke.Wait(700);
        smoke.Check("send.cancel", _ticket.Orders.Count == count && midway > 0 && _sendProgress.Width == 0 && smoke.Count(mark, Waveform.Grow, "ticket.hold") == 1
            && smoke.Count(mark, Waveform.Success) + smoke.Count(mark, Waveform.Error) == 0 && _message.Text.Contains("nothing was sent", StringComparison.Ordinal),
            $"let go at 300 ms ({midway:0} DIP of progress): {smoke.Summary(mark)}; {_message.Text}");

        // The screenshot: a sensible ticket, and the crosshair on the news bar after a slow read into it.
        Type("12500");
        SubmitTyped();
        _chart.Leave();
        ScrubTo(112);
        await Smoke.Wait(300);
        for (int i = 113; i <= _series.NewsBar; i++)
        {
            ScrubTo(i);
            await Smoke.Wait(70);
        }
        var news = _series.Bars[_series.NewsBar];
        smoke.Check("chart.final", PillText(_chartPill) == "Grow: the news" && _priceTagText.Text == news.Close.ToString("0.00", CultureInfo.InvariantCulture)
            && _timeTagText.Text == Time(news), $"{_readout.Text} | {PillText(_chartPill)}");
        await Smoke.Wait(350);
        await smoke.CaptureAsync(Tag);
    }
}
