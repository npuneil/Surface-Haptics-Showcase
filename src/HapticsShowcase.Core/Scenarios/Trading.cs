using HapticsShowcase.Audio;
using HapticsShowcase.Haptics;

namespace HapticsShowcase.Scenarios;

public sealed record Bar(int Index, TimeSpan Time, double Open, double High, double Low, double Close, long Volume)
{
    public double Range => High - Low;
}

/// <summary>
/// A synthetic session of one-minute bars for a fictional stock: it ranges between support and resistance (testing each a few
/// times) until a headline breaks it out. Seeded, so every run is the same. Not market data and not advice.
/// </summary>
public sealed class MarketSeries
{
    private MarketSeries(string symbol, IReadOnlyList<Bar> bars, double support, double resistance, int newsBar, string headline)
    {
        Symbol = symbol;
        Bars = bars;
        Support = support;
        Resistance = resistance;
        NewsBar = newsBar;
        Headline = headline;
        Vwap = new double[bars.Count];
        double pv = 0, volume = 0;
        for (int i = 0; i < bars.Count; i++)
        {
            pv += (bars[i].High + bars[i].Low + bars[i].Close) / 3 * bars[i].Volume;
            volume += bars[i].Volume;
            Vwap[i] = pv / volume;
        }
        AverageRange = bars.Average(b => b.Range);
    }

    public const double LevelTolerance = 0.06;

    public string Symbol { get; }

    public IReadOnlyList<Bar> Bars { get; }

    public double[] Vwap { get; }

    public double Support { get; }

    public double Resistance { get; }

    public int NewsBar { get; }

    public string Headline { get; }

    public double AverageRange { get; }

    public double Last => Bars[^1].Close;

    /// <summary>The bar's range touches support or resistance (bars trading clear of both, like those after the breakout, don't).</summary>
    public bool TestsLevel(int index) => index >= 0 && index < Bars.Count && (Touches(Bars[index], Resistance) || Touches(Bars[index], Support));

    private static bool Touches(Bar bar, double level) => bar.High >= level - LevelTolerance && bar.Low <= level + LevelTolerance;

    public static MarketSeries Generate(int seed = 11, int count = 180)
    {
        var rng = new Rng((uint)seed);
        const double support = 182.00, resistance = 185.00;
        int newsBar = (int)(count * 0.66);
        var bars = new List<Bar>(count);
        double price = 183.4;
        for (int i = 0; i < count; i++)
        {
            double open = price, close;
            double sigma = i < newsBar ? 0.11 : 0.16;
            if (i < newsBar)
            {
                // The walk lags its target (0.12 a bar passes about 68% of a 46-bar swing), so ±2.4 carries it into both levels.
                double target = 183.5 + 2.4 * Math.Sin(2 * Math.PI * i / 46.0);
                close = open + 0.12 * (target - open) + sigma * rng.Gaussian();
            }
            else if (i == newsBar) close = open * 1.021;
            else close = open + 0.05 * (187.6 - open) + sigma * rng.Gaussian();
            double high = Math.Max(open, close) + Math.Abs(rng.Gaussian()) * 0.06;
            double low = Math.Min(open, close) - Math.Abs(rng.Gaussian()) * 0.06;
            if (i < newsBar)
            {
                // Before the news the range holds: highs stall at resistance, lows at support, with a wick back inside.
                if (high > resistance + 0.03)
                {
                    high = resistance + 0.03 * rng.Unit();
                    close = Math.Min(close, resistance - 0.08 - 0.1 * rng.Unit());
                    open = Math.Min(open, high);
                }
                if (low < support - 0.03)
                {
                    low = support - 0.03 * rng.Unit();
                    close = Math.Max(close, support + 0.08 + 0.1 * rng.Unit());
                    open = Math.Max(open, low);
                }
                high = Math.Max(high, Math.Max(open, close));
                low = Math.Min(low, Math.Min(open, close));
            }
            else if (i == newsBar) high = close + 0.35;
            double u = 1 + 1.6 * Math.Exp(-i / 22.0) + 1.1 * Math.Exp(-(count - 1 - i) / 26.0);
            long volume = (long)(9000 * u * (0.7 + 0.6 * rng.Unit()) * (i == newsBar ? 6.5 : i > newsBar && i < newsBar + 6 ? 2.4 : 1));
            bars.Add(new Bar(i, TimeSpan.FromMinutes(9 * 60 + 30 + i), Math.Round(open, 2), Math.Round(high, 2), Math.Round(low, 2), Math.Round(close, 2), volume));
            price = close;
        }
        return new MarketSeries("CTSO", bars, support, resistance, newsBar, "Contoso Robotics wins a multi-year fleet contract");
    }
}

