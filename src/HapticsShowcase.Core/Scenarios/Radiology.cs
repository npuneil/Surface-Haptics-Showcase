using HapticsShowcase.Haptics;

namespace HapticsShowcase.Scenarios;

/// <summary>
/// A finding flagged in the scan (by an AI model or a prior read): a nodule, a sphere spanning a slab of slices.
/// <paramref name="Radius"/> is in pixels; <paramref name="Hu"/> is its density.
/// </summary>
public sealed record Finding(int Id, string Label, string Location, int CenterSlice, double X, double Y, double Radius, short Hu)
{
    public double DiameterMm => 2 * Radius * ScanVolume.PixelMm;

    /// <summary>Slices either side of the center the flag covers: the nodule's extent, and never less than 2.</summary>
    public int HalfDepth => Math.Max(2, (int)Math.Floor(Radius * ScanVolume.PixelMm / ScanVolume.SliceMm));

    public int FirstSlice => CenterSlice - HalfDepth;

    public int LastSlice => CenterSlice + HalfDepth;

    public bool Contains(int slice) => slice >= FirstSlice && slice <= LastSlice;

    /// <summary>The nodule's radius in pixels on a slice (0 past its poles).</summary>
    public double RadiusAt(int slice)
    {
        double dz = (slice - CenterSlice) * ScanVolume.SliceMm / ScanVolume.PixelMm;
        double r2 = Radius * Radius - dz * dz;
        return r2 > 0 ? Math.Sqrt(r2) : 0;
    }
}

public sealed record WindowPreset(string Name, double Width, double Level)
{
    public static readonly IReadOnlyList<WindowPreset> All = [new("Lung", 1500, -600), new("Mediastinum", 350, 40), new("Bone", 2000, 300)];
}

/// <summary>
/// A synthetic chest CT: 120 axial slices of 256 × 256 Hounsfield units, built from simple shapes (body, fat, lungs, heart,
/// great vessels, spine, ribs, sternum, table), lung vessels that drift from slice to slice (the look-alikes a reader rules out by
/// scrolling), and three nodules to find. Not patient data and not for clinical use.
/// </summary>
public sealed class ScanVolume
{
    public const int Size = 256;
    public const int SliceCount = 120;
    public const double PixelMm = 1.4;
    public const double SliceMm = 2.5;

    private readonly short[]?[] _slices = new short[]?[SliceCount];
    private readonly (double X, double Y, double Dx, double Dy, int Start, int Length, double Radius)[] _vessels;

    public ScanVolume(int seed = 2027)
    {
        Findings =
        [
            new(1, "Solid nodule", "Right upper lobe", 38, 80, 106, 4.5, 35),
            new(2, "Part-solid nodule", "Left lower lobe", 79, 176, 152, 3.6, -160),
            new(3, "Ground-glass nodule", "Right middle lobe", 61, 94, 146, 3.2, -470),
        ];
        var rng = new Random(seed);
        _vessels = new (double, double, double, double, int, int, double)[90];
        for (int i = 0; i < _vessels.Length; i++)
        {
            bool right = i % 2 == 0;
            double cx = right ? 84 : 172;
            _vessels[i] = (cx + (rng.NextDouble() - 0.5) * 56, 126 + (rng.NextDouble() - 0.5) * 84, (rng.NextDouble() - 0.5) * 1.1,
                (rng.NextDouble() - 0.5) * 1.1, rng.Next(0, SliceCount - 20), rng.Next(18, 70), 1.1 + rng.NextDouble() * 1.7);
        }
    }

    public IReadOnlyList<Finding> Findings { get; }

    /// <summary>One slice of Hounsfield units, row-major, made on first use.</summary>
    public short[] Slice(int z)
    {
        z = Math.Clamp(z, 0, SliceCount - 1);
        return _slices[z] ??= Generate(z);
    }

    public Finding? FindingAt(int slice) => Findings.FirstOrDefault(f => f.Contains(slice));

    /// <summary>Maps Hounsfield units to gray through a window (width and level), into an opaque BGRA image.</summary>
    public static void Window(short[] hu, byte[] bgra, double width, double level)
    {
        double low = level - width / 2, k = 255.0 / Math.Max(1, width);
        for (int i = 0; i < hu.Length; i++)
        {
            byte v = (byte)Math.Clamp((int)((hu[i] - low) * k), 0, 255);
            int o = i * 4;
            bgra[o] = bgra[o + 1] = bgra[o + 2] = v;
            bgra[o + 3] = 255;
        }
    }

