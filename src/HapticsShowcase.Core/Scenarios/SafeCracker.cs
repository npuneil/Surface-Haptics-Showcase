using HapticsShowcase.Haptics;

namespace HapticsShowcase.Scenarios;

public enum SafeMode
{
    /// <summary>The combination, the direction and the wheels are all shown.</summary>
    Tutorial,
    /// <summary>Directions and progress are shown; the numbers must be felt.</summary>
    Guided,
    /// <summary>Eyes-free: no numbers on the dial, no hints. Feel (or listen) for the tumblers.</summary>
    Expert,
}

public enum SafeEvent { Detent, Tumbler, WheelSet, Opened, Jammed }

/// <summary>
/// Safe Cracker: a 0-99 combination dial you open by feel. Every number is a Step detent (firmer every 5 and 10), felt as the
/// dial arrives on it, so an arrow key or a wheel notch clicks once a number. Arriving on the next number of the combination
/// in the right direction drops a tumbler into its gate: a sharp Align. Reverse there (or rest
/// there) to set the wheel with a Grow, and on the third number pull the handle: Success opens the door, Error resets the
/// wheels. Directions alternate right, left, right; right (clockwise) counts up.
/// </summary>
public sealed class SafeModel
{
    public const int Numbers = 100;

    /// <summary>Numbers of travel back that confirm a reversal (a tremor is not a reversal).</summary>
    public const double ReverseConfirm = 0.6;

    /// <summary>The tumbler stays in its gate from this far back of the number...</summary>
    public const double BackTolerance = 1.0;

    /// <summary>...to this far past it. Go further and it drops out.</summary>
    public const double PastTolerance = 1.5;

    public const double DwellMs = 700;

    private readonly HapticBus _bus;
    private readonly NearestDetent _detents = new(1.0, 0, 0.12);
    private readonly PulsePicker _pick = new();
    private int _direction;
    private double _reverse;
    private double _armedAt;
    private double _lastMoveMs;

    public SafeModel(HapticBus bus, IReadOnlyList<int> combination, double startDial = 0)
    {
        if (combination.Count != 3 || combination.Any(n => n is < 0 or >= Numbers)) throw new ArgumentException("A combination is three numbers from 0 to 99.");
        _bus = bus;
        Combination = combination.ToArray();
        Dial = startDial;
        _detents.Reset(startDial);
    }

    /// <summary>A combination whose numbers are at least 12 apart and at least 8 from the dial's start at 0.</summary>
    public static int[] RandomCombination(int seed)
    {
        var random = new Random(seed);
        var picked = new List<int>();
        while (picked.Count < 3)
        {
            int n = random.Next(8, 93);
            if (picked.All(p => Math.Abs(HapticMath.CircularDelta(p, n, Numbers)) >= 12)) picked.Add(n);
        }
        return [.. picked];
    }

    public IReadOnlyList<int> Combination { get; }

    /// <summary>The dial, unwrapped (it keeps counting past 99).</summary>
    public double Dial { get; private set; }

    public int Number => (int)HapticMath.Mod(Math.Round(Dial), Numbers);

    /// <summary>Wheels set so far, 0 to 2; the third number is checked when the handle is pulled.</summary>
    public int WheelsSet { get; private set; }

    /// <summary>The current wheel's tumbler is in its gate: the dial reached the number the right way and hasn't left it.</summary>
    public bool Armed { get; private set; }

    public bool Open { get; private set; }

    public int Attempts { get; private set; }

    public double? StartedMs { get; private set; }

    public double? OpenedMs { get; private set; }

    /// <summary>+1 to turn right (count up), -1 to turn left, for the current wheel.</summary>
    public int RequiredDirection => WheelsSet % 2 == 0 ? 1 : -1;

    public int Target => Combination[Math.Min(WheelsSet, 2)];

    public event Action<SafeEvent, int>? Happened;

    /// <summary>Turns the dial by <paramref name="numbers"/> (positive is right/clockwise).</summary>
    public void Turn(double numbers, double nowMs)
    {
        if (Open || numbers == 0 || double.IsNaN(numbers)) return;
        StartedMs ??= nowMs;
        Dial += numbers;
        _lastMoveMs = nowMs;
        int sign = Math.Sign(numbers);

        if (_direction == 0 || sign == _direction)
        {
            _direction = sign;
            _reverse = 0;
        }
        else
        {
            _reverse += Math.Abs(numbers);
            if (_reverse >= ReverseConfirm)
            {
                _direction = sign;
                _reverse = 0;
                // Reversing with the tumbler in its gate sets the wheel; on the last number it's the handle that checks.
                if (Armed && WheelsSet < 2) SetWheel();
            }
        }

        if (Armed)
        {
            double along = (Dial - _armedAt) * RequiredDirection;
            if (along > PastTolerance || along < -BackTolerance) Armed = false;
        }

        var crossed = _detents.Update(Dial);
        if (crossed.Any)
        {
            bool tumbler = false;
            if (sign == RequiredDirection && !Armed)
            {
                foreach (long index in crossed.Indexes())
                {
                    if (HapticMath.Mod(index, Numbers) != Target) continue;
                    tumbler = true;
                    _armedAt = index;
                }
            }
            if (tumbler)
            {
                Armed = true;
                _pick.Offer(Waveform.Align, 1.0, PulseKind.Event);
                Happened?.Invoke(SafeEvent.Tumbler, WheelsSet);
            }
            else
            {
                int n = (int)HapticMath.Mod(crossed.Last, Numbers);
                _pick.Offer(Waveform.Step, n % 10 == 0 ? 0.85 : n % 5 == 0 ? 0.6 : 0.35, PulseKind.Detent);
                Happened?.Invoke(SafeEvent.Detent, n);
            }
        }
        _pick.Commit(_bus, "safe.dial");
    }

    /// <summary>Call from a timer: resting with the tumbler in its gate sets the wheel, as reversing does.</summary>
    public void Rest(double nowMs)
    {
        if (Open || !Armed || WheelsSet >= 2 || nowMs - _lastMoveMs < DwellMs) return;
        SetWheel();
        _pick.Commit(_bus, "safe.wheel");
    }

    /// <summary>Pulls the handle: opens with Success when all three numbers are dialed, otherwise Error and the wheels reset.</summary>
    public bool Pull(double nowMs)
    {
        if (Open) return true;
        StartedMs ??= nowMs;
        if (WheelsSet == 2 && Armed)
        {
            Open = true;
            OpenedMs = nowMs;
            _bus.Pulse(Waveform.Success, 1.0, PulseKind.Event, "safe.handle");
            Happened?.Invoke(SafeEvent.Opened, 3);
            return true;
        }
        Attempts++;
        WheelsSet = 0;
        Armed = false;
        _bus.Pulse(Waveform.Error, 1.0, PulseKind.Event, "safe.handle");
        Happened?.Invoke(SafeEvent.Jammed, 0);
        return false;
    }

    private void SetWheel()
    {
        Armed = false;
        WheelsSet++;
        _pick.Offer(Waveform.Grow, 0.8, PulseKind.Event);
        Happened?.Invoke(SafeEvent.WheelSet, WheelsSet);
    }
}