/// <summary>
/// Scrubbing a chart by feel: a Hover as each bar arrives (stronger the wider its range, so volatility is felt), a sharp Align
/// on bars that test support or resistance, and a Grow on the news bar. Bar textures drop out above
/// <see cref="FastBarsPerSecond"/> so a quick sweep only shows the landmarks.
/// </summary>
public sealed class ChartScrubber(HapticBus bus, MarketSeries series)
{
    public const double FastBarsPerSecond = 40;

    private readonly NearestDetent _bars = new(1, 0, 0.15);
    private readonly SpeedMeter _speed = new(0.4);
    private readonly PulsePicker _pick = new();
    private bool _active;

    public MarketSeries Series { get; } = series;

    public double Position { get; private set; }

    public int Bar => (int)Math.Clamp(Math.Round(Position), 0, Series.Bars.Count - 1);

    public bool Active => _active;

    /// <summary>How fast the crosshair is moving, in bars a second (0 once it has left the chart).</summary>
    public double Speed => _active ? _speed.Speed : 0;

    public int LevelTests { get; private set; }

    public void ScrubTo(double barPosition, double nowMs)
    {
        if (double.IsNaN(barPosition)) return;
        Position = Math.Clamp(barPosition, 0, Series.Bars.Count - 1);
        if (!_active)
        {
            _active = true;
            _bars.Reset(Position);
            _speed.Reset();
            _speed.Update(Position, nowMs);
            return;
        }
        double speed = _speed.Update(Position, nowMs);
        var arrived = _bars.Update(Position);
        if (!arrived.Any) return;
        bool news = false;
        foreach (long index in arrived.Indexes())
        {
            int i = (int)index;
            if (i == Series.NewsBar) news = true;
            else if (Series.TestsLevel(i))
            {
                LevelTests++;
                _pick.Offer(Waveform.Align, 0.9, PulseKind.Event);
            }
        }
        if (news)
        {
            // The news outranks any level test passed in the same move: a fast sweep over both still lands on the headline.
            _pick.Clear();
            bus.Pulse(Waveform.Grow, 0.9, PulseKind.Event, "trading.chart");
            return;
        }
        if (speed <= FastBarsPerSecond)
        {
            var bar = Series.Bars[(int)arrived.Last];
            _pick.Offer(Waveform.Hover, 0.2 + 0.6 * Math.Clamp(bar.Range / (2 * Series.AverageRange), 0, 1), PulseKind.Texture);
        }
        _pick.Commit(bus, "trading.chart");
    }

    public void Leave() => _active = false;
}

public enum Side { Buy, Sell }

public sealed record RiskCheck(string Name, bool Passed, string Detail);

public sealed record Order(int Id, Side Side, int Quantity, double LimitPrice, double Notional, bool Accepted, string Reason);

/// <summary>
/// An order ticket whose limits you can feel. Quantity: a Step every 1,000 shares, firmer past the 20,000 desk limit, an Align
/// at that limit and a Collide against the 40,000 hard limit (the slider won't go further). Limit offset: a Step every 5 bps and
/// an Align at zero. Sending is hold-to-confirm: Grow as the hold arms, then Success if it passes the risk checks, Error if not.
/// </summary>
public sealed class OrderTicket
{
    public const int MaxQuantity = 50_000;
    public const int SoftLimit = 20_000;
    public const int HardLimit = 40_000;
    public const int QuantityStep = 1_000;
    public const double MaxOffsetBps = 50;
    public const double OffsetStep = 5;
    public const double FatFingerNotional = 5_000_000;
    public const double FatFingerBps = 25;
    public const double HoldMs = 800;

    private readonly HapticBus _bus;
    private readonly Func<double> _reference;
    private readonly NearestDetent _quantity = new(QuantityStep, 0, 0.12);
    private readonly NearestDetent _offset = new(OffsetStep, 0, 0.12);
    private readonly EdgeLatch _wall = new();
    private readonly PulsePicker _pick = new();
    private double? _holdStart;

    public OrderTicket(HapticBus bus, Func<double> referencePrice, int quantity = 5_000)
    {
        _bus = bus;
        _reference = referencePrice;
        Quantity = quantity;
        _quantity.Reset(quantity);
        _offset.Reset(0);
    }

    public Side Side { get; set; } = Side.Buy;

    public int Quantity { get; private set; }

    public double OffsetBps { get; private set; }

    public double ReferencePrice => _reference();

    /// <summary>The limit: the offset in basis points from the last price, whichever the side (a sell at −10 bps rests 10 bps below last).</summary>
    public double LimitPrice => Math.Round(ReferencePrice * (1 + OffsetBps / 10_000), 2);

    public double Notional => Quantity * LimitPrice;

    public bool AtWall => _wall.Active;

