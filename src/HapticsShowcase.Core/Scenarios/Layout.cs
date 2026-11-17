using HapticsShowcase.Haptics;

namespace HapticsShowcase.Scenarios;

public readonly record struct Vec(double X, double Y)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);

    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);

    public static Vec operator *(Vec a, double k) => new(a.X * k, a.Y * k);

    public double Length => Math.Sqrt(X * X + Y * Y);

    public double Dot(Vec other) => X * other.X + Y * other.Y;
}

/// <summary>An oriented rectangle: center, half sizes along its own axes, and rotation in degrees.</summary>
public readonly record struct Obb(Vec Center, double HalfWidth, double HalfDepth, double AngleDeg)
{
    public Vec AxisX => new(Math.Cos(AngleDeg * Math.PI / 180), Math.Sin(AngleDeg * Math.PI / 180));

    public Vec AxisY => new(-Math.Sin(AngleDeg * Math.PI / 180), Math.Cos(AngleDeg * Math.PI / 180));

    public static Obb FromRect(double x, double y, double width, double height) => new(new(x + width / 2, y + height / 2), width / 2, height / 2, 0);

    public Obb Inflate(double by) => this with { HalfWidth = HalfWidth + by, HalfDepth = HalfDepth + by };

    public Vec[] Corners()
    {
        Vec ax = AxisX * HalfWidth, ay = AxisY * HalfDepth;
        return [Center - ax - ay, Center + ax - ay, Center + ax + ay, Center - ax + ay];
    }

    public (double MinX, double MinY, double MaxX, double MaxY) Bounds()
    {
        Vec ax = AxisX, ay = AxisY;
        double ex = HalfWidth * Math.Abs(ax.X) + HalfDepth * Math.Abs(ay.X), ey = HalfWidth * Math.Abs(ax.Y) + HalfDepth * Math.Abs(ay.Y);
        return (Center.X - ex, Center.Y - ey, Center.X + ex, Center.Y + ey);
    }

    /// <summary>Separating-axis test. Rectangles that only touch do not overlap.</summary>
    public static bool Overlap(in Obb a, in Obb b, double margin = 1e-6)
    {
        Span<Vec> axes = [a.AxisX, a.AxisY, b.AxisX, b.AxisY];
        foreach (var axis in axes)
        {
            double ra = a.HalfWidth * Math.Abs(a.AxisX.Dot(axis)) + a.HalfDepth * Math.Abs(a.AxisY.Dot(axis));
            double rb = b.HalfWidth * Math.Abs(b.AxisX.Dot(axis)) + b.HalfDepth * Math.Abs(b.AxisY.Dot(axis));
            if (Math.Abs((b.Center - a.Center).Dot(axis)) >= ra + rb - margin) return false;
        }
        return true;
    }

    public bool Within(double minX, double minY, double maxX, double maxY, double margin = 1e-6)
    {
        var (x0, y0, x1, y1) = Bounds();
        return x0 >= minX - margin && y0 >= minY - margin && x1 <= maxX + margin && y1 <= maxY + margin;
    }
}

public sealed record MachineSpec(string Kind, double Width, double Depth, double Clearance, string Color);

public sealed class Machine(string id, string name, MachineSpec spec, Vec center, double angle, bool movable)
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    public MachineSpec Spec { get; } = spec;

    public Vec Center { get; internal set; } = center;

    public double Angle { get; internal set; } = angle;

    public bool Movable { get; } = movable;

    public Obb Footprint => new(Center, Spec.Width / 2, Spec.Depth / 2, Angle);

    public Obb ClearanceZone => Footprint.Inflate(Spec.Clearance);
}

public sealed record Zone(string Name, double X, double Y, double Width, double Height)
{
    public Obb Box => Obb.FromRect(X, Y, Width, Height);

    public bool Contains(Vec p) => p.X >= X && p.X <= X + Width && p.Y >= Y && p.Y <= Y + Height;
}