    private short[] Generate(int z)
    {
        var hu = new float[Size * Size];
        var lung = new bool[Size * Size];
        double t = z / (SliceCount - 1.0);
        double bodyA = 116 - 6 * t, bodyB = 84 + 5 * Math.Sin(Math.PI * t);
        double lungS = Math.Pow(Math.Sin(Math.PI * Math.Clamp((t - 0.02) / 0.93, 0, 1)), 0.55);
        // The liver rises under the right lung, so the right lung ends first.
        double rightS = lungS * (t > 0.72 ? Math.Max(0, 1 - (t - 0.72) / 0.2) : 1);
        double heartS = t is > 0.33 and < 0.88 ? Math.Pow(Math.Sin(Math.PI * (t - 0.33) / 0.55), 0.5) : 0;

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                double v = -1000;
                double body = Ellipse(x, y, 128, 134, bodyA, bodyB);
                if (body <= 1)
                {
                    v = body > 0.83 ? -95 : 42;
                    if (Ellipse(x, y, 84, 126, 38 * rightS, 56 * rightS) <= 1 || Ellipse(x, y, 172, 126, 38 * lungS, 56 * lungS) <= 1)
                    {
                        v = -860;
                        lung[i] = true;
                    }
                    if (heartS > 0 && Ellipse(x, y, 142, 148, 44 * heartS, 35 * heartS) <= 1)
                    {
                        v = 40;
                        lung[i] = false;
                    }
                }
                else if (y is >= 230 and <= 234 && x is > 36 and < 220) v = 160;
                hu[i] = (float)v;
            }
        }

        if (t is > 0.15 and < 0.45) Disc(hu, lung, 132, 124, 12, 170);
        if (t is > 0.1) Disc(hu, lung, 150, 178, 10, 170);
        if (t is > 0.25 and < 0.4) Disc(hu, lung, 122, 116, 11, 150);
        bool disc = z % 12 is 0 or 1;
        Disc(hu, lung, 128, 200, 17, 700);
        Disc(hu, lung, 128, 200, 15, disc ? 90 : 300);
        Disc(hu, lung, 128, 222, 6, 15);
        Disc(hu, lung, 128, 232, 5, 600);
        if (t is > 0.15 and < 0.85) Disc(hu, lung, 128, 56, 7, 450);
        for (int k = 0; k < 16; k++)
        {
            double angle = (k < 8 ? 25 + k * 18.5 : 205 + (k - 8) * 18.5) * Math.PI / 180;
            if (Math.Sin(2 * Math.PI * (z / 14.0 + k * 0.29)) < 0.25) continue;
            Disc(hu, lung, 128 + 0.9 * bodyA * Math.Cos(angle), 134 + 0.9 * bodyB * Math.Sin(angle), 4.5, 650);
        }
        foreach (var (vx, vy, dx, dy, start, length, radius) in _vessels)
        {
            if (z < start || z > start + length) continue;
            double along = (z - start) / (double)length;
            Disc(hu, lung, vx + dx * (z - start), vy + dy * (z - start), radius * (1 - 0.5 * along), 40, lungOnly: true);
        }
        foreach (var f in Findings)
        {
            double r = f.RadiusAt(z);
            if (r > 0.3) Disc(hu, lung, f.X, f.Y, r, f.Hu, lungOnly: true, soft: f.Hu < -300);
        }

        var result = new short[Size * Size];
        for (int i = 0; i < hu.Length; i++)
        {
            double noise = (Noise.Unit(i, z, 0xC7) + Noise.Unit(i, z, 0xC8) + Noise.Unit(i, z, 0xC9) - 1.5) * 24;
            result[i] = (short)Math.Clamp(Math.Round(hu[i] + noise), -1024, 3000);
        }
        return result;
    }

    private static double Ellipse(double x, double y, double cx, double cy, double a, double b)
    {
        if (a <= 0 || b <= 0) return double.MaxValue;
        double dx = (x - cx) / a, dy = (y - cy) / b;
        return dx * dx + dy * dy;
    }

    private static void Disc(float[] hu, bool[] lung, double cx, double cy, double r, double value, bool lungOnly = false, bool soft = false)
    {
        int x0 = Math.Max(0, (int)(cx - r - 1)), x1 = Math.Min(Size - 1, (int)(cx + r + 1));
        int y0 = Math.Max(0, (int)(cy - r - 1)), y1 = Math.Min(Size - 1, (int)(cy + r + 1));
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                int i = y * Size + x;
                if (lungOnly && !lung[i]) continue;
                double d = Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy));
                double cover = Math.Clamp(r + 0.5 - d, 0, 1);
                if (soft) cover *= 0.85;
                if (cover <= 0) continue;
                hu[i] = (float)(hu[i] + (value - hu[i]) * cover);
                if (!lungOnly) lung[i] = false;
            }
        }
    }
}