    public List<Order> Orders { get; } = [];

    public string? Message { get; private set; }

    /// <summary>The hold's progress, 0 to 1, or null when not holding.</summary>
    public double? HoldProgress(double nowMs) => _holdStart is { } start ? Math.Clamp((nowMs - start) / HoldMs, 0, 1) : null;

    /// <summary>Sets the quantity from a drag; asking past the hard limit pins it there with a Collide (once per push).</summary>
    public void DragQuantity(double requested, double nowMs)
    {
        if (double.IsNaN(requested)) return;
        Message = null;
        double clamped = Math.Clamp(requested, 0, HardLimit);
        Quantity = (int)(Math.Round(clamped / 100) * 100);
        var arrived = _quantity.Update(clamped);
        if (_wall.Update(requested > HardLimit, nowMs)) _pick.Offer(Waveform.Collide, 1.0, PulseKind.Event);
        if (arrived.Any)
        {
            if (arrived.Crossed(SoftLimit / QuantityStep)) _pick.Offer(Waveform.Align, 0.95, PulseKind.Event);
            else _pick.Offer(Waveform.Step, arrived.Last * QuantityStep > SoftLimit ? 0.75 : 0.35, PulseKind.Detent);
        }
        _pick.Commit(_bus, "ticket.quantity");
    }

    /// <summary>Letting go of the quantity slider: the next push past the hard limit is a new one, and Collides again.</summary>
    public void EndQuantityDrag() => _wall.Reset();

    public void DragOffset(double bps, double nowMs)
    {
        if (double.IsNaN(bps)) return;
        Message = null;
        OffsetBps = Math.Round(Math.Clamp(bps, -MaxOffsetBps, MaxOffsetBps) * 2) / 2;
        var arrived = _offset.Update(OffsetBps);
        if (!arrived.Any) return;
        if (arrived.Crossed(0)) _bus.Pulse(Waveform.Align, 0.9, PulseKind.Event, "ticket.offset");
        else _bus.Pulse(Waveform.Step, 0.4, PulseKind.Detent, "ticket.offset");
    }

    /// <summary>A typed quantity: whole shares from 0 to the hard limit. Anything else is refused or clamped, with an Error.</summary>
    public bool TypeQuantity(string text, double nowMs)
    {
        if (!int.TryParse(text.Replace(",", "").Replace("_", "").Trim(), out int typed) || typed < 0)
        {
            Message = $"\"{text}\" isn't a share quantity.";
            _bus.Pulse(Waveform.Error, 1.0, PulseKind.Event, "ticket.typed");
            return false;
        }
        bool clamped = typed > HardLimit;
        Quantity = Math.Min(typed, HardLimit);
        _quantity.Reset(Quantity);
        if (clamped)
        {
            Message = $"{typed:N0} is over the {HardLimit:N0} share hard limit; set to {HardLimit:N0}.";
            _bus.Pulse(Waveform.Error, 1.0, PulseKind.Event, "ticket.typed");
            return false;
        }
        Message = null;
        return true;
    }

    public IReadOnlyList<RiskCheck> Checks() =>
    [
        new("Quantity", Quantity > 0 && Quantity <= HardLimit, Quantity <= 0 ? "Nothing to send" : $"{Quantity:N0} of {HardLimit:N0} max"),
        new("Notional", Notional <= FatFingerNotional, $"{Notional:C0} of {FatFingerNotional:C0} max"),
        new("Price", Math.Abs(OffsetBps) <= FatFingerBps, $"{OffsetBps:+0.#;-0.#;0} bps from last, ±{FatFingerBps} max"),
    ];

    public void BeginHold(double nowMs)
    {
        if (_holdStart is not null) return;
        _holdStart = nowMs;
        Message = null;
        _bus.Pulse(Waveform.Grow, 0.8, PulseKind.Event, "ticket.hold");
    }

    /// <summary>Call while holding; sends the order once the hold completes.</summary>
    public Order? UpdateHold(double nowMs)
    {
        if (_holdStart is not { } start || nowMs - start < HoldMs) return null;
        _holdStart = null;
        return Send(nowMs);
    }

    /// <summary>Let go before the hold completed: nothing is sent.</summary>
    public void CancelHold() => _holdStart = null;

    private Order Send(double nowMs)
    {
        var failed = Checks().FirstOrDefault(c => !c.Passed);
        var order = new Order(Orders.Count + 1, Side, Quantity, LimitPrice, Notional, failed is null, failed is null ? "Routed" : $"Blocked: {failed.Name} ({failed.Detail})");
        Orders.Add(order);
        Message = order.Reason;
        _bus.Pulse(failed is null ? Waveform.Success : Waveform.Error, 1.0, PulseKind.Event, "ticket.send");
        return order;
    }
}
