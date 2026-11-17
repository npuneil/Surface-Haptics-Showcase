using System.Diagnostics;

namespace HapticsShowcase.Haptics;

/// <summary>Where pulses go: the Windows haptic device in the app, a recorder in tests.</summary>
public interface IHapticOutput
{
    /// <summary>Plays one waveform at an intensity from 0 to 1. True when the device accepted it.</summary>
    bool Send(Waveform waveform, double intensity);

    void Stop();
}

public sealed class NullHapticOutput : IHapticOutput
{
    public static readonly NullHapticOutput Instance = new();

    public bool Send(Waveform waveform, double intensity) => false;

    public void Stop() { }
}

/// <summary>Keeps every send, for tests and for runs with no haptic hardware.</summary>
public sealed class RecordingHapticOutput : IHapticOutput
{
    public List<(Waveform Waveform, double Intensity)> Sent { get; } = [];

    public bool Accept { get; set; } = true;

    public bool Send(Waveform waveform, double intensity)
    {
        Sent.Add((waveform, intensity));
        return Accept;
    }

    public void Stop() { }

    public int Count(Waveform waveform) => Sent.Count(s => s.Waveform == waveform);
}

/// <summary>
/// How a pulse is rate-limited. Textures and detents are many small pulses driven by motion, so they give way; events are the
/// moments that matter (a snap, a boundary, an outcome) and are only held back by their own cooldown.
/// </summary>
public enum PulseKind { Texture, Detent, Event }

public enum PulseOutcome
{
    /// <summary>The device accepted the pulse.</summary>
    Delivered,
    /// <summary>Sent, but no haptic device took it (no device, or no recent input on this thread).</summary>
    NotDelivered,
    /// <summary>Haptics are switched off in the app; the pulse is only shown on the monitor.</summary>
    Muted,
    /// <summary>A texture or detent pulse came too soon after the previous pulse.</summary>
    RateLimited,
    /// <summary>A texture or detent pulse was held back so the event just sent stays distinct.</summary>
    Suppressed,
    /// <summary>The same event fired again within its cooldown.</summary>
    Cooldown,
}

public readonly record struct HapticEvent(
    long Sequence, double TimeMs, Waveform Waveform, double Requested, double Intensity, PulseKind Kind, string Source, PulseOutcome Outcome)
{
    /// <summary>The bus passed it to the device (whether or not the device took it).</summary>
    public bool Sent => Outcome is PulseOutcome.Delivered or PulseOutcome.NotDelivered;
}

public sealed class HapticStats
{
    private readonly Dictionary<Waveform, int> _sent = [];
    private readonly int[] _outcomes = new int[Enum.GetValues<PulseOutcome>().Length];

    public int Count(PulseOutcome outcome) => _outcomes[(int)outcome];

    public int Sent => Count(PulseOutcome.Delivered) + Count(PulseOutcome.NotDelivered);

    public int Delivered => Count(PulseOutcome.Delivered);

    public int Dropped => Count(PulseOutcome.RateLimited) + Count(PulseOutcome.Suppressed) + Count(PulseOutcome.Cooldown);

    public int SentOf(Waveform waveform) => _sent.GetValueOrDefault(waveform);

    public IReadOnlyDictionary<Waveform, int> SentByWaveform => _sent;

    internal void Add(in HapticEvent e)
    {
        _outcomes[(int)e.Outcome]++;
        if (e.Sent) _sent[e.Waveform] = _sent.GetValueOrDefault(e.Waveform) + 1;
    }

    public void Reset()
    {
        _sent.Clear();
        Array.Clear(_outcomes);
    }
}

/// <summary>
/// Every pulse in the app goes through here: the user's on/off switch and strength, the timing rules that keep haptics
/// "signals, not noise", and a log the on-screen monitor and the tests read. Use it from the UI thread only: Windows routes a
/// pulse to the device that most recently gave input to the calling thread.
/// </summary>
public sealed class HapticBus
{
    private readonly Func<double> _clock;
    private readonly HapticEvent[] _ring = new HapticEvent[2048];
    private readonly Dictionary<Waveform, double> _lastByWaveform = [];
    private long _sequence;
    private double _lastSent = double.NegativeInfinity;
    private double _lastEvent = double.NegativeInfinity;

    public HapticBus(IHapticOutput? output = null, Func<double>? clockMs = null)
    {
        Output = output ?? NullHapticOutput.Instance;
        if (clockMs is null)
        {
            var watch = Stopwatch.StartNew();
            clockMs = () => watch.Elapsed.TotalMilliseconds;
        }
        _clock = clockMs;
    }

