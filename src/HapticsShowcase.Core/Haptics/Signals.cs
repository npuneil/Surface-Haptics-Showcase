namespace HapticsShowcase.Haptics;

/// <summary>
/// Turns motion into texture grains by distance travelled, not by time: a grain every <see cref="Spacing"/> units, jittered so the
/// surface doesn't feel like a metronome, slightly denser when moving fast, and never while standing still. Sensory Studio tunes
/// its sand and powder textures the same way.
/// </summary>
public sealed class TextureEmitter
{
    private double _travel;
    private double _next;
    private double _speed;
    private uint _state;

    public TextureEmitter(double spacing, uint seed = 0x9E3779B9)
    {
        Spacing = spacing;
        _state = seed == 0 ? 1u : seed;
        _next = NextSpacing();
    }

    /// <summary>Distance between grains, in the caller's units (degrees, DIPs, numbers).</summary>
    public double Spacing { get; set; }

    /// <summary>Each gap varies by up to this fraction either way.</summary>
    public double Jitter { get; set; } = 0.18;

    /// <summary>Speed (units per second) at which gaps shrink by the full <see cref="FastReduction"/>.</summary>
    public double FastSpeed { get; set; } = 1000;

    public double FastReduction { get; set; } = 0.30;

    /// <summary>Weight of each new speed sample in the smoothed <see cref="Speed"/>.</summary>
    public double Smoothing { get; set; } = 0.35;

    /// <summary>Smoothed speed, units per second.</summary>
    public double Speed => _speed;

    /// <summary>Adds a move of <paramref name="distance"/> over <paramref name="seconds"/>; true when a grain is due.</summary>
    public bool Feed(double distance, double seconds)
    {
        distance = Math.Abs(distance);
        if (seconds > 0) _speed += Smoothing * (distance / Math.Max(seconds, 0.001) - _speed);
        if (distance <= 1e-9) return false;
        _travel += distance;
        if (_travel < _next) return false;
        _travel -= _next;
        // Bounded backlog: a fast flick banks at most one more grain instead of a burst.
        if (_travel > _next) _travel = _next;
        _next = NextSpacing();
        return true;
    }

    public void Reset()
    {
        _travel = 0;
        _speed = 0;
    }

    private double NextSpacing()
    {
        double jittered = Spacing * (1 + Jitter * (2 * NextUnit() - 1));
        double fast = Math.Clamp(_speed / Math.Max(FastSpeed, 1e-9), 0, 1);
        return Math.Max(1e-6, jittered * (1 - FastReduction * fast));
    }

    private double NextUnit()
    {
        _state = unchecked(_state * 1664525u + 1013904223u);
        return (_state >> 8) / 16777216.0;
    }
}

/// <summary>Detents crossed by one update: <see cref="Count"/> of them, from <see cref="First"/> to <see cref="Last"/>.</summary>
public readonly record struct DetentCrossing(int Count, int Direction, long First, long Last)
{
    public static readonly DetentCrossing None = new(0, 0, 0, 0);

    public bool Any => Count > 0;

    public IEnumerable<long> Indexes()
    {
        for (int i = 0; i < Count; i++) yield return First + (long)i * Direction;
    }

    public bool Crossed(long index) => Count > 0 && (Direction > 0 ? index >= First && index <= Last : index <= First && index >= Last);
}

/// <summary>
/// Detents at <see cref="Origin"/> + k × <see cref="Step"/> on a continuous value. A detent counts as crossed once the value is
/// <see cref="Hysteresis"/> of a step past it, so a finger resting on a detent never chatters.
/// </summary>
public sealed class DetentTracker(double step, double origin = 0, double hysteresis = 0.12)
{
    private long _region;
    private bool _started;

    public double Step { get; } = step;

    public double Origin { get; } = origin;

    public double Hysteresis { get; } = hysteresis;

    public double DetentValue(long index) => Origin + index * Step;

    public void Reset(double value)
    {
        _region = (long)Math.Floor((value - Origin) / Step);
        _started = true;
    }