/// <summary>A smart guide: the line x = <see cref="Value"/> when <see cref="Vertical"/>, otherwise y = <see cref="Value"/>.</summary>
public sealed record Guide(string Id, bool Vertical, double Value);

/// <summary>How a drop ended: placed, sprung back, or put straight back down without moving (a click to select it).</summary>
public enum DropOutcome { Placed, Reverted, Unchanged }

/// <summary>
/// Precision layout on a factory floor (40 × 24 m): drag machines into place by feel.
/// <list type="bullet">
/// <item>Grow when a machine is picked up;</item>
/// <item>Align only when a new smart guide engages, never while moving faster than <see cref="GuideFastSpeed"/> and at most one
/// per <see cref="GuideDebounceMs"/> (the design guidance: fire on a new guide, with intent detection);</item>
/// <item>Collide on contact with a wall, column or machine (the machine slides along it), once per contact; a soft Collide as
/// a service clearance is breached: its own, or another machine's;</item>
/// <item>Hover entering a bay (a drop zone); Step every 15° of rotation and Align on the cardinal angles;</item>
/// <item>Success when it's dropped somewhere valid, or Error and it springs back. A click that never moved it is neither.</item>
/// </list>
/// </summary>
public sealed class LayoutModel
{
    public const double HallWidth = 40;
    public const double HallDepth = 24;
    public const double ColumnSize = 0.6;
    public const double GuideTolerance = 0.25;
    public const double GuideFastSpeed = 8;
    public const double GuideDebounceMs = 50;
    public const double RotationDetent = 15;

    /// <summary>A bay's Hover waits this long after another pulse, so it is felt on its own rather than lost to a snap.</summary>
    public const double BayQuietMs = 40;

    private readonly HapticBus _bus;
    private readonly List<Machine> _machines = [];
    private readonly PulsePicker _pick = new();
    private readonly EdgeLatch _contact = new();
    private readonly EdgeLatch _clearance = new();
    private readonly NearestDetent _rotation = new(RotationDetent, 0, 0.12);
    private readonly Dictionary<string, (Vec Center, double Angle)> _initial = [];
    private HashSet<string> _engaged = [];
    private Vec _grab, _startCenter, _lastPointer;
    private double _startAngle, _rawAngle, _lastMs, _speed;
    private bool _moved;
    private long _detent;
    private double _lastAlignMs = double.NegativeInfinity;
    private double _lastPulseMs = double.NegativeInfinity;
    private Zone? _bay, _bayToFeel;

    public LayoutModel(HapticBus bus)
    {
        _bus = bus;
        var columns = new List<Zone>();
        foreach (int x in new[] { 8, 16, 24, 32 })
            foreach (int y in new[] { 8, 16 })
                columns.Add(new($"Column {(char)('A' + y / 8 - 1)}{x / 8}", x - ColumnSize / 2, y - ColumnSize / 2, ColumnSize, ColumnSize));
        Columns = columns;
        Aisles = [new("main aisle", 0, 11, HallWidth, 2), new("cross aisle", 19, 0, 2, HallDepth)];
        Bays = [new("Cell A", 1, 1, 17, 9.5), new("Cell B", 22, 1, 17, 9.5), new("Assembly", 12.5, 14, 6, 9), new("QA bay", 31.5, 14, 7.5, 9)];
        _machines.Add(new("press", "Press line", new("Press line", 10, 3, 0, "#5B6770"), new(7, 19.5), 0, false));
        _machines.Add(new("paint", "Paint booth", new("Paint booth", 6, 4, 0, "#5B6770"), new(26, 19.5), 0, false));
        // Machine colors stay clear of the waveform palette, so a machine is never mistaken for a guide or a pulse.
        _machines.Add(new("cnc", "CNC mill", new("CNC mill", 3, 2, 1.0, "#2F6FDB"), new(5, 4.5), 0, true));
        _machines.Add(new("robot", "Robot cell", new("Robot cell", 4, 4, 1.5, "#D97706"), new(12, 4), 0, true));
        _machines.Add(new("conveyor", "Conveyor", new("Conveyor", 8, 1.2, 0.5, "#15803D"), new(28, 5), 0, true));
        _machines.Add(new("inspection", "Inspection", new("Inspection station", 2.5, 2.5, 0.8, "#0F8B8D"), new(35.5, 18.5), 0, true));
        foreach (var m in _machines) _initial[m.Id] = (m.Center, m.Angle);
    }

