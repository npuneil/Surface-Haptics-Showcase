using HapticsShowcase.Haptics;

namespace HapticsShowcase.Scenarios;

public enum FabricKind { Corduroy, Denim, CableKnit, Leather, Velvet, Silk }

/// <param name="Recipe">How the fabric is made to feel, in the design guidance's terms.</param>
public sealed record FabricInfo(FabricKind Kind, string Name, string Product, decimal Price, string Feel, string Recipe, string Color);

public static class Fabrics
{
    public static readonly IReadOnlyList<FabricInfo> All =
    [
        new(FabricKind.Corduroy, "Corduroy", "Wide-wale corduroy trucker jacket", 128m, "Ribbed one way, smooth the other",
            "A crisp Click on every wale (12 DIP apart) moving across them; nothing moving along them", "#B5823F"),
        new(FabricKind.Denim, "Denim", "Raw selvedge denim jeans", 165m, "Fine diagonal twill with the odd slub",
            "A light Hover on every twill line (7 DIP apart, at 63°), firmer on slub yarns; quiet tracing along the twill", "#1F3A68"),
        new(FabricKind.CableKnit, "Cable knit", "Chunky cable-knit sweater", 98m, "Raised cables between soft purl channels",
            "A soft Collide on each cable twist and at each cable's edges; a faint Hover over the purl rows between", "#E8DFC9"),
        new(FabricKind.Leather, "Pebbled leather", "Pebbled leather tote", 245m, "Irregular pebbles with fine creases",
            "A Hover on every crease between pebbles: an irregular grain from 16 DIP Voronoi cells", "#7A3E1D"),
        new(FabricKind.Velvet, "Velvet", "Emerald velvet blazer", 210m, "Silky with the nap, plush against it",
            "Nothing stroking down with the nap; a dense Hover grain stroking up against it. The pile shows where you brushed", "#0E5C46"),
        new(FabricKind.Silk, "Silk charmeuse", "Silk charmeuse scarf", 89m, "Almost frictionless",
            "A whisper: the faintest Hover every 140 DIP, so silk feels like almost nothing next to the others", "#E6D3B3"),
    ];

    public static FabricInfo Info(FabricKind kind) => All.First(f => f.Kind == kind);
}

/// <summary>
/// Feel the Fabric: texture you can feel before you buy. Moving over the swatch (a finger on the touchpad moving the pointer, or
/// a finger or pen on the screen) crosses the fabric's raised features, and each crossing is a pulse. Motion is checked in steps
/// of at most 4 DIP so a fast stroke never skips a rib, and only the strongest pulse of each input event is sent. The swatch is
/// drawn from the same geometry (<see cref="FabricRenderer"/>), so what you feel lines up with what you see.
/// </summary>
public sealed class FabricModel(HapticBus bus)
{
    public const double StepDip = 4;
    public const double CordWale = 12;
    public const double TwillSpacing = 7;
    public const double TwillDegrees = 63;
    public const double CableColumn = 48;
    public const double CableStart = 6;
    public const double CableWidth = 32;
    public const double CableTwist = 26;
    public const double PurlRow = 9;
    public const double PebbleCell = 16;
    public const double SilkBand = 140;
    public const double VelvetGrain = 3;

    private static readonly double TwillSin = Math.Sin(TwillDegrees * Math.PI / 180), TwillCos = Math.Cos(TwillDegrees * Math.PI / 180);

    private readonly PulsePicker _pick = new();
    private readonly TextureEmitter _velvet = new(VelvetGrain, 0xFAB1C) { Jitter = 0.3 };
    private FabricKind _fabric = FabricKind.Corduroy;
    private bool _touching;
    private double _x, _y, _lastMs;

    public FabricKind Fabric
    {
        get => _fabric;
        set
        {
            _fabric = value;
            Lift();
        }
    }

    /// <summary>Features crossed so far: each a candidate pulse, before the bus's timing rules.</summary>
    public int Crossings { get; private set; }

    /// <summary>Smoothed pointer speed, DIP a second.</summary>
    public double Speed { get; private set; }

    public void Move(double x, double y, double nowMs)
    {
        if (double.IsNaN(x) || double.IsNaN(y)) return;
        if (!_touching)
        {
            _touching = true;
            (_x, _y, _lastMs) = (x, y, nowMs);
            Speed = 0;
            _velvet.Reset();
            return;
        }
        double dx = x - _x, dy = y - _y, distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance < 1e-6) return;
        double seconds = Math.Max(0.001, (nowMs - _lastMs) / 1000);
        _lastMs = nowMs;
        Speed += 0.35 * (distance / seconds - Speed);
        double boost = 0.8 + 0.2 * Math.Clamp(Speed / 600, 0, 1);

