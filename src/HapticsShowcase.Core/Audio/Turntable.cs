using HapticsShowcase.Haptics;

namespace HapticsShowcase.Audio;

/// <summary>A sound starting at <paramref name="Seconds"/> into the record. The cue is where the DJ's sticker marks the record.</summary>
public readonly record struct Onset(double Seconds, double Strength, string Label, bool Cue);

/// <summary>One locked groove of audio with its onsets and a loudness envelope (100 frames a second, 0 to 1).</summary>
public sealed class Record
{
    public const int EnvelopeRate = 100;

    public Record(string name, float[] samples, int rate, IReadOnlyList<Onset> onsets)
    {
        Name = name;
        Samples = samples;
        Rate = rate;
        Onsets = onsets;
        int frames = Math.Max(1, (int)Math.Ceiling(Seconds * EnvelopeRate));
        Envelope = new float[frames];
        int hop = Math.Max(1, rate / EnvelopeRate);
        float max = 1e-6f;
        for (int f = 0; f < frames; f++)
        {
            double sum = 0;
            int count = 0;
            for (int i = f * hop; i < Math.Min(samples.Length, (f + 1) * hop); i++, count++) sum += samples[i] * (double)samples[i];
            Envelope[f] = count > 0 ? (float)Math.Sqrt(sum / count) : 0;
            max = Math.Max(max, Envelope[f]);
        }
        for (int f = 0; f < frames; f++) Envelope[f] /= max;
    }

    public string Name { get; }

    public float[] Samples { get; }

    public int Rate { get; }

    public double Seconds => Samples.Length / (double)Rate;

    public IReadOnlyList<Onset> Onsets { get; }

    public float[] Envelope { get; }

    public double EnvelopeAt(double seconds)
    {
        int frame = (int)(HapticMath.Mod(seconds, Seconds) * EnvelopeRate);
        return Envelope[Math.Clamp(frame, 0, Envelope.Length - 1)];
    }

    /// <summary>The audio at a fractional sample index, cubic (Hermite) interpolated, wrapping around the groove.</summary>
    public float SampleAt(double index)
    {
        int n = Samples.Length;
        double wrapped = HapticMath.Mod(index, n);
        int i1 = (int)wrapped;
        double f = wrapped - i1;
        if (i1 >= n) { i1 = 0; f = 0; }
        float y0 = Samples[(i1 - 1 + n) % n], y1 = Samples[i1], y2 = Samples[(i1 + 1) % n], y3 = Samples[(i1 + 2) % n];
        double c1 = 0.5 * (y2 - y0);
        double c2 = y0 - 2.5 * y1 + 2 * y2 - 0.5 * y3;
        double c3 = 0.5 * (y3 - y0) + 1.5 * (y1 - y2);
        return (float)(((c3 * f + c2) * f + c1) * f + y1);
    }
}

public static class Records
{
    /// <summary>
    /// The scratch record: one revolution at 33⅓ RPM (1.8 s) holding "ahh" at the cue, a horn stab, a kick and a snare, with the
    /// light crackle of vinyl locked to the groove so it scratches with the sound.
    /// </summary>
    public static Record Scratch()
    {
        double seconds = 60.0 / TurntableDeck.Rpm;
        var buffer = new float[(int)Math.Round(seconds * Synth.Rate)];
        Synth.Mix(buffer, Synth.Vowel(), 0.0, 0.95f);
        Synth.Mix(buffer, Synth.Horn(), 0.80, 0.85f);
        Synth.Mix(buffer, Synth.Kick(), 1.30, 0.9f);
        Synth.Mix(buffer, Synth.Snare(), 1.52, 0.75f);
        var rng = new Rng(101);
        for (int i = 0; i < buffer.Length; i++) buffer[i] += (float)(0.004 * rng.Signed());
        for (int pop = 0; pop < 14; pop++)
        {
            int at = rng.Range(0, buffer.Length - 200);
            double size = 0.04 + 0.12 * rng.Unit();
            for (int i = 0; i < 120; i++) buffer[at + i] += (float)(size * Math.Exp(-i / 18.0) * (i % 2 == 0 ? 1 : -0.6));
        }
        Onset[] onsets =
        [
            new(0.0, 1.0, "Ahh", true),
            new(0.80, 0.9, "Horn", false),
            new(1.30, 0.85, "Kick", false),
            new(1.52, 0.7, "Snare", false),
        ];
        return new Record("Scratch record: Ahh / Horn / Kick / Snare", buffer, Synth.Rate, onsets);
    }
}