    public DetentCrossing Update(double value)
    {
        if (!_started || double.IsNaN(value))
        {
            if (!double.IsNaN(value)) Reset(value);
            return DetentCrossing.None;
        }
        double raw = (value - Origin) / Step;
        if (raw >= _region + 1 + Hysteresis)
        {
            long region = (long)Math.Floor(raw - Hysteresis);
            var up = new DetentCrossing((int)Math.Min(int.MaxValue, region - _region), 1, _region + 1, region);
            _region = region;
            return up;
        }
        if (raw < _region - Hysteresis)
        {
            long region = (long)Math.Floor(raw + Hysteresis);
            var down = new DetentCrossing((int)Math.Min(int.MaxValue, _region - region), -1, _region, region + 1);
            _region = region;
            return down;
        }
        return DetentCrossing.None;
    }
}

/// <summary>
/// Detents on a value shown as its nearest detent (a slider, a stack of slices, a quantity): reports each detent the value
/// arrives at, so the pulse lands as the shown value ticks, in either direction and for exact steps (arrow keys, wheel notches)
/// too. Arriving needs <see cref="DetentTracker.Hysteresis"/> of a step beyond the halfway point, so resting there never chatters.
/// </summary>
public sealed class NearestDetent(double step, double origin = 0, double hysteresis = 0.12)
{
    private readonly DetentTracker _halfway = new(step, origin - step / 2, hysteresis);

    public double Step => _halfway.Step;

    public void Reset(double value) => _halfway.Reset(value);

    /// <summary>Detents arrived at, in travel order: <see cref="DetentCrossing.Last"/> is the one the value now shows.</summary>
    public DetentCrossing Update(double value)
    {
        var crossed = _halfway.Update(value);
        if (!crossed.Any || crossed.Direction > 0) return crossed;
        // Crossing halfway point k on the way down arrives at detent k - 1.
        return new DetentCrossing(crossed.Count, -1, crossed.First - 1, crossed.Last - 1);
    }
}

/// <summary>
/// True once when a condition starts, then quiet until the condition has been false for <see cref="ReleaseMs"/>: a boundary
/// fires once per contact, not on every move along it.
/// </summary>
public sealed class EdgeLatch(double releaseMs = 0)
{
    private double _falseSince = double.NaN;

    public double ReleaseMs { get; set; } = releaseMs;

    public bool Active { get; private set; }

    public bool Update(bool condition, double nowMs)
    {
        if (condition)
        {
            _falseSince = double.NaN;
            if (Active) return false;
            Active = true;
            return true;
        }
        if (Active)
        {
            if (double.IsNaN(_falseSince)) _falseSince = nowMs;
            if (nowMs - _falseSince >= ReleaseMs) Active = false;
        }
        return false;
    }

    public void Reset()
    {
        Active = false;
        _falseSince = double.NaN;
    }
}

/// <summary>Smoothed rate of change of a value, in units per second, for speed filters ("intent detection").</summary>
public sealed class SpeedMeter(double smoothing = 0.35)
{
    private double _value = double.NaN;
    private double _timeMs;

    public double Speed { get; private set; }

    public double Update(double value, double nowMs)
    {
        if (!double.IsNaN(_value))
        {
            double seconds = Math.Max(nowMs - _timeMs, 1) / 1000.0;
            Speed += smoothing * (Math.Abs(value - _value) / seconds - Speed);
        }
        _value = value;
        _timeMs = nowMs;
        return Speed;
    }

    public void Reset()
    {
        _value = double.NaN;
        Speed = 0;
    }
}

public static class HapticMath
{
    public static double Mod(double value, double modulus) => ((value % modulus) + modulus) % modulus;

    public static long Mod(long value, long modulus) => ((value % modulus) + modulus) % modulus;

    /// <summary>An angle difference wrapped to (-π, π].</summary>
    public static double WrapAngle(double radians)
    {
        double a = Mod(radians + Math.PI, 2 * Math.PI) - Math.PI;
        return a <= -Math.PI ? a + 2 * Math.PI : a;
    }

    /// <summary>Shortest signed distance from <paramref name="from"/> to <paramref name="to"/> on a circle of <paramref name="size"/>.</summary>
    public static double CircularDelta(double from, double to, double size)
    {
        double d = Mod(to - from, size);
        return d > size / 2 ? d - size : d;
    }

    /// <summary>True when value + k × period lies in (low, high] for some whole k: a periodic marker passed by a move.</summary>
    public static bool CrossesPeriodic(double low, double high, double marker, double period)
    {
        if (high <= low) return false;
        double k = Math.Ceiling((low - marker) / period);
        double first = marker + k * period;
        if (first <= low) first += period;
        return first <= high;
    }
}