    public IReadOnlyList<Zone> Columns { get; }

    /// <summary>Keep-clear aisles: machines may cross them while dragging but can't be left on them.</summary>
    public IReadOnlyList<Zone> Aisles { get; }

    public IReadOnlyList<Zone> Bays { get; }

    public IReadOnlyList<Machine> Machines => _machines;

    public Machine? Dragging { get; private set; }

    /// <summary>The machine rotation applies to: the one being dragged, else the last one moved.</summary>
    public Machine? Selected { get; private set; }

    public IReadOnlyList<Guide> ActiveGuides { get; private set; } = [];

    public bool InContact => _contact.Active;

    public bool InClearance => _clearance.Active;

    public Zone? CurrentBay => _bay;

    public string? Message { get; private set; }

    public Machine Get(string id) => _machines.First(m => m.Id == id);

    /// <summary>The movable machine under a point, if any (topmost first).</summary>
    public Machine? HitTest(Vec p)
    {
        for (int i = _machines.Count - 1; i >= 0; i--)
        {
            var m = _machines[i];
            if (!m.Movable) continue;
            var f = m.Footprint;
            Vec d = p - f.Center;
            if (Math.Abs(d.Dot(f.AxisX)) <= f.HalfWidth && Math.Abs(d.Dot(f.AxisY)) <= f.HalfDepth) return m;
        }
        return null;
    }

    /// <summary>Makes a machine the target of <see cref="Rotate"/> without picking it up.</summary>
    public bool Select(string id)
    {
        if (Dragging is not null) return false;
        var m = _machines.FirstOrDefault(x => x.Id == id && x.Movable);
        if (m is null) return false;
        Selected = m;
        ResetRotation(m.Angle);
        return true;
    }

    /// <summary>Puts every machine back where the floor plan started.</summary>
    public void Reset()
    {
        Dragging = null;
        Selected = null;
        ActiveGuides = [];
        _engaged = [];
        _bay = _bayToFeel = null;
        Message = null;
        foreach (var m in _machines) (m.Center, m.Angle) = _initial[m.Id];
    }

    public bool BeginDrag(string id, Vec pointer, double nowMs)
    {
        var m = _machines.FirstOrDefault(x => x.Id == id && x.Movable);
        if (m is null) return false;
        Dragging = Selected = m;
        _machines.Remove(m);
        _machines.Add(m);
        (_grab, _startCenter, _startAngle) = (pointer - m.Center, m.Center, m.Angle);
        (_lastPointer, _lastMs, _speed) = (pointer, nowMs, 0);
        _moved = false;
        ResetRotation(m.Angle);
        _contact.Reset();
        _clearance.Reset();
        _clearance.Update(ClearanceProblem(m) is not null, nowMs);
        _engaged = [];
        ActiveGuides = [];
        _bay = Bays.FirstOrDefault(b => b.Contains(m.Center));
        _bayToFeel = null;
        Message = null;
        _bus.Pulse(Waveform.Grow, 0.6, PulseKind.Event, "layout.pickup");
        _lastPulseMs = nowMs;
        return true;
    }

