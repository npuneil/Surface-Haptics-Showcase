using HapticsShowcase.Audio;
using HapticsShowcase.Haptics;

namespace HapticsShowcase.Scenarios;

/// <summary>
/// DJ Scratch: what the DJ's hand feels. Haptics follow the hand on the record (a press-drag, or two-finger scrolling on the
/// touchpad), because that is the groove moving under the stylus:
/// <list type="bullet">
/// <item>groove grain: a light Hover pulse every few degrees of travel, stronger when faster and when the groove is loud;</item>
/// <item>the cue sticker (start of the "ahh"): a sharp Align;</item>
/// <item>every other sound's start (horn, kick, snare): a Click, so you feel the beat you're scratching;</item>
/// <item>reversing direction, the heart of a baby scratch: a soft Collide;</item>
/// <item>motor start: Grow; pitch fader: a Step per percent and an Align at zero; crossfader cut-in: a Click;</item>
/// <item>cut button: Press going down, Release coming up.</item>
/// </list>
/// </summary>
public sealed class TurntableModel
{
    public const double GrainDegrees = 4.0;
    public const double ReverseAfterDegrees = 6.0;
    public const double ReverseConfirmDegrees = 1.5;
    public const double WheelReleaseMs = 150;
    public const double CutInPoint = 0.04;
    public const double PitchDetent = 0.01;

    private readonly HapticBus _bus;
    private readonly PulsePicker _pick = new();
    private readonly TextureEmitter _grain = new(GrainDegrees, 0xC0FFEE) { FastSpeed = 900 };
    private readonly NearestDetent _pitch = new(PitchDetent, 0, 0.1);
    private double _hand;
    private double _lastMoveMs;
    private double _lastWheelMs = double.NegativeInfinity;
    private bool _wheelHand;
    private int _direction;
    private double _travel;
    private double _reverse;
    private double _crossfader = 1;
    private bool _cut;

    public TurntableModel(HapticBus bus, TurntableDeck deck)
    {
        _bus = bus;
        Deck = deck;
        _pitch.Reset(0);
    }

    public TurntableDeck Deck { get; }

    public Record Record => Deck.Record;

    public bool HandDown { get; private set; }

    /// <summary>Where the hand holds the record, in cumulative radians (the platter follows it within about 10 ms).</summary>
    public double HandAngle => _hand;

    /// <summary>Degrees of record travel per wheel unit (a mouse notch is 120 units; touchpads send smaller steps).</summary>
    public double WheelDegreesPerUnit { get; set; } = 0.2;

    public bool ReverseWheel { get; set; }

    /// <summary>Direction changes while scratching (each back-and-forth of a baby scratch counts two).</summary>
    public int Reversals { get; private set; }

    public Onset? LastOnset { get; private set; }

    public double LastOnsetMs { get; private set; } = double.NegativeInfinity;

    public double Crossfader => _crossfader;

    public bool CutHeld => _cut;

    /// <summary>The hand takes the record where it is, so grabbing a spinning record never jumps.</summary>
    public void Grab(double nowMs)
    {
        if (HandDown) return;
        _hand = Deck.Angle;
        Deck.Grab(_hand);
        HandDown = true;
        _grain.Reset();
        _direction = 0;
        _travel = _reverse = 0;
        _lastMoveMs = nowMs;
    }

    /// <summary>Moves the record under the hand by <paramref name="degrees"/> (positive plays forward).</summary>
    public void MoveBy(double degrees, double nowMs)
    {
        if (!HandDown) Grab(nowMs);
        if (degrees == 0 || double.IsNaN(degrees)) return;
        double before = _hand;
        _hand += degrees * Math.PI / 180;
        Deck.MoveHand(_hand);
        FeelMove(before, _hand, nowMs);
    }

    public void Release(double nowMs)
    {
        if (!HandDown) return;
        HandDown = false;
        _wheelHand = false;
        Deck.Release();
        _lastMoveMs = nowMs;
    }

    /// <summary>Two-finger scroll or mouse wheel: grabs the record, moves it, and lets go once scrolling stops.</summary>
    public void Wheel(double units, double nowMs)
    {
        if (!HandDown)
        {
            Grab(nowMs);
            _wheelHand = true;
        }
        _lastWheelMs = nowMs;
        MoveBy(units * WheelDegreesPerUnit * (ReverseWheel ? -1 : 1), nowMs);
    }