        if (_fabric == FabricKind.Velvet)
        {
            // The pile lies toward +y, so stroking up (−y) pushes against it.
            if (_velvet.Feed(Math.Max(0, -dy), seconds))
            {
                Crossings++;
                _pick.Offer(Waveform.Hover, 0.4 * boost, PulseKind.Texture);
            }
        }
        else
        {
            int steps = Math.Max(1, (int)Math.Ceiling(distance / StepDip));
            var before = Probe(_fabric, _x, _y);
            for (int i = 1; i <= steps; i++)
            {
                double t = i / (double)steps;
                var after = Probe(_fabric, _x + dx * t, _y + dy * t);
                if (Felt(_fabric, before, after) is { } pulse)
                {
                    Crossings++;
                    _pick.Offer(pulse.Waveform, Math.Min(1, pulse.Intensity * boost), pulse.Kind);
                }
                before = after;
            }
        }
        (_x, _y) = (x, y);
        _pick.Commit(bus, "fabric." + _fabric.ToString().ToLowerInvariant());
    }

    /// <summary>The finger left the swatch: the next move starts a new stroke.</summary>
    public void Lift() => _touching = false;

    public void AddToBag() => bus.Pulse(Waveform.Success, 1.0, PulseKind.Event, "fabric.bag");

    /// <summary>The raised features a point sits between. A change from one point to the next is a crossing.</summary>
    public readonly record struct Features(long A, long B, bool InCable);

    public static Features Probe(FabricKind fabric, double x, double y)
    {
        switch (fabric)
        {
            case FabricKind.Corduroy:
                return new((long)Math.Floor(x / CordWale), 0, false);
            case FabricKind.Denim:
                return new((long)Math.Floor(TwillU(x, y) / TwillSpacing), 0, false);
            case FabricKind.CableKnit:
            {
                var (column, inCable) = CableAt(x);
                long row = inCable ? (long)Math.Floor((y + CableOffset(column)) / CableTwist) : (long)Math.Floor(y / PurlRow);
                return new(column * 2 + (inCable ? 0 : 1), row, inCable);
            }
            case FabricKind.Leather:
                return new(Pebbles.Nearest(x, y).Cell, 0, false);
            case FabricKind.Silk:
                return new((long)Math.Floor((x + y) / SilkBand), 0, false);
            default:
                return default;
        }
    }

    /// <summary>The pulse for moving from one point's features to the next's (velvet is felt by direction, not here).</summary>
    public static (Waveform Waveform, double Intensity, PulseKind Kind)? Felt(FabricKind fabric, Features before, Features after)
    {
        if (before == after) return null;
        return fabric switch
        {
            FabricKind.Corduroy => (Waveform.Click, 0.75, PulseKind.Detent),
            FabricKind.Denim => (Waveform.Hover, IsSlub(Math.Max(before.A, after.A)) ? 0.8 : 0.45, PulseKind.Texture),
            FabricKind.CableKnit when before.A != after.A => (Waveform.Collide, 0.5, PulseKind.Detent),
            FabricKind.CableKnit => after.InCable ? (Waveform.Collide, 0.55, PulseKind.Detent) : (Waveform.Hover, 0.3, PulseKind.Texture),
            FabricKind.Leather => (Waveform.Hover, 0.5, PulseKind.Texture),
            FabricKind.Silk => (Waveform.Hover, 0.15, PulseKind.Texture),
            _ => null,
        };
    }

    /// <summary>Distance across denim's twill lines (lines sit at whole multiples of <see cref="TwillSpacing"/>).</summary>
    public static double TwillU(double x, double y) => x * TwillSin + y * TwillCos;

    /// <summary>Denim's slub yarns: about one twill line in seven is thicker.</summary>
    public static bool IsSlub(long line) => Noise.Hash((int)line, 7, 0x51AB) % 7 == 0;

    /// <summary>
    /// Which cable column a point is in and whether it's on the cable or in the purl channel after it. Columns start at
    /// <see cref="CableStart"/>, so each purl channel is one unbroken strip.
    /// </summary>
    public static (long Column, bool InCable) CableAt(double x)
    {
        double r = x - CableStart;
        long column = (long)Math.Floor(r / CableColumn);
        return (column, r - column * CableColumn < CableWidth);
    }

    /// <summary>Neighboring cables twist half a twist apart, like a real braid.</summary>
    public static double CableOffset(long column) => HapticMath.Mod(column, 2) == 1 ? CableTwist / 2 : 0;
}

/// <summary>Leather's pebbles: one jittered seed per 16 DIP cell, and every point belongs to its nearest seed.</summary>
public static class Pebbles
{
    public static (long Cell, double Nearest, double Second) Nearest(double x, double y)
    {
        const double cell = FabricModel.PebbleCell;
        int gx = (int)Math.Floor(x / cell), gy = (int)Math.Floor(y / cell);
        double d1 = double.MaxValue, d2 = double.MaxValue;
        long best = 0;
        for (int j = -1; j <= 1; j++)
        {
            for (int i = -1; i <= 1; i++)
            {
                int cx = gx + i, cy = gy + j;
                double sx = (cx + 0.15 + 0.7 * Noise.Unit(cx, cy, 0x1EA7)) * cell;
                double sy = (cy + 0.15 + 0.7 * Noise.Unit(cx, cy, 0x2EA7)) * cell;
                double d = Math.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy));
                if (d < d1)
                {
                    d2 = d1;
                    d1 = d;
                    best = ((long)cx << 32) ^ (uint)cy;
                }
                else if (d < d2) d2 = d;
            }
        }
        return (best, d1, d2);
    }
}

/// <summary>Deterministic hash noise, so swatches, scans and markets look the same on every run.</summary>
public static class Noise
{
    public static uint Hash(int x, int y, uint seed)
    {
        unchecked
        {
            uint h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ seed * 0xCB1AB31Fu;
            h ^= h >> 13;
            h *= 0x5BD1E995u;
            h ^= h >> 15;
            h *= 0x27D4EB2Du;
            h ^= h >> 16;
            return h;
        }
    }

    /// <summary>Uniform in [0, 1) for a lattice point.</summary>
    public static double Unit(int x, int y, uint seed) => (Hash(x, y, seed) >> 8) / 16777216.0;

    /// <summary>Smooth value noise in [0, 1): lattice values blended with a smoothstep.</summary>
    public static double Smooth(double x, double y, uint seed)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double a = Unit(x0, y0, seed), b = Unit(x0 + 1, y0, seed), c = Unit(x0, y0 + 1, seed), d = Unit(x0 + 1, y0 + 1, seed);
        return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
    }
}