/// <summary>
/// Scrolling a CT stack with findings you can feel, so the reader's eyes never leave the image and the image needs no overlays:
/// <list type="bullet">
/// <item>a Step as each slice arrives, dropped while flicking faster than <see cref="FastSlicesPerSecond"/> so a fast scroll glides;</item>
/// <item>a Grow on entering a flagged slab (the guidance's waveform for intelligent system activity), while reading slowly;</item>
/// <item>a sharp Align on the finding's center slice, its largest cross-section, at any speed: a flick past three findings is
/// three crisp Aligns (a Grow a few slices before each would blur into it, and its cooldown would drop some but not others);</item>
/// <item>a Collide when pushing past either end of the stack, once per push.</item>
/// </list>
/// </summary>
public sealed class ScanNavigator
{
    public const double FastSlicesPerSecond = 20;

    /// <summary>A pause this long ends a gesture: the next scroll is judged on its own speed, not the last flick's.</summary>
    public const double GesturePauseMs = 250;

    private readonly HapticBus _bus;
    private readonly NearestDetent _slices = new(1, 0, 0.15);
    private readonly SpeedMeter _speed = new(0.4);
    private readonly EdgeLatch _end = new();
    private readonly PulsePicker _pick = new();
    private double _lastMoveMs = double.NegativeInfinity;

    public ScanNavigator(HapticBus bus, ScanVolume volume, double start = 0)
    {
        _bus = bus;
        Volume = volume;
        Position = Math.Clamp(start, 0, ScanVolume.SliceCount - 1);
        _slices.Reset(Position);
    }

    public ScanVolume Volume { get; }

    /// <summary>Continuous position in the stack; the slice shown is the nearest.</summary>
    public double Position { get; private set; }

    public int Slice => (int)Math.Clamp(Math.Round(Position), 0, ScanVolume.SliceCount - 1);

    /// <summary>False for the "eyes only" half of the challenge: no pulses at all.</summary>
    public bool Haptics { get; set; } = true;

    public double Speed => _speed.Speed;

    public int StepsFelt { get; private set; }

    public int StepsGlided { get; private set; }

    public Finding? CurrentFinding => Volume.FindingAt(Slice);

    public event Action<int>? SliceChanged;

    public void ScrollBy(double slices, double nowMs) => MoveTo(Position + slices, slices, nowMs);

    public void ScrollTo(double position, double nowMs) => MoveTo(position, position - Position, nowMs);

    /// <summary>Jumps without any haptics (a new challenge round, a thumbnail click).</summary>
    public void JumpTo(int slice)
    {
        int before = Slice;
        Position = Math.Clamp(slice, 0, ScanVolume.SliceCount - 1);
        _slices.Reset(Position);
        _speed.Reset();
        _end.Reset();
        if (Slice != before) SliceChanged?.Invoke(Slice);
    }

    private void MoveTo(double requested, double push, double nowMs)
    {
        if (double.IsNaN(requested)) return;
        double last = ScanVolume.SliceCount - 1;
        bool pushingEnd = (requested < 0 && push < 0) || (requested > last && push > 0);
        int before = Slice;
        Position = Math.Clamp(requested, 0, last);
        if (nowMs - _lastMoveMs > GesturePauseMs) _speed.Reset();
        _lastMoveMs = nowMs;
        double speed = _speed.Update(Position, nowMs);
        var arrived = _slices.Update(Position);
        bool hitEnd = _end.Update(pushingEnd, nowMs);
        if (Haptics)
        {
            if (hitEnd) _pick.Offer(Waveform.Collide, 0.8, PulseKind.Event);
            if (arrived.Any)
            {
                bool gliding = speed > FastSlicesPerSecond;
                foreach (long index in arrived.Indexes())
                {
                    int slice = (int)index;
                    foreach (var f in Volume.Findings)
                    {
                        if (slice == f.CenterSlice) _pick.Offer(Waveform.Align, 1.0, PulseKind.Event);
                        else if (!gliding && slice == (arrived.Direction > 0 ? f.FirstSlice : f.LastSlice)) _pick.Offer(Waveform.Grow, 0.7, PulseKind.Event);
                    }
                }
                if (!gliding)
                {
                    StepsFelt += arrived.Count;
                    _pick.Offer(Waveform.Step, Volume.FindingAt((int)arrived.Last) is null ? 0.3 : 0.45, PulseKind.Detent);
                }
                else StepsGlided += arrived.Count;
            }
            _pick.Commit(_bus, "scan.scroll");
        }
        if (Slice != before) SliceChanged?.Invoke(Slice);
    }
}