/// <summary>
/// A turntable's platter and the scratch record on it. The platter spins at 33⅓ RPM when the motor is on (with spin-up and
/// braking), follows the DJ's hand while it holds the record, and plays the groove at whatever speed and direction it turns.
/// Thread-safe: the UI thread moves the hand, the audio thread renders and advances the physics.
/// </summary>
public sealed class TurntableDeck(Record record)
{
    public const double Rpm = 100.0 / 3.0;
    public const double HandFollowSeconds = 0.010;
    public const double SpinUpSeconds = 0.22;
    public const double BrakeSeconds = 0.45;

    /// <summary>Platter speed at 33⅓ RPM, radians a second (2π every 1.8 s).</summary>
    public static readonly double NominalOmega = 2 * Math.PI * Rpm / 60.0;

    private readonly object _gate = new();
    private double _angle, _omega, _hand, _pitch;
    private double _gain = 1, _gainTarget = 1;
    private bool _motor, _handDown;
    private double _dcIn, _dcOut;
    private long _rendered;

    public Record Record { get; } = record;

    /// <summary>Platter rotation in radians, cumulative (it does not wrap).</summary>
    public double Angle { get { lock (_gate) return _angle; } }

    public double Omega { get { lock (_gate) return _omega; } }

    public bool MotorOn
    {
        get { lock (_gate) return _motor; }
        set { lock (_gate) _motor = value; }
    }

    /// <summary>Pitch fader as a fraction: +0.08 is +8 %.</summary>
    public double Pitch
    {
        get { lock (_gate) return _pitch; }
        set { lock (_gate) _pitch = Math.Clamp(value, -0.5, 0.5); }
    }

    /// <summary>Output gain the deck ramps to over about 2 ms (crossfader and cut button), so cuts don't click.</summary>
    public double Gain
    {
        get { lock (_gate) return _gainTarget; }
        set { lock (_gate) _gainTarget = Math.Clamp(value, 0, 1); }
    }

    public bool HandDown { get { lock (_gate) return _handDown; } }

    public long RenderedSamples { get { lock (_gate) return _rendered; } }

    /// <summary>Where the stylus is in the groove, in seconds from the cue.</summary>
    public double PositionSeconds => SecondsAt(Angle);

    public double SecondsAt(double angle) => HapticMath.Mod(angle / NominalOmega, Record.Seconds);

    public void Grab(double handAngle)
    {
        lock (_gate)
        {
            _handDown = true;
            _hand = handAngle;
        }
    }

    public void MoveHand(double handAngle)
    {
        lock (_gate) _hand = handAngle;
    }

    public void Release()
    {
        lock (_gate) _handDown = false;
    }

    /// <summary>Runs the physics without audio, for when no audio device is available.</summary>
    public void Advance(double seconds)
    {
        if (seconds <= 0) return;
        lock (_gate)
        {
            int steps = Math.Clamp((int)Math.Ceiling(seconds / 0.001), 1, 1000);
            double dt = seconds / steps;
            for (int i = 0; i < steps; i++) StepPhysics(dt, 1 - Math.Exp(-dt / HandFollowSeconds), 1 - Math.Exp(-dt / SpinUpSeconds), 1 - Math.Exp(-dt / BrakeSeconds));
        }
    }