    public void DragTo(Vec pointer, double nowMs)
    {
        if (Dragging is not { } m) return;
        double seconds = Math.Max(1, nowMs - _lastMs) / 1000;
        _speed += 0.4 * ((pointer - _lastPointer).Length / seconds - _speed);
        (_lastPointer, _lastMs) = (pointer, nowMs);

        var target = Snap(m, pointer - _grab);
        var (center, blocked) = SlideTo(m, target);
        _moved |= center != m.Center;
        m.Center = center;

        var guides = Engaged(m);
        bool newGuide = guides.Any(g => !_engaged.Contains(g.Key));
        _engaged = [.. guides.Select(g => g.Key)];
        ActiveGuides = guides.Select(g => g.Guide).ToList();

        if (_contact.Update(blocked, nowMs)) _pick.Offer(Waveform.Collide, 1.0, PulseKind.Event);
        if (_clearance.Update(ClearanceProblem(m) is not null, nowMs)) _pick.Offer(Waveform.Collide, 0.45, PulseKind.Event);
        var bay = Bays.FirstOrDefault(b => b.Contains(m.Center));
        // Bay edges sit on aisle edges and grid lines, so entering one usually coincides with a snap's Align. The bay's Hover
        // waits for a quiet moment instead of losing to it; leaving the bay before then cancels it.
        if (bay != _bay) _bayToFeel = bay;
        _bay = bay;
        if (newGuide && _speed <= GuideFastSpeed && nowMs - _lastAlignMs >= GuideDebounceMs)
        {
            _lastAlignMs = nowMs;
            _pick.Offer(Waveform.Align, 0.9, PulseKind.Event);
        }
        if (_bayToFeel is not null && !_pick.HasPulse && nowMs - _lastPulseMs >= BayQuietMs)
        {
            _pick.Offer(Waveform.Hover, 0.7, PulseKind.Event);
            _bayToFeel = null;
        }
        if (_pick.Commit(_bus, "layout.drag") is { Sent: true }) _lastPulseMs = nowMs;
    }

    /// <summary>
    /// Turns the selected machine in 15° detents: a Step per detent, an Align on the cardinal angles. It won't turn into
    /// anything (Collide); a parked machine also won't turn into an aisle or a service clearance.
    /// </summary>
    /// <returns>False when the turn was refused (<see cref="Message"/> says why), otherwise true, even if no detent was reached.</returns>
    public bool Rotate(double degrees, double nowMs)
    {
        if ((Dragging ?? Selected) is not { } m || degrees == 0 || double.IsNaN(degrees)) return true;
        double before = _rawAngle;
        _rawAngle += degrees;
        var arrived = _rotation.Update(_rawAngle);
        if (!arrived.Any) return true;
        double old = m.Angle;
        m.Angle = HapticMath.Mod(arrived.Last * RotationDetent, 360);
        string? problem = Dragging is not null
            ? Valid(m, m.Center) ? null : $"{m.Name} can't turn there: it would hit something."
            : Problem(m);
        if (problem is not null)
        {
            m.Angle = old;
            _rawAngle = before;
            _rotation.Reset(_rawAngle);
            Message = problem;
            _bus.Pulse(Waveform.Collide, 1.0, PulseKind.Event, "layout.rotate");
            return false;
        }
        _detent = arrived.Last;
        if (Dragging is not null) _moved = true;
        Message = null;
        bool cardinal = HapticMath.Mod(_detent * (long)RotationDetent, 90L) == 0;
        _bus.Pulse(cardinal ? Waveform.Align : Waveform.Step, cardinal ? 0.9 : 0.5, cardinal ? PulseKind.Event : PulseKind.Detent, "layout.rotate");
        return true;
    }

    /// <summary>Rotation detent index the machine shows (angle / 15°, unwrapped).</summary>
    public long RotationIndex => _detent;

    private void ResetRotation(double angle)
    {
        _detent = (long)Math.Round(angle / RotationDetent);
        _rawAngle = _detent * RotationDetent;
        _rotation.Reset(_rawAngle);
    }