/// <summary>Window and level by drag, with an Align as it passes through a named preset (lung, mediastinum, bone).</summary>
public sealed class WindowLeveler(HapticBus bus)
{
    private WindowPreset? _snapped;

    public double Width { get; private set; } = WindowPreset.All[0].Width;

    public double Level { get; private set; } = WindowPreset.All[0].Level;

    public WindowPreset? Preset => WindowPreset.All.FirstOrDefault(p => Near(p, Width, Level));

    public void Apply(WindowPreset preset)
    {
        (Width, Level) = (preset.Width, preset.Level);
        _snapped = preset;
    }

    public void Adjust(double dWidth, double dLevel)
    {
        Width = Math.Clamp(Width + dWidth, 50, 4000);
        Level = Math.Clamp(Level + dLevel, -1000, 1500);
        var near = WindowPreset.All.FirstOrDefault(p => Near(p, Width, Level));
        if (near is not null && near != _snapped) bus.Pulse(Waveform.Align, 0.85, PulseKind.Event, "scan.window");
        _snapped = near;
    }

    private static bool Near(WindowPreset p, double width, double level) => Math.Abs(p.Width - width) <= 60 && Math.Abs(p.Level - level) <= 25;
}

/// <param name="Error">Slices between the one marked and the finding's center.</param>
public sealed record ChallengeRound(int Round, bool HapticsOn, int FindingId, int TargetSlice, int MarkedSlice, double Seconds)
{
    public int Error => Math.Abs(MarkedSlice - TargetSlice);
}

/// <summary>
/// "Overlays off": the findings' marks are hidden and the reader lands on each nodule's center slice, once feeling the flags
/// and once by eye alone. Rounds alternate findings; each starts at least 25 slices away.
/// </summary>
public sealed class ScanChallenge(ScanVolume volume, int seed = 5)
{
    private readonly Random _random = new(seed);
    private int _next;

    public List<ChallengeRound> Rounds { get; } = [];

    public Finding? Target { get; private set; }

    public bool HapticsOn { get; private set; }

    public bool Running => Target is not null;

    public double StartedMs { get; private set; }

    /// <summary>Starts a round: returns the finding to find and the slice to start from.</summary>
    public (Finding Target, int StartSlice) Start(bool hapticsOn, double nowMs)
    {
        var target = volume.Findings[_next++ % volume.Findings.Count];
        int start;
        do start = _random.Next(0, ScanVolume.SliceCount);
        while (Math.Abs(start - target.CenterSlice) < 25);
        (Target, HapticsOn, StartedMs) = (target, hapticsOn, nowMs);
        return (target, start);
    }

    public ChallengeRound Mark(int slice, double nowMs)
    {
        var target = Target ?? throw new InvalidOperationException("No round is running.");
        var round = new ChallengeRound(Rounds.Count + 1, HapticsOn, target.Id, target.CenterSlice, slice, (nowMs - StartedMs) / 1000);
        Rounds.Add(round);
        Target = null;
        return round;
    }

    public void Cancel() => Target = null;

    public (int Count, double MeanError, double ExactRate, double MeanSeconds) Summary(bool hapticsOn)
    {
        var rounds = Rounds.Where(r => r.HapticsOn == hapticsOn).ToList();
        if (rounds.Count == 0) return (0, 0, 0, 0);
        return (rounds.Count, rounds.Average(r => r.Error), rounds.Count(r => r.Error == 0) / (double)rounds.Count, rounds.Average(r => r.Seconds));
    }
}