    /// <summary>Advances the physics one sample at a time and adds the groove's sound to <paramref name="mono"/>.</summary>
    public void RenderAdd(Span<float> mono, int sampleRate)
    {
        lock (_gate)
        {
            double dt = 1.0 / sampleRate;
            double kHand = 1 - Math.Exp(-dt / HandFollowSeconds), kUp = 1 - Math.Exp(-dt / SpinUpSeconds), kBrake = 1 - Math.Exp(-dt / BrakeSeconds);
            double kGain = 1 - Math.Exp(-dt / 0.002);
            double samplesPerRadian = Record.Rate / NominalOmega;
            for (int i = 0; i < mono.Length; i++)
            {
                StepPhysics(dt, kHand, kUp, kBrake);
                _gain += (_gainTarget - _gain) * kGain;
                double x = Record.SampleAt(_angle * samplesPerRadian) * _gain;
                // DC blocker: a record held still outputs a constant, which must fade to silence.
                double y = x - _dcIn + 0.995 * _dcOut;
                _dcIn = x;
                _dcOut = y;
                mono[i] += (float)y;
            }
            _rendered += mono.Length;
        }
    }

    private void StepPhysics(double dt, double kHand, double kUp, double kBrake)
    {
        if (_handDown)
        {
            double next = _angle + (_hand - _angle) * kHand;
            _omega = (next - _angle) / dt;
            _angle = next;
            return;
        }
        double target = _motor ? NominalOmega * (1 + _pitch) : 0;
        _omega += (target - _omega) * (_motor ? kUp : kBrake);
        _angle += _omega * dt;
    }
}

/// <summary>Loops a buffer (the beat under the scratch), resampled to the output rate.</summary>
public sealed class LoopPlayer(float[] loop, int sourceRate = Synth.Rate)
{
    private double _position;

    public volatile bool Playing;

    public float Gain { get; set; } = 0.5f;

    public void Restart() => _position = 0;

    public void RenderAdd(Span<float> mono, int sampleRate)
    {
        if (!Playing || loop.Length == 0) return;
        double step = sourceRate / (double)sampleRate;
        for (int i = 0; i < mono.Length; i++)
        {
            int a = (int)_position;
            double f = _position - a;
            mono[i] += (float)((loop[a] * (1 - f) + loop[(a + 1) % loop.Length] * f) * Gain);
            _position += step;
            if (_position >= loop.Length) _position -= loop.Length;
        }
    }
}

/// <summary>
/// Sums everything audible: the turntable, the beat and short one-shot sounds, with a soft limiter. <see cref="Render"/> runs on
/// the audio thread; the setters and <see cref="Play"/> are safe from any thread.
/// </summary>
public sealed class Mixer
{
    private readonly object _gate = new();
    private readonly List<(float[] Sound, double Position, float Gain)> _voices = [];
    private volatile TurntableDeck? _deck;
    private volatile LoopPlayer? _loop;
    private long _frames;

    public TurntableDeck? Deck { get => _deck; set => _deck = value; }

    public LoopPlayer? Loop { get => _loop; set => _loop = value; }

    public float Volume { get; set; } = 0.8f;

    public bool Muted { get; set; }

    public long FramesRendered => Interlocked.Read(ref _frames);

    public void Play(float[] sound, float gain = 1f)
    {
        if (Muted) return;
        lock (_gate)
        {
            if (_voices.Count >= 12) _voices.RemoveAt(0);
            _voices.Add((sound, 0, gain));
        }
    }

    public void Render(Span<float> mono, int sampleRate)
    {
        mono.Clear();
        _deck?.RenderAdd(mono, sampleRate);
        _loop?.RenderAdd(mono, sampleRate);
        lock (_gate)
        {
            double step = Synth.Rate / (double)sampleRate;
            for (int v = _voices.Count - 1; v >= 0; v--)
            {
                var (sound, position, gain) = _voices[v];
                for (int i = 0; i < mono.Length && position < sound.Length - 1; i++, position += step)
                {
                    int a = (int)position;
                    double f = position - a;
                    mono[i] += (float)((sound[a] * (1 - f) + sound[a + 1] * f) * gain);
                }
                if (position >= sound.Length - 1) _voices.RemoveAt(v);
                else _voices[v] = (sound, position, gain);
            }
        }
        float volume = Muted ? 0 : Volume;
        for (int i = 0; i < mono.Length; i++) mono[i] = (float)Math.Tanh(mono[i] * volume);
        Interlocked.Add(ref _frames, mono.Length);
    }
}