    public DropOutcome Drop(double nowMs)
    {
        if (Dragging is not { } m) return DropOutcome.Unchanged;
        Dragging = null;
        ActiveGuides = [];
        _engaged = [];
        _bayToFeel = null;
        // Picked up and put straight back down (a click to select it): nothing was placed, so there's nothing to confirm.
        if (!_moved)
        {
            Message = null;
            return DropOutcome.Unchanged;
        }
        var problem = Problem(m);
        if (problem is null)
        {
            Message = $"{m.Name} placed{(_bay is null ? "" : " in " + _bay.Name)}.";
            _bus.Pulse(Waveform.Success, 1.0, PulseKind.Event, "layout.drop");
            return DropOutcome.Placed;
        }
        m.Center = _startCenter;
        m.Angle = _startAngle;
        ResetRotation(_startAngle);
        Message = problem + " Moved back.";
        _bus.Pulse(Waveform.Error, 1.0, PulseKind.Event, "layout.drop");
        return DropOutcome.Reverted;
    }

    /// <summary>Abandons a drag (the pointer was canceled, Esc, or the page closed): the machine goes back, and nothing is felt.</summary>
    public bool Cancel()
    {
        if (Dragging is not { } m) return false;
        Dragging = null;
        ActiveGuides = [];
        _engaged = [];
        _bay = _bayToFeel = null;
        _contact.Reset();
        _clearance.Reset();
        m.Center = _startCenter;
        m.Angle = _startAngle;
        ResetRotation(_startAngle);
        Message = null;
        return true;
    }

    /// <summary>Why a machine can't stay where it is, or null when it can.</summary>
    public string? Problem(Machine m)
    {
        if (!m.Footprint.Within(0, 0, HallWidth, HallDepth)) return $"{m.Name} is outside the hall.";
        if (Obstacle(m, m.Footprint) is { } hit) return $"{m.Name} overlaps {hit}.";
        if (Aisles.FirstOrDefault(a => Obb.Overlap(m.Footprint, a.Box)) is { } aisle) return $"{m.Name} blocks the {aisle.Name}.";
        return ClearanceProblem(m);
    }

    public string? ClearanceProblem(Machine m)
    {
        if (m.Spec.Clearance > 0)
        {
            var zone = m.ClearanceZone;
            if (!zone.Within(0, 0, HallWidth, HallDepth)) return $"{m.Name} needs {m.Spec.Clearance:0.#} m of service clearance from the wall.";
            if (Obstacle(m, zone) is { } hit) return $"{m.Name}'s {m.Spec.Clearance:0.#} m service clearance runs into {hit}.";
        }
        // Clearance works both ways: a machine can't stand in another machine's service clearance either.
        foreach (var other in _machines)
            if (other != m && other.Spec.Clearance > 0 && Obb.Overlap(m.Footprint, other.ClearanceZone))
                return $"{m.Name} stands in the {Noun(other.Name)}'s {other.Spec.Clearance:0.#} m service clearance.";
        return null;
    }

    private string? Obstacle(Machine m, Obb box)
    {
        foreach (var c in Columns)
            if (Obb.Overlap(box, c.Box)) return Noun(c.Name);
        foreach (var other in _machines)
            if (other != m && Obb.Overlap(box, other.Footprint)) return "the " + Noun(other.Name);
        return null;
    }

    /// <summary>A name mid-sentence: "the robot cell" and "column A1", but "the CNC mill".</summary>
    public static string Noun(string name) =>
        name.Length > 1 && char.IsUpper(name[0]) && !char.IsUpper(name[1]) ? char.ToLowerInvariant(name[0]) + name[1..] : name;

    private bool Valid(Machine m, Vec center)
    {
        var f = new Obb(center, m.Spec.Width / 2, m.Spec.Depth / 2, m.Angle);
        if (!f.Within(0, 0, HallWidth, HallDepth)) return false;
        foreach (var c in Columns)
            if (Obb.Overlap(f, c.Box)) return false;
        foreach (var other in _machines)
            if (other != m && Obb.Overlap(f, other.Footprint)) return false;
        return true;
    }