    public IHapticOutput Output { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>The user's strength slider, 0 to 1.</summary>
    public double Strength { get; set; } = 0.75;

    /// <summary>Least time between texture pulses (and from any pulse to a texture pulse).</summary>
    public double TextureGapMs { get; set; } = 16;

    /// <summary>Least time from any pulse to a detent pulse.</summary>
    public double DetentGapMs { get; set; } = 16;

    /// <summary>After an event, textures and detents wait this long so the event is felt on its own.</summary>
    public double EventQuietMs { get; set; } = 24;

    public HapticStats Stats { get; } = new();

    /// <summary>Raised for every pulse offered, including dropped ones (check <see cref="HapticEvent.Outcome"/>).</summary>
    public event Action<HapticEvent>? Pulsed;

    public double Now => _clock();

    /// <summary>The sequence number the next pulse will get; pass it to <see cref="Since"/> later.</summary>
    public long Mark => _sequence + 1;

    /// <summary>The share of full strength a pulse keeps with the Strength slider at zero, as Sensory Studio does, so the slider's low end stays perceptible.</summary>
    public const double StrengthFloor = 0.35;

    /// <summary>The weakest intensity ever sent, so a pulse the code asked for never goes out at zero.</summary>
    public const double MinIntensity = 0.05;

    /// <summary>The intensity a request is sent at: <c>(floor + (1 − floor) × strength) × requested</c>.</summary>
    public double Scale(double requested) =>
        Math.Clamp((StrengthFloor + (1 - StrengthFloor) * Math.Clamp(Strength, 0, 1)) * Math.Clamp(requested, 0, 1), MinIntensity, 1.0);

    public static double CooldownMs(Waveform waveform) => waveform switch
    {
        Waveform.Collide => 90,
        Waveform.Align => 60,
        Waveform.Grow => 200,
        Waveform.Success or Waveform.Error => 300,
        Waveform.Step or Waveform.Click => 20,
        _ => 30,
    };

    public HapticEvent Pulse(Waveform waveform, double intensity, PulseKind kind, string source)
    {
        double now = _clock();
        double scaled = Scale(intensity);
        PulseOutcome outcome;
        if (kind != PulseKind.Event && now - _lastEvent < EventQuietMs) outcome = PulseOutcome.Suppressed;
        else if (kind == PulseKind.Texture && now - _lastSent < TextureGapMs) outcome = PulseOutcome.RateLimited;
        else if (kind == PulseKind.Detent && now - _lastSent < DetentGapMs) outcome = PulseOutcome.RateLimited;
        else if (kind == PulseKind.Event && now - _lastByWaveform.GetValueOrDefault(waveform, double.NegativeInfinity) < CooldownMs(waveform))
            outcome = PulseOutcome.Cooldown;
        else if (!Enabled) outcome = PulseOutcome.Muted;
        else
        {
            bool delivered;
            try { delivered = Output.Send(waveform, scaled); }
            catch { delivered = false; }
            outcome = delivered ? PulseOutcome.Delivered : PulseOutcome.NotDelivered;
        }
        // A muted pulse still counts for timing, so the monitor shows the same rhythm the user would feel.
        if (outcome is PulseOutcome.Delivered or PulseOutcome.NotDelivered or PulseOutcome.Muted)
        {
            _lastSent = now;
            _lastByWaveform[waveform] = now;
            if (kind == PulseKind.Event) _lastEvent = now;
        }
        var e = new HapticEvent(++_sequence, now, waveform, intensity, scaled, kind, source, outcome);
        _ring[_sequence % _ring.Length] = e;
        Stats.Add(e);
        Pulsed?.Invoke(e);
        return e;
    }

    /// <summary>Pulses logged from <paramref name="mark"/> on (see <see cref="Mark"/>), oldest first; the log keeps the last 2048.</summary>
    public List<HapticEvent> Since(long mark)
    {
        long first = Math.Max(Math.Max(1, mark), _sequence - _ring.Length + 1);
        var list = new List<HapticEvent>((int)Math.Max(0, _sequence - first + 1));
        for (long s = first; s <= _sequence; s++) list.Add(_ring[s % _ring.Length]);
        return list;
    }

    /// <summary>Pulses from the last <paramref name="windowMs"/> milliseconds, oldest first.</summary>
    public List<HapticEvent> Recent(double windowMs)
    {
        double from = _clock() - windowMs;
        var list = new List<HapticEvent>();
        for (long s = _sequence; s >= 1 && s > _sequence - _ring.Length; s--)
        {
            var e = _ring[s % _ring.Length];
            if (e.TimeMs < from) break;
            list.Add(e);
        }
        list.Reverse();
        return list;
    }

    public void Stop()
    {
        try { Output.Stop(); }
        catch { }
    }
}

/// <summary>
/// Collects the pulses one input event could fire and sends only the most important, so a single event never stacks two pulses.
/// </summary>
public sealed class PulsePicker
{
    private Waveform _waveform;
    private double _intensity;
    private PulseKind _kind;
    private int _priority = -1;

    public bool HasPulse => _priority >= 0;

    public Waveform Waveform => HasPulse ? _waveform : Waveform.None;

    public void Offer(Waveform waveform, double intensity, PulseKind kind)
    {
        int priority = Waveforms.Info(waveform).Priority;
        if (priority < _priority || (priority == _priority && intensity <= _intensity)) return;
        (_waveform, _intensity, _kind, _priority) = (waveform, intensity, kind, priority);
    }

    public HapticEvent? Commit(HapticBus bus, string source)
    {
        if (!HasPulse) return null;
        var e = bus.Pulse(_waveform, _intensity, _kind, source);
        Clear();
        return e;
    }

    public void Clear()
    {
        _priority = -1;
        _intensity = 0;
    }
}
