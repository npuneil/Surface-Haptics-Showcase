using HapticsShowcase.App.Views.Controls;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Consumer prototype 1, DJ Scratch: a turntable you play with two fingers on the touchpad, or by pressing and dragging the record.
/// The haptics follow the hand, in time with the sound: the groove's grain, the cue sticker, every drum hit, each change of
/// direction. Nothing pulses while the record simply spins.
/// </summary>
internal sealed class DjPage : ShowcasePage
{
    private const double Size = 520, Center = 260, RecordRadius = 240, StylusRadius = 186, SlipRadius = 60;

    private readonly TurntableDeck _deck;
    private readonly TurntableModel _model;
    private readonly LoopPlayer _loop;
    private readonly double _bpm = 92;
    private readonly RotateTransform _spin = new() { CenterX = Center, CenterY = Center };
    private readonly Canvas _surface = new() { Width = Size, Height = Size, Background = Transparent };
    private readonly Canvas _strip = new() { Height = 64, Background = Transparent };
    private readonly Shapes.Rectangle _playhead = new() { Width = 2, Fill = White };
    private readonly Shapes.Ellipse _handRing = new() { Width = 2 * RecordRadius + 8, Height = 2 * RecordRadius + 8, Stroke = Accent, StrokeThickness = 4, Opacity = 0, IsHitTestVisible = false };
    private readonly Shapes.Ellipse _fingertip = new() { Width = 36, Height = 36, Fill = Brush(255, 255, 255, 0x38), Stroke = Brush(255, 255, 255, 0xA0), StrokeThickness = 1.5, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Shapes.Ellipse _stylusGlow = new() { Width = 22, Height = 22, Opacity = 0, IsHitTestVisible = false };
    private readonly Border _feltPill = Id(Pill("Scratch to feel the groove", NightCard, NightMuted), "dj-felt");
    private readonly StackPanel _rpm = Stat("0.0", "rpm", "dj-rpm", White);
    private readonly StackPanel _position = Stat("0.00 s", "in the groove", "dj-position", White);
    private readonly StackPanel _under = Stat("Ahh", "under the stylus", "dj-under", White);
    private readonly StackPanel _reversals = Stat("0", "direction changes", "dj-reversals", White);
    private readonly StackPanel _pulses = Stat("0", "haptic pulses", "dj-pulses", White);
    private readonly TextBlock _pitchValue = Small("0.0 %");
    private readonly TextBlock _crossfaderValue = Small("open");
    private Viewbox? _view;
    private Button? _motorButton;
    private Button? _beatButton;
    private Border? _cutPad;
    private TextBlock? _cutText;
    private DragTrack? _pitch;
    private DragTrack? _crossfader;
    private ToggleSwitch? _reverse;
    private double _pointerAngle;
    private bool _dragging;
    private double _lastTickMs = double.NaN;
    private double _flashMs = double.NegativeInfinity;
    private double _flashStrength;
    private int _pulseCount;

    internal DjPage(Services services) : base(services)
    {
        _deck = new TurntableDeck(Records.Scratch());
        _model = new TurntableModel(Bus, _deck);
        _loop = new LoopPlayer(Synth.BreakLoop(_bpm, out _)) { Gain = 0.45f };
        Bus.Pulsed += OnPulsed;
    }

    internal override string Tag => "dj";

    internal override bool WantsFrames =>
        _deck.MotorOn || _model.HandDown || Math.Abs(_deck.Omega) > 0.02 || Services.Bus.Now - _flashMs < 400;

    protected override FrameworkElement Build()
    {
        var body = Columns(20, [-1, 340], BuildDeck(), BuildSide());
        return Stage("Consumer · prototype 1", "DJ Scratch",
            "Two fingers on the touchpad move the record. Feel the groove's grain, the cue sticker at the start of the \"ahh\", each " +
            "drum hit as it passes the stylus, and every change of direction. Start the motor and the beat, then scratch over it.",
            body);
    }

    private FrameworkElement BuildDeck()
    {
        DrawTurntable();
        _view = Named(new Viewbox { Child = _surface, Stretch = Stretch.Uniform }, "dj-record", "Record: two-finger scroll or drag to scratch");
        _surface.PointerEntered += (_, _) => Services.WarmUp();
        _surface.PointerPressed += OnPressed;
        _surface.PointerMoved += OnMoved;
        _surface.PointerReleased += (_, e) => EndDrag(e.Pointer);
        _surface.PointerCanceled += (_, e) => EndDrag(e.Pointer);
        _surface.PointerCaptureLost += (_, e) => EndDrag(e.Pointer);
        _surface.PointerWheelChanged += OnWheel;

        _strip.SizeChanged += (_, _) => DrawStrip();
        var stats = Columns(14, [-1, -1, -1, -1, -1], _rpm, _position, _under, _reversals, _pulses);
        var top = Trail(16, stats, _feltPill);
        var card = CardBorder(Rows(12, [0, -1, 0], top, _view, _strip), 18, Night, NightLine);
        card.RequestedTheme = ElementTheme.Dark;
        return card;
    }

    private FrameworkElement BuildSide()
    {
        _motorButton = Id(Primary("Start motor"), "dj-motor");
        _motorButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _motorButton.Click += (_, _) => SetMotor(!_deck.MotorOn);
        _beatButton = Id(Secondary("Play beat"), "dj-beat");
        _beatButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _beatButton.Click += (_, _) => SetBeat(!_loop.Playing);

        _cutText = Set(Text("Hold to cut", 14, Ink, FontWeights.SemiBold), t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        var pad = _cutPad = Named(new Border
        {
            Height = 44,
            CornerRadius = new CornerRadius(8),
            Background = Faint,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            Child = _cutText,
        }, "dj-cut", "Hold to cut");
        pad.PointerEntered += (_, _) => Services.WarmUp();
        pad.PointerPressed += (_, e) =>
        {
            pad.CapturePointer(e.Pointer);
            HoldCut(true);
            e.Handled = true;
        };
        pad.PointerReleased += (_, e) =>
        {
            HoldCut(false);
            pad.ReleasePointerCapture(e.Pointer);
        };
        pad.PointerCanceled += (_, _) => HoldCut(false);
        pad.PointerCaptureLost += (_, _) => HoldCut(false);

        _pitch = new DragTrack(-8, 8, 0, 1, "dj-pitch", "Pitch") { Origin = 0 };
        _pitch.AddMarker(-8, "−8 %", Muted).AddMarker(0, "0", Ink).AddMarker(8, "+8 %", Muted);
        _pitch.Dragged += SetPitch;
        _pitch.Entered += Services.WarmUp;

        _crossfader = new DragTrack(0, 1, 1, 0.05, "dj-crossfader", "Crossfader");
        _crossfader.AddZone(0, TurntableModel.CutInPoint, AmberTint).AddMarker(0, "closed", Muted).AddMarker(1, "open", Muted);
        _crossfader.Dragged += SetCrossfader;
        _crossfader.Entered += Services.WarmUp;

        var controls = CardBorder(Stack(12,
            Columns(8, [-1, -1], _motorButton, _beatButton),
            _cutPad,
            Stack(0, Trail(8, H3("Pitch"), _pitchValue), _pitch),
            Stack(0, Trail(8, H3("Crossfader"), _crossfaderValue), _crossfader)), 16);

        _reverse = Toggle("dj-reverse", "Reverse two-finger direction", false);
        _reverse.Toggled += (sender, _) => _model.ReverseWheel = ((ToggleSwitch)sender).IsOn;

        var legend = FeelLegend("dj");

        var tips = Stack(6,
            Bullet("Two fingers on the touchpad: scroll to move the record. Rock back and forth over the cue for a baby scratch."),
            Bullet("Or press and drag the record round, like a hand on vinyl. Hold it near the edge."),
            Bullet("Start the motor and the beat, scratch over it, and chop the sound with the crossfader or Hold to cut."),
            Bullet("The haptics follow your hand: nothing pulses while the record just spins."));

        // Only text and a switch scroll here: the faders and the record stay outside any ScrollViewer.
        var scroller = new ScrollViewer
        {
            Content = Stack(12,
                CardBorder(Stack(10, H3("What you feel"), legend), 16),
                CardBorder(Stack(6, H3("Try it"), tips, _reverse), 16)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        return Rows(12, [0, -1], controls, scroller);
    }

    private void DrawTurntable()
    {
        var c = _surface.Children;
        c.Add(Circle(254, Hex("232436"), Hex("3A3C55"), 3));
        for (int i = 0; i < 72; i++)
        {
            double a = i * Math.PI / 36;
            c.Add(Place(new Shapes.Ellipse { Width = 3, Height = 3, Fill = Hex("5A5D7A") }, Center + 249 * Math.Cos(a) - 1.5, Center + 249 * Math.Sin(a) - 1.5));
        }

        // Everything on the record turns with it: the vinyl, the sound printed round the groove, the onset marks and the label.
        var record = new Canvas { Width = Size, Height = Size, RenderTransform = _spin };
        record.Children.Add(Circle(RecordRadius, Hex("0E0E14")));
        for (double r = 232; r >= 112; r -= 8) record.Children.Add(Circle(r, null, Hex("262735"), 0.8));
        record.Children.Add(EnvelopeRing());
        foreach (var onset in _deck.Record.Onsets)
        {
            double a = -2 * Math.PI * onset.Seconds / _deck.Record.Seconds;
            var color = Wave(onset.Cue ? Waveform.Align : Waveform.Click);
            record.Children.Add(Spoke(a, 226, 240, onset.Cue ? 6 : 4, color));
        }
        record.Children.Add(Circle(76, Accent));
        record.Children.Add(Circle(62, null, Brush(255, 255, 255, 0x40), 1));
        record.Children.Add(Spoke(0, 46, 74, 9, Wave(Waveform.Align)));
        record.Children.Add(Place(Set(Text("SCRATCH", 15, White, FontWeights.Bold), t => { t.Width = 150; t.TextAlignment = TextAlignment.Center; t.CharacterSpacing = 120; }), Center - 75, Center - 34));
        record.Children.Add(Place(Set(Text("33⅓ RPM · SIDE A", 9, Brush(255, 255, 255, 0xC0)), t => { t.Width = 150; t.TextAlignment = TextAlignment.Center; t.CharacterSpacing = 60; }), Center - 75, Center + 16));
        record.Children.Add(Circle(6, Hex("DADBE5")));
        c.Add(record);

        // Light falls on the record from one side, so the sheen stays still while the record turns.
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        foreach (var (alpha, offset) in new (byte, double)[] { (0, 0.16), (0x1E, 0.36), (0, 0.5), (0x12, 0.7), (0, 0.86) })
            sheen.GradientStops.Add(new GradientStop { Color = ColorOf("FFFFFF", alpha), Offset = offset });
        c.Add(Set(Circle(RecordRadius, sheen), e => e.IsHitTestVisible = false));
        c.Add(Place(_handRing, Center - _handRing.Width / 2, Center - _handRing.Height / 2));

        // The tone arm, with the stylus at three o'clock: whatever passes under it is what you hear and feel.
        c.Add(Set(Circle(22, Hex("3A3C55"), Hex("4A4D6B"), 2, 486, 50), e => e.IsHitTestVisible = false));
        c.Add(new Shapes.Line { X1 = 486, Y1 = 50, X2 = Center + StylusRadius + 4, Y2 = 236, Stroke = Hex("C9CBDA"), StrokeThickness = 6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false });
        c.Add(Place(new Shapes.Rectangle
        {
            Width = 20,
            Height = 34,
            RadiusX = 4,
            RadiusY = 4,
            Fill = Hex("E3E4EE"),
            RenderTransform = new RotateTransform { Angle = -10, CenterX = 10, CenterY = 17 },
            IsHitTestVisible = false,
        }, Center + StylusRadius - 10, 232));
        c.Add(Place(_stylusGlow, Center + StylusRadius - 11, Center - 11));
        c.Add(_fingertip);
    }

    private Shapes.Polygon EnvelopeRing()
    {
        var ring = new Shapes.Polygon { Fill = Hex("8E91F0", 0x80) };
        const int steps = 360;
        var record = _deck.Record;
        for (int k = 0; k <= steps; k++)
        {
            double a = -2 * Math.PI * k / steps, r = 150 + 74 * record.EnvelopeAt(record.Seconds * k / steps);
            ring.Points.Add(new Point(Center + r * Math.Cos(a), Center + r * Math.Sin(a)));
        }
        for (int k = steps; k >= 0; k--)
        {
            double a = -2 * Math.PI * k / steps;
            ring.Points.Add(new Point(Center + 148 * Math.Cos(a), Center + 148 * Math.Sin(a)));
        }
        return ring;
    }

    private void DrawStrip()
    {
        double w = _strip.ActualWidth, h = _strip.ActualHeight;
        if (w <= 0 || h <= 0) return;
        _strip.Children.Clear();
        var record = _deck.Record;
        double mid = (h + 14) / 2, amplitude = (h - 18) / 2;
        var wave = new Shapes.Polygon { Fill = Hex("8E91F0", 0x99) };
        var envelope = record.Envelope;
        for (int i = 0; i < envelope.Length; i++) wave.Points.Add(new Point(i * w / (envelope.Length - 1), mid - envelope[i] * amplitude));
        for (int i = envelope.Length - 1; i >= 0; i--) wave.Points.Add(new Point(i * w / (envelope.Length - 1), mid + envelope[i] * amplitude));
        _strip.Children.Add(wave);
        foreach (var onset in record.Onsets)
        {
            double x = onset.Seconds / record.Seconds * w;
            var color = Wave(onset.Cue ? Waveform.Align : Waveform.Click);
            _strip.Children.Add(Place(new Shapes.Rectangle { Width = 2, Height = h - 12, Fill = color }, x, 12));
            _strip.Children.Add(Place(Set(Text(onset.Cue ? "Ahh · cue" : onset.Label, 11, color, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap), x + 5, -2));
        }
        _playhead.Height = h;
        _strip.Children.Add(_playhead);
        Render(Services.Bus.Now);
    }

    private static Shapes.Ellipse Circle(double radius, Brush? fill, Brush? stroke = null, double thickness = 0, double cx = Center, double cy = Center) =>
        Place(new Shapes.Ellipse { Width = 2 * radius, Height = 2 * radius, Fill = fill, Stroke = stroke, StrokeThickness = thickness }, cx - radius, cy - radius);

    private static Shapes.Line Spoke(double angle, double from, double to, double thickness, Brush color) => new()
    {
        X1 = Center + from * Math.Cos(angle),
        Y1 = Center + from * Math.Sin(angle),
        X2 = Center + to * Math.Cos(angle),
        Y2 = Center + to * Math.Sin(angle),
        Stroke = color,
        StrokeThickness = thickness,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
    };

    private static T Place<T>(T element, double left, double top) where T : UIElement
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        return element;
    }

    /// <summary>A point on the record surface at <paramref name="degrees"/> (clockwise from three o'clock) and <paramref name="radius"/>.</summary>
    private static Point Polar(double degrees, double radius = 200) =>
        new(Center + radius * Math.Cos(degrees * Math.PI / 180), Center + radius * Math.Sin(degrees * Math.PI / 180));

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(_surface).Position;
        double dx = p.X - Center, dy = p.Y - Center;
        if (dx * dx + dy * dy > RecordRadius * RecordRadius || !_surface.CapturePointer(e.Pointer)) return;
        _dragging = true;
        PressAt(p);
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        DragTo(e.GetCurrentPoint(_surface).Position);
        e.Handled = true;
    }

    private void EndDrag(Microsoft.UI.Xaml.Input.Pointer pointer)
    {
        if (!_dragging) return;
        _dragging = false;
        _surface.ReleasePointerCapture(pointer);
        Lift();
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        WheelBy(Services.WheelUnits(e.GetCurrentPoint(_surface)));
    }

    /// <summary>The hand comes down on the record at <paramref name="point"/> (surface coordinates).</summary>
    internal void PressAt(Point point)
    {
        _pointerAngle = Math.Atan2(point.Y - Center, point.X - Center);
        _model.Grab(Services.Bus.Now);
        ShowFingertip(point);
        Services.WantFrames();
    }

    /// <summary>
    /// The hand moves to <paramref name="point"/>: the record turns by the angle the hand swept round the spindle. Near the spindle a
    /// small move sweeps a big angle, so there the hand slips on the record instead of spinning it.
    /// </summary>
    internal void DragTo(Point point)
    {
        double dx = point.X - Center, dy = point.Y - Center;
        double angle = Math.Atan2(dy, dx), radius = Math.Sqrt(dx * dx + dy * dy);
        double swept = HapticMath.WrapAngle(angle - _pointerAngle) * Math.Min(1, radius / SlipRadius);
        _pointerAngle = angle;
        _model.MoveBy(swept * 180 / Math.PI, Services.Bus.Now);
        ShowFingertip(point);
        Services.WantFrames();
    }

    internal void Lift()
    {
        _model.Release(Services.Bus.Now);
        _fingertip.Visibility = Visibility.Collapsed;
        Services.WantFrames();
    }

    /// <summary>Two-finger scroll (or a mouse wheel) in wheel units: the record follows, and is let go when scrolling stops.</summary>
    internal void WheelBy(double units)
    {
        _model.Wheel(units, Services.Bus.Now);
        Services.WantFrames();
    }

    private void ShowFingertip(Point point)
    {
        Canvas.SetLeft(_fingertip, point.X - _fingertip.Width / 2);
        Canvas.SetTop(_fingertip, point.Y - _fingertip.Height / 2);
        _fingertip.Visibility = _dragging ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetMotor(bool on)
    {
        _model.SetMotor(on);
        if (_motorButton is not null) _motorButton.Content = on ? "Stop motor" : "Start motor";
        Services.WantFrames();
    }

    private void SetBeat(bool on)
    {
        if (on) _loop.Restart();
        _loop.Playing = on;
        if (_beatButton is not null) _beatButton.Content = on ? "Stop beat" : $"Play beat";
    }

    internal void HoldCut(bool held)
    {
        _model.SetCut(held);
        if (_cutPad is null || _cutText is null) return;
        _cutPad.Background = held ? Accent : Faint;
        _cutText.Foreground = held ? White : Ink;
        _cutText.Text = held ? "Cut" : "Hold to cut";
    }

    private void SetPitch(double percent)
    {
        _model.SetPitch(percent / 100);
        _pitch?.SetValue(percent);
        _pitchValue.Text = Math.Abs(percent) < 0.05 ? "0.0 %" : percent.ToString("+0.0 '%';−0.0 '%'", CultureInfo.InvariantCulture);
    }

    private void SetCrossfader(double value)
    {
        _model.SetCrossfader(value);
        _crossfader?.SetValue(value);
        _crossfaderValue.Text = value < TurntableModel.CutInPoint ? "closed" : value >= 0.995 ? "open" : $"{value:P0}";
        _crossfaderValue.Foreground = value < TurntableModel.CutInPoint ? AmberInk : Muted;
    }

    private void OnPulsed(HapticEvent e)
    {
        if (!e.Source.StartsWith("turntable", StringComparison.Ordinal) || !(e.Sent || e.Outcome == PulseOutcome.Muted)) return;
        _pulseCount++;
        _flashMs = e.TimeMs;
        _flashStrength = e.Kind == PulseKind.Texture ? 0.45 : 1;
        _stylusGlow.Fill = Wave(e.Waveform);
        if (e.Kind == PulseKind.Texture) return;
        string what = e.Waveform switch
        {
            Waveform.Align when e.Source == "turntable.scratch" => "the cue",
            Waveform.Click when e.Source == "turntable.scratch" => _model.LastOnset?.Label.ToLowerInvariant() ?? "a hit",
            Waveform.Collide => "a direction change",
            Waveform.Grow => "the motor starting",
            Waveform.Step or Waveform.Align => "the pitch fader",
            Waveform.Click => "the crossfader cut-in",
            Waveform.Press or Waveform.Release => "the cut button",
            _ => e.Source,
        };
        SetPill(_feltPill, $"{Waveforms.Info(e.Waveform).Name}: {what}", WaveTint(e.Waveform), Wave(e.Waveform));
    }

    internal override void Tick(double nowMs)
    {
        _model.Tick(nowMs);
        double dt = double.IsNaN(_lastTickMs) ? 0 : Math.Min(0.1, (nowMs - _lastTickMs) / 1000);
        _lastTickMs = nowMs;
        // The audio thread runs the platter while sound is rendering; without an audio device the frame loop does.
        if (!Services.Audio.Rendering(nowMs)) _deck.Advance(dt);
        Render(nowMs);
    }

    private void Render(double nowMs)
    {
        double angle = _deck.Angle;
        _spin.Angle = HapticMath.Mod(angle * 180 / Math.PI, 360);
        var record = _deck.Record;
        double seconds = _deck.SecondsAt(angle);
        double rpm = _deck.Omega / (2 * Math.PI) * 60;
        SetText(StatValue(_rpm), Math.Abs(rpm) < 0.05 ? "0.0" : rpm.ToString("0.0;−0.0", CultureInfo.InvariantCulture));
        SetText(StatValue(_position), $"{seconds:0.00} s");
        string under = record.Onsets.Where(o => o.Seconds <= seconds).Select(o => o.Label).LastOrDefault() ?? record.Onsets[^1].Label;
        SetText(StatValue(_under), under);
        SetText(StatValue(_reversals), _model.Reversals.ToString(CultureInfo.InvariantCulture));
        SetText(StatValue(_pulses), _pulseCount.ToString("N0", CultureInfo.InvariantCulture));
        double width = _strip.ActualWidth;
        if (width > 0) Canvas.SetLeft(_playhead, seconds / record.Seconds * width - 1);
        _handRing.Opacity = _model.HandDown ? 0.9 : 0;
        double age = nowMs - _flashMs;
        _stylusGlow.Opacity = age < 300 ? _flashStrength * (1 - age / 300) : 0;
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    protected override void OnShown()
    {
        Services.Mixer.Deck = _deck;
        Services.Mixer.Loop = _loop;
        _lastTickMs = double.NaN;
        Services.WantFrames();
    }

    protected override void OnHidden()
    {
        _dragging = false;
        Lift();
        HoldCut(false);
        SetMotor(false);
        SetBeat(false);
        Services.Mixer.Deck = null;
        Services.Mixer.Loop = null;
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        var root = Root;
        smoke.Visible("record.visible", _view, root);
        smoke.Visible("motor.visible", _motorButton, root);
        smoke.Visible("cut.visible", _cutPad, root);
        smoke.Visible("pitch.visible", _pitch, root);
        smoke.Visible("crossfader.visible", _crossfader, root);

        // The motor: a Grow as it starts, then 33⅓ RPM within a fraction of a second, drawn turning.
        long mark = Bus.Mark;
        long rendered = _deck.RenderedSamples;
        bool invoked = Smoke.Invoke(_motorButton!);
        await Smoke.Wait(700);
        smoke.Check("motor.grow", invoked && smoke.Count(mark, Waveform.Grow, "turntable.start") == 1, smoke.Summary(mark));
        double rpm = _deck.Omega / (2 * Math.PI) * 60;
        smoke.Check("motor.speed", Math.Abs(rpm - TurntableDeck.Rpm) < 2.5, $"{rpm:0.00} rpm");
        double before = _spin.Angle;
        await Smoke.Wait(120);
        smoke.Check("record.turns", Math.Abs(HapticMath.WrapAngle((_spin.Angle - before) * Math.PI / 180)) > 0.05, $"{before:0.0}° → {_spin.Angle:0.0}°");
        if (Services.Audio.Running) smoke.Check("audio.deck", _deck.RenderedSamples > rendered, $"{_deck.RenderedSamples - rendered:N0} samples rendered");
        else smoke.Note("audio.deck", "no audio device: the frame loop ran the platter");
        Smoke.Invoke(_beatButton!);
        await Smoke.Wait(50);
        smoke.Check("beat.plays", _loop.Playing && ReferenceEquals(Services.Mixer.Loop, _loop));

        // A hand on the record: cue up 20° before the "ahh", then one full turn forward.
        double pointer = 0;
        async Task Turn(double degrees, double stepDegrees)
        {
            int steps = (int)Math.Ceiling(Math.Abs(degrees) / stepDegrees);
            for (int i = 0; i < steps; i++)
            {
                pointer += degrees / steps;
                DragTo(Polar(pointer));
                await Smoke.Wait(16);
            }
        }
        PressAt(Polar(pointer));
        smoke.Check("hand.grabs", _model.HandDown);
        await Turn(HapticMath.Mod(340 - _model.HandAngle * 180 / Math.PI, 360), 15);
        await Smoke.Wait(350);
        mark = Bus.Mark;
        int reversals = _model.Reversals;
        await Turn(360, 6);
        smoke.Check("scratch.cue", smoke.Count(mark, Waveform.Align, "turntable.scratch") == 1, smoke.Summary(mark));
        smoke.Check("scratch.hits", smoke.Count(mark, Waveform.Click, "turntable.scratch") == 3, smoke.Summary(mark));
        smoke.Check("scratch.grain", smoke.Count(mark, Waveform.Hover, "turntable.scratch") >= 15, smoke.Summary(mark));
        smoke.Check("scratch.steady", smoke.Count(mark, Waveform.Collide) == 0 && _model.Reversals == reversals, "no direction change felt on a one-way turn");

        // A baby scratch: rock 40° back and forth across the cue.
        await Smoke.Wait(200);
        mark = Bus.Mark;
        reversals = _model.Reversals;
        for (int stroke = 0; stroke < 4; stroke++) await Turn(stroke % 2 == 0 ? 40 : -40, 5);
        smoke.Check("baby.reversals", _model.Reversals - reversals == 3, $"{_model.Reversals - reversals} direction changes; {smoke.Summary(mark)}");
        smoke.Check("baby.collide", smoke.Count(mark, Waveform.Collide, "turntable.scratch") >= 3, smoke.Summary(mark));
        smoke.Check("baby.cue", smoke.Count(mark, Waveform.Align, "turntable.scratch") >= 3, smoke.Summary(mark));
        _dragging = false;
        Lift();
        smoke.Check("hand.lifts", !_model.HandDown);

        // Two-finger scroll: the record is grabbed while scrolling and let go 150 ms after it stops.
        await Smoke.Wait(200);
        mark = Bus.Mark;
        bool held = false;
        for (int i = 0; i < 30; i++)
        {
            WheelBy(24);
            held |= _model.HandDown;
            await Smoke.Wait(16);
        }
        smoke.Check("wheel.grabs", held, smoke.Summary(mark));
        smoke.Check("wheel.grain", smoke.Count(mark, Waveform.Hover, "turntable.scratch") >= 5, smoke.Summary(mark));
        await Smoke.Wait(350);
        smoke.Check("wheel.lets-go", !_model.HandDown && _deck.MotorOn, "released once scrolling stopped; the motor takes over");
        smoke.Check("readout.pulses", _pulseCount >= 40, $"{_pulseCount} pulses counted on the page");
        await smoke.CaptureAsync(Tag);

        // Pitch fader: a Step per percent out and back, and an Align landing on zero.
        mark = Bus.Mark;
        foreach (double percent in new[] { 1.0, 2, 3, 2, 1, 0 })
        {
            _pitch!.Request(percent);
            await Smoke.Wait(60);
        }
        smoke.Check("pitch.detents", smoke.Count(mark, Waveform.Step, "turntable.pitch") >= 4 && smoke.Count(mark, Waveform.Align, "turntable.pitch") == 1, smoke.Summary(mark));
        smoke.Check("pitch.zero", _deck.Pitch == 0 && _pitch!.Value == 0 && _pitchValue.Text == "0.0 %", _pitchValue.Text);

        // Crossfader: a Click as it closes and a sharper one at the cut-in.
        mark = Bus.Mark;
        _crossfader!.Request(0.02);
        await Smoke.Wait(60);
        bool closed = _deck.Gain == 0;
        _crossfader.Request(0.6);
        await Smoke.Wait(60);
        smoke.Check("crossfader.cut-in", closed && _deck.Gain == 1 && smoke.Count(mark, Waveform.Click, "turntable.crossfader") == 2, smoke.Summary(mark));
        _crossfader.Request(1);

        // Cut button: Press going down, Release coming up, silence in between.
        mark = Bus.Mark;
        HoldCut(true);
        await Smoke.Wait(80);
        bool cut = _deck.Gain == 0;
        HoldCut(false);
        await Smoke.Wait(40);
        smoke.Check("cut.press-release", cut && _deck.Gain == 1 && smoke.Count(mark, Waveform.Press, "turntable.cut") == 1 && smoke.Count(mark, Waveform.Release, "turntable.cut") == 1, smoke.Summary(mark));

        smoke.Check("reverse.toggle", Smoke.Toggle(_reverse!) && _model.ReverseWheel);
        Smoke.Toggle(_reverse!);

        // Stop: the beat ends and the platter brakes to a stop.
        Smoke.Invoke(_beatButton!);
        Smoke.Invoke(_motorButton!);
        await Smoke.Wait(900);
        double left = Math.Abs(_deck.Omega) / TurntableDeck.NominalOmega;
        smoke.Check("motor.brakes", !_loop.Playing && !_deck.MotorOn && left < 0.25, $"{left:P0} of full speed 0.9 s after stopping");
    }
}