    /// <summary>Call every frame: releases a wheel-held record once scrolling has stopped.</summary>
    public void Tick(double nowMs)
    {
        if (_wheelHand && nowMs - _lastWheelMs > WheelReleaseMs) Release(nowMs);
    }

    public void SetMotor(bool on)
    {
        if (on == Deck.MotorOn) return;
        Deck.MotorOn = on;
        if (on) _bus.Pulse(Waveform.Grow, 0.75, PulseKind.Event, "turntable.start");
    }

    /// <summary>Pitch fader, as a fraction (±0.08 is ±8 %): a Step per percent and a sharp Align landing on zero.</summary>
    public void SetPitch(double fraction)
    {
        fraction = Math.Clamp(fraction, -0.08, 0.08);
        Deck.Pitch = fraction;
        var crossed = _pitch.Update(fraction);
        if (!crossed.Any) return;
        if (crossed.Crossed(0)) _bus.Pulse(Waveform.Align, 0.95, PulseKind.Event, "turntable.pitch");
        else _bus.Pulse(Waveform.Step, 0.45, PulseKind.Detent, "turntable.pitch");
    }

    /// <summary>Crossfader for the scratch deck, 0 (closed) to 1 (open), with a scratch-style sharp cut-in near closed.</summary>
    public void SetCrossfader(double value)
    {
        value = Math.Clamp(value, 0, 1);
        bool wasOpen = _crossfader >= CutInPoint, isOpen = value >= CutInPoint;
        _crossfader = value;
        ApplyGain();
        if (wasOpen != isOpen) _bus.Pulse(Waveform.Click, isOpen ? 0.9 : 0.6, PulseKind.Detent, "turntable.crossfader");
    }

    /// <summary>The cut (transformer) button: held, it closes the scratch deck. You feel it go down (Press) and come up (Release).</summary>
    public void SetCut(bool held)
    {
        if (held == _cut) return;
        _cut = held;
        ApplyGain();
        _bus.Pulse(held ? Waveform.Press : Waveform.Release, held ? 0.8 : 0.6, PulseKind.Event, "turntable.cut");
    }

    private void ApplyGain() => Deck.Gain = _cut || _crossfader < CutInPoint ? 0 : 1;

    private void FeelMove(double beforeRadians, double afterRadians, double nowMs)
    {
        double degrees = (afterRadians - beforeRadians) * 180 / Math.PI;
        double seconds = Math.Max(0.001, (nowMs - _lastMoveMs) / 1000.0);
        _lastMoveMs = nowMs;

        int sign = Math.Sign(degrees);
        if (_direction == 0)
        {
            _direction = sign;
            _travel = Math.Abs(degrees);
        }
        else if (sign == _direction)
        {
            _travel += Math.Abs(degrees);
            _reverse = 0;
        }
        else
        {
            _reverse += Math.Abs(degrees);
            if (_reverse >= ReverseConfirmDegrees)
            {
                if (_travel >= ReverseAfterDegrees)
                {
                    Reversals++;
                    _pick.Offer(Waveform.Collide, 0.55, PulseKind.Event);
                }
                _direction = sign;
                _travel = _reverse;
                _reverse = 0;
            }
        }

        double from = beforeRadians / TurntableDeck.NominalOmega, to = afterRadians / TurntableDeck.NominalOmega;
        double low = Math.Min(from, to), high = Math.Max(from, to);
        foreach (var onset in Record.Onsets)
        {
            if (!HapticMath.CrossesPeriodic(low, high, onset.Seconds, Record.Seconds)) continue;
            LastOnset = onset;
            LastOnsetMs = nowMs;
            if (onset.Cue) _pick.Offer(Waveform.Align, 1.0, PulseKind.Event);
            else _pick.Offer(Waveform.Click, 0.5 + 0.5 * onset.Strength, PulseKind.Event);
        }

        if (_grain.Feed(degrees, seconds))
        {
            double speed = Math.Clamp(_grain.Speed / 600, 0, 1);
            double loudness = Record.EnvelopeAt(to);
            _pick.Offer(Waveform.Hover, (0.25 + 0.5 * speed) * (0.55 + 0.45 * loudness), PulseKind.Texture);
        }
        _pick.Commit(_bus, "turntable.scratch");
    }
}