    /// <summary>Moves toward <paramref name="target"/>, sliding along whatever blocks it. Blocked is true when it couldn't get there.</summary>
    private (Vec Center, bool Blocked) SlideTo(Machine m, Vec target)
    {
        Vec from = m.Center;
        if (Valid(m, target) || !Valid(m, from)) return (target, false);
        Vec p = from;
        p = Advance(m, p, new Vec(target.X - p.X, 0));
        p = Advance(m, p, new Vec(0, target.Y - p.Y));
        return (p, true);
    }

    /// <summary>As far along <paramref name="delta"/> as fits, found by bisection so the machine ends up flush.</summary>
    private Vec Advance(Machine m, Vec from, Vec delta)
    {
        if (delta.Length < 1e-9) return from;
        if (Valid(m, from + delta)) return from + delta;
        double lo = 0, hi = 1;
        for (int i = 0; i < 14; i++)
        {
            double mid = (lo + hi) / 2;
            if (Valid(m, from + delta * mid)) lo = mid;
            else hi = mid;
        }
        return from + delta * lo;
    }

    private IEnumerable<Guide> Guides(Machine moving)
    {
        foreach (var other in _machines)
        {
            if (other == moving) continue;
            var (x0, y0, x1, y1) = other.Footprint.Bounds();
            yield return new($"{other.Id}.left", true, x0);
            yield return new($"{other.Id}.center-x", true, other.Center.X);
            yield return new($"{other.Id}.right", true, x1);
            yield return new($"{other.Id}.top", false, y0);
            yield return new($"{other.Id}.center-y", false, other.Center.Y);
            yield return new($"{other.Id}.bottom", false, y1);
        }
        foreach (int x in new[] { 8, 16, 24, 32 }) yield return new($"grid.x{x}", true, x);
        foreach (int y in new[] { 8, 16 }) yield return new($"grid.y{y}", false, y);
        foreach (var a in Aisles)
        {
            bool vertical = a.Height > a.Width;
            yield return new($"{a.Name}.near", vertical, vertical ? a.X : a.Y);
            yield return new($"{a.Name}.far", vertical, vertical ? a.X + a.Width : a.Y + a.Height);
        }
    }

    private static (double Edge, string Name)[] Edges(Obb f, bool vertical)
    {
        var (x0, y0, x1, y1) = f.Bounds();
        return vertical ? [(x0, "left"), (f.Center.X, "center"), (x1, "right")] : [(y0, "top"), (f.Center.Y, "center"), (y1, "bottom")];
    }

    /// <summary>Pulls the target onto the nearest guide within tolerance, separately in x and y.</summary>
    private Vec Snap(Machine m, Vec target)
    {
        var f = new Obb(target, m.Spec.Width / 2, m.Spec.Depth / 2, m.Angle);
        var guides = Guides(m).ToList();
        double dx = Nearest(guides, Edges(f, true), true), dy = Nearest(guides, Edges(f, false), false);
        return new Vec(target.X + dx, target.Y + dy);
    }

    private static double Nearest(List<Guide> guides, (double Edge, string Name)[] edges, bool vertical)
    {
        double best = 0, bestDistance = GuideTolerance;
        foreach (var g in guides)
        {
            if (g.Vertical != vertical) continue;
            foreach (var (edge, _) in edges)
            {
                double d = g.Value - edge;
                if (Math.Abs(d) <= bestDistance)
                {
                    bestDistance = Math.Abs(d);
                    best = d;
                }
            }
        }
        return best;
    }

    private List<(string Key, Guide Guide)> Engaged(Machine m)
    {
        var f = m.Footprint;
        var engaged = new List<(string, Guide)>();
        foreach (var g in Guides(m))
            foreach (var (edge, name) in Edges(f, g.Vertical))
                if (Math.Abs(g.Value - edge) < 1e-4) engaged.Add(($"{g.Id}|{name}", g));
        return engaged;
    }
}
