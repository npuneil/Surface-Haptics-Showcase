using HapticsShowcase.App.Views.Controls;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Consumer prototype 1, DJ Scratch: two turntables, each playing its own track, and a scratch mixer between them. You play a
/// record with two fingers on the touchpad over it, or by pressing and dragging it round. The haptics follow the hand, in time with
/// the sound: the groove's grain, the cue sticker on the hook, each drum hit passing the stylus, every change of direction. Nothing
/// pulses while a record simply spins.
/// </summary>
internal sealed class DjPage : ShowcasePage
{
    private const double Size = 520, Center = 260, RecordRadius = 240, StylusRadius = 186, SlipRadius = 60;

    private readonly Deck[] _decks;
    private readonly DjMixerModel _mixer;
    private readonly bool[] _wasOpen = new bool[2];
    private readonly bool[] _padCut = new bool[2];
    private readonly bool[] _keyCut = new bool[2];
    private readonly Border _feltPill = Id(Pill("Scratch a record to feel the groove", NightCard, NightMuted), "dj-felt");
    private readonly StackPanel _pulses = Stat("0", "haptic pulses", "dj-pulses", White);
    private readonly StackPanel _reversals = Stat("0", "direction changes", "dj-reversals", White);
    private readonly TextBlock _mixValue = Id(Set(Text("A + B", 12, NightMuted), t => t.TextWrapping = TextWrapping.NoWrap), "dj-mix");
    private DragTrack? _crossfader;
    private ToggleSwitch? _reverse;
    private Deck? _active;
    private double _lastTickMs = double.NaN;
    private int _pulseCount;

    internal DjPage(Services services) : base(services)
    {
        // Synthesized in the background since launch; by the time anyone opens this page they're long done.
        var records = services.DjTracks.GetAwaiter().GetResult();
        _decks = [new Deck(0, records[0], Bus), new Deck(1, records[1], Bus)];
        _mixer = new DjMixerModel(Bus, _decks[0].Platter, _decks[1].Platter);
        Bus.Pulsed += OnPulsed;
        services.Deactivated += ReleaseKeyCuts;
    }

    internal override string Tag => "dj";

    internal override bool WantsFrames
    {
        get
        {
            double now = Services.Bus.Now;
            foreach (var d in _decks)
                if (d.Platter.MotorOn || d.Model.HandDown || Math.Abs(d.Platter.Omega) > 0.02 || now - d.FlashMs < 400) return true;
            return false;
        }
    }

    protected override FrameworkElement Build()
    {
        var body = Columns(12, [-1, -1, 312], BuildDeck(_decks[0]), BuildDeck(_decks[1]), BuildSide());
        var stage = Stage("Consumer · prototype 1", "DJ Scratch",
            string.Create(CultureInfo.InvariantCulture, $"Two decks, each with its own {Tracks.Seconds:0.0}-second track. ") +
            "Two fingers on the touchpad over a record move it, or press and drag it round: feel the groove's grain, each drum hit " +
            "passing the stylus, the cue sticker on the hook and every change of direction.",
            body);
        // The cut keys work wherever focus is on the page: a record, a fader or a button.
        stage.KeyDown += (_, e) => e.Handled = KeyCut(e.Key, true, e.KeyStatus.WasKeyDown);
        stage.KeyUp += (_, e) => e.Handled = KeyCut(e.Key, false, false);
        return stage;
    }

    private FrameworkElement BuildDeck(Deck d)
    {
        DrawTurntable(d);
        d.Host = Named(new ContentControl
        {
            Content = new Viewbox { Child = d.Surface, Stretch = Stretch.Uniform },
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        }, d.Prefix + "-record", $"Deck {d.Letter} record: two-finger scroll or drag to scratch, hold {d.Key} to cut");
        d.Surface.PointerEntered += (_, _) => Services.WarmUp();
        d.Surface.PointerPressed += (_, e) => OnPressed(d, e);
        d.Surface.PointerMoved += (_, e) => OnMoved(d, e);
        d.Surface.PointerReleased += (_, e) => EndDrag(d, e.Pointer);
        d.Surface.PointerCanceled += (_, e) => EndDrag(d, e.Pointer);
        d.Surface.PointerCaptureLost += (_, e) => EndDrag(d, e.Pointer);
        d.Surface.PointerWheelChanged += (_, e) => OnWheel(d, e);
        d.Strip.SizeChanged += (_, _) => DrawStrip(d);

        var badge = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            Background = d.Color,
            Child = Set(Text(d.Letter, 13, White, FontWeights.Bold), t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }),
        };
        var name = Set(Text(d.Record.Name, 15, White, FontWeights.SemiBold), t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; });
        // A narrow deck wraps the style only after a "·", so "D minor" moves down a line whole instead of being cut off.
        var styleText = d.Record.Style.Replace(' ', '\u00A0').Replace("\u00A0·\u00A0", "\u00A0· ");
        var style = Set(Small(styleText, NightMuted), t => { t.TextWrapping = TextWrapping.Wrap; t.MaxLines = 2; t.TextTrimming = TextTrimming.CharacterEllipsis; });
        var header = Lead(10, badge, Stack(0, Trail(8, name, d.Speed), Trail(8, style, d.Where)));
        d.Where.VerticalAlignment = VerticalAlignment.Top;

        var motor = d.Motor = Id(Primary("Start"), d.Prefix + "-motor");
        motor.Width = 76;
        motor.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(motor, $"Start deck {d.Letter}");
        motor.Click += (_, _) => SetMotor(d, !d.Platter.MotorOn);
        var cue = d.Cue = Named(Secondary("Cue"), d.Prefix + "-cue", $"Cue deck {d.Letter}: back to the hook");
        cue.VerticalAlignment = VerticalAlignment.Top;
        cue.Click += (_, _) => CueDeck(d);
        var pitch = d.Pitch = new DragTrack(-8, 8, 0, 1, d.Prefix + "-pitch", $"Deck {d.Letter} pitch") { Origin = 0 };
        pitch.AddMarker(-8, "−8 %", NightMuted).AddMarker(0, "0", White).AddMarker(8, "+8 %", NightMuted);
        pitch.Dragged += percent => SetPitch(d, percent);
        pitch.Entered += Services.WarmUp;

        var card = CardBorder(Rows(8, [0, -1, 0, 0], header, d.Host, d.Strip, Columns(8, [0, 0, -1], motor, cue, pitch)), 12, Night, NightLine);
        card.RequestedTheme = ElementTheme.Dark;
        return card;
    }

    private FrameworkElement BuildSide()
    {
        _crossfader = new DragTrack(0, 1, _mixer.Crossfader, 0.05, "dj-crossfader", "Crossfader") { Origin = 0.5 };
        _crossfader.AddZone(0, DjMixerModel.CutInPoint, AmberTint).AddZone(1 - DjMixerModel.CutInPoint, 1, AmberTint)
            .AddMarker(0, "A", NightMuted).AddMarker(0.5, "A + B", NightMuted).AddMarker(1, "B", NightMuted);
        _crossfader.Dragged += SetCrossfader;
        _crossfader.Entered += Services.WarmUp;

        var mixer = CardBorder(Stack(10,
            Trail(8, H3("Mixer", White), _mixValue),
            _crossfader,
            Columns(8, [-1, -1], BuildCutPad(_decks[0]), BuildCutPad(_decks[1])),
            _feltPill,
            Columns(12, [-1, -1], _pulses, _reversals)), 14, Night, NightLine);
        mixer.RequestedTheme = ElementTheme.Dark;

        _reverse = Toggle("dj-reverse", "Reverse two-finger direction", false);
        _reverse.Toggled += (sender, _) =>
        {
            bool on = ((ToggleSwitch)sender).IsOn;
            foreach (var d in _decks) d.Model.ReverseWheel = on;
        };

        var tips = Stack(6,
            Bullet("Two fingers on the touchpad over a record move it. Press Cue, then rock back and forth over the hook for a baby scratch."),
            Bullet("Or press and drag a record round, like a hand on vinyl. Hold it near the edge."),
            Bullet("Start a motor and scratch the other deck over it. Hold Z or X, or a Cut pad, to cut deck A or B; the crossfader mixes them."),
            Bullet("The haptics follow your hand: nothing pulses while a record just spins."));

        // Only text and a switch scroll here: the faders and the records stay outside any ScrollViewer.
        var scroller = new ScrollViewer
        {
            Content = Stack(12,
                CardBorder(Stack(10, H3("What you feel"), FeelLegend("dj")), 16),
                CardBorder(Stack(6, H3("Try it"), tips, _reverse), 16)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        return Rows(12, [0, -1], mixer, scroller);
    }

    private Border BuildCutPad(Deck d)
    {
        var label = Stack(0,
            Set(Text("Cut " + d.Letter, 14, White, FontWeights.SemiBold), t => t.HorizontalAlignment = HorizontalAlignment.Center),
            Set(Text("hold " + d.Key, 11, NightMuted), t => t.HorizontalAlignment = HorizontalAlignment.Center));
        label.VerticalAlignment = VerticalAlignment.Center;
        var pad = d.CutPad = Named(new Border
        {
            Height = 48,
            CornerRadius = new CornerRadius(8),
            Background = NightCard,
            BorderBrush = NightLine,
            BorderThickness = new Thickness(1),
            Child = label,
        }, d.Prefix + "-cut", $"Cut deck {d.Letter}: hold to silence it, or hold {d.Key}");
        pad.PointerEntered += (_, _) => Services.WarmUp();
        pad.PointerPressed += (_, e) =>
        {
            pad.CapturePointer(e.Pointer);
            PadCut(d.Index, true);
            e.Handled = true;
        };
        pad.PointerReleased += (_, e) =>
        {
            PadCut(d.Index, false);
            pad.ReleasePointerCapture(e.Pointer);
        };
        pad.PointerCanceled += (_, _) => PadCut(d.Index, false);
        pad.PointerCaptureLost += (_, _) => PadCut(d.Index, false);
        return pad;
    }

    private static void DrawTurntable(Deck d)
    {
        var c = d.Surface.Children;
        c.Add(Circle(254, Hex("232436"), Hex("3A3C55"), 3));
        for (int i = 0; i < 72; i++)
        {
            double a = i * Math.PI / 36;
            c.Add(Place(new Shapes.Ellipse { Width = 3, Height = 3, Fill = Hex("5A5D7A") }, Center + 249 * Math.Cos(a) - 1.5, Center + 249 * Math.Sin(a) - 1.5));
        }

        // Everything on the record turns with it: the vinyl, the label and the cue sticker, which sits on the hook, so at the cue it
        // points at the stylus.
        var record = new Canvas { Width = Size, Height = Size, RenderTransform = d.Spin };
        record.Children.Add(Circle(RecordRadius, Hex("0E0E14")));
        for (double r = 232; r >= 88; r -= 8) record.Children.Add(Circle(r, null, Hex("262735"), 0.8));
        record.Children.Add(Circle(76, d.Color));
        record.Children.Add(Circle(62, null, Brush(255, 255, 255, 0x40), 1));
        record.Children.Add(Spoke(0, 46, 74, 11, White));
        record.Children.Add(Spoke(0, 47, 73, 7, Wave(Waveform.Align)));
        record.Children.Add(Place(Set(Text(d.Record.Name.ToUpperInvariant(), 15, White, FontWeights.Bold),
            t => { t.Width = 150; t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.NoWrap; t.CharacterSpacing = 80; }), Center - 75, Center - 34));
        record.Children.Add(Place(Set(Text($"DECK {d.Letter} · 33⅓ RPM", 9, Brush(255, 255, 255, 0xC0)),
            t => { t.Width = 150; t.TextAlignment = TextAlignment.Center; t.CharacterSpacing = 60; }), Center - 75, Center + 16));
        record.Children.Add(Circle(6, Hex("DADBE5")));
        c.Add(record);

        // Light falls on the record from one side, so the sheen stays still while the record turns.
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        foreach (var (alpha, offset) in new (byte, double)[] { (0, 0.16), (0x1E, 0.36), (0, 0.5), (0x12, 0.7), (0, 0.86) })
            sheen.GradientStops.Add(new GradientStop { Color = ColorOf("FFFFFF", alpha), Offset = offset });
        c.Add(Set(Circle(RecordRadius, sheen), e => e.IsHitTestVisible = false));
        c.Add(Place(d.HandRing, Center - d.HandRing.Width / 2, Center - d.HandRing.Height / 2));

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
        c.Add(Place(d.StylusGlow, Center + StylusRadius - 11, Center - 11));
        c.Add(d.Fingertip);
    }

    /// <summary>The whole track at a glance under the record: its loudness, a tick for each hit you feel, the cue, and where the stylus is.</summary>
    private void DrawStrip(Deck d)
    {
        var strip = d.Strip;
        double w = strip.ActualWidth, h = strip.ActualHeight;
        if (w <= 0 || h <= 0) return;
        strip.Children.Clear();
        var record = d.Record;
        const double waveHeight = 24, mid = waveHeight / 2, amplitude = waveHeight / 2 - 1;
        var envelope = record.Envelope;
        int columns = Math.Max(2, (int)(w / 2));
        var wave = new Shapes.Polygon { Fill = Hex(d.WaveHex, 0x99) };
        var peaks = new float[columns];
        for (int col = 0; col < columns; col++)
        {
            int from = (int)((long)col * envelope.Length / columns), to = Math.Max(from + 1, (int)((long)(col + 1) * envelope.Length / columns));
            for (int i = from; i < Math.Min(to, envelope.Length); i++) peaks[col] = Math.Max(peaks[col], envelope[i]);
        }
        for (int col = 0; col < columns; col++) wave.Points.Add(new Point(col * w / (columns - 1), mid - peaks[col] * amplitude));
        for (int col = columns - 1; col >= 0; col--) wave.Points.Add(new Point(col * w / (columns - 1), mid + peaks[col] * amplitude));
        strip.Children.Add(wave);
        var hit = Wave(Waveform.Step);
        foreach (var onset in record.Onsets)
        {
            double x = onset.Seconds / record.Seconds * w;
            strip.Children.Add(onset.Cue
                ? Place(new Shapes.Rectangle { Width = 2, Height = h, Fill = Wave(Waveform.Align) }, x, 0)
                : Place(new Shapes.Rectangle { Width = 1, Height = 5, Fill = hit }, x, h - 5));
        }
        d.Playhead.Height = h;
        strip.Children.Add(d.Playhead);
        Render(d, Services.Bus.Now);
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

    private void OnPressed(Deck d, PointerRoutedEventArgs e)
    {
        d.Host?.Focus(FocusState.Pointer);
        if (d.Dragging) return;
        var p = e.GetCurrentPoint(d.Surface).Position;
        double dx = p.X - Center, dy = p.Y - Center;
        if (dx * dx + dy * dy > RecordRadius * RecordRadius || !d.Surface.CapturePointer(e.Pointer)) return;
        d.Dragging = true;
        d.PointerId = e.Pointer.PointerId;
        PressAt(d, p);
        e.Handled = true;
    }

    private void OnMoved(Deck d, PointerRoutedEventArgs e)
    {
        if (!d.Dragging || e.Pointer.PointerId != d.PointerId) return;
        DragTo(d, e.GetCurrentPoint(d.Surface).Position);
        e.Handled = true;
    }

    private void EndDrag(Deck d, Microsoft.UI.Xaml.Input.Pointer pointer)
    {
        if (!d.Dragging || pointer.PointerId != d.PointerId) return;
        d.Dragging = false;
        d.Surface.ReleasePointerCapture(pointer);
        Lift(d);
    }

    private void OnWheel(Deck d, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        // Focus follows the fingers, so Z and X cut straight away.
        if (d.Host is { FocusState: FocusState.Unfocused } host) host.Focus(FocusState.Pointer);
        WheelBy(d, Services.WheelUnits(e.GetCurrentPoint(d.Surface)));
    }

    /// <summary>The hand comes down on the record at <paramref name="point"/> (surface coordinates).</summary>
    private void PressAt(Deck d, Point point)
    {
        d.PointerAngle = Math.Atan2(point.Y - Center, point.X - Center);
        Drive(d, () => d.Model.Grab(Services.Bus.Now));
        ShowFingertip(d, point);
        Services.WantFrames();
    }

    /// <summary>
    /// The hand moves to <paramref name="point"/>: the record turns by the angle the hand swept round the spindle. Near the spindle a
    /// small move sweeps a big angle, so there the hand slips on the record instead of spinning it.
    /// </summary>
    private void DragTo(Deck d, Point point)
    {
        double dx = point.X - Center, dy = point.Y - Center;
        double angle = Math.Atan2(dy, dx), radius = Math.Sqrt(dx * dx + dy * dy);
        double swept = HapticMath.WrapAngle(angle - d.PointerAngle) * Math.Min(1, radius / SlipRadius);
        d.PointerAngle = angle;
        Drive(d, () => d.Model.MoveBy(swept * 180 / Math.PI, Services.Bus.Now));
        ShowFingertip(d, point);
        Services.WantFrames();
    }

    private void Lift(Deck d)
    {
        d.Model.Release(Services.Bus.Now);
        d.Fingertip.Visibility = Visibility.Collapsed;
        Services.WantFrames();
    }

    /// <summary>Two-finger scroll (or a mouse wheel) in wheel units: the record follows, and is let go when scrolling stops.</summary>
    private void WheelBy(Deck d, double units)
    {
        Drive(d, () => d.Model.Wheel(units, Services.Bus.Now));
        Services.WantFrames();
    }

    private static void ShowFingertip(Deck d, Point point)
    {
        Canvas.SetLeft(d.Fingertip, point.X - d.Fingertip.Width / 2);
        Canvas.SetTop(d.Fingertip, point.Y - d.Fingertip.Height / 2);
        d.Fingertip.Visibility = d.Dragging ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetMotor(Deck d, bool on)
    {
        Drive(d, () => d.Model.SetMotor(on));
        if (d.Motor is { } motor)
        {
            motor.Content = on ? "Stop" : "Start";
            AutomationProperties.SetName(motor, $"{(on ? "Stop" : "Start")} deck {d.Letter}");
        }
        Services.WantFrames();
    }

    private void CueDeck(Deck d)
    {
        d.Model.Cue();
        Render(d, Services.Bus.Now);
        Services.WantFrames();
    }

    private void SetPitch(Deck d, double percent)
    {
        Drive(d, () => d.Model.SetPitch(percent / 100));
        d.Pitch?.SetValue(d.Platter.Pitch * 100);
        Render(d, Services.Bus.Now);
    }

    private void SetCrossfader(double value)
    {
        for (int i = 0; i < _wasOpen.Length; i++) _wasOpen[i] = _mixer.IsOpen(i);
        _mixer.SetCrossfader(value);
        _crossfader?.SetValue(_mixer.Crossfader);
        _mixValue.Text = !_mixer.IsOpen(1) ? "A only" : !_mixer.IsOpen(0) ? "B only" : "A + B";
    }

    private void PadCut(int deck, bool held)
    {
        _padCut[deck] = held;
        ApplyCut(_decks[deck]);
    }

    /// <summary>Z holds deck A's cut button and X deck B's for as long as the key is down; the key's auto-repeat is ignored.</summary>
    private bool KeyCut(VirtualKey key, bool down, bool repeat)
    {
        int deck = key switch { VirtualKey.Z => 0, VirtualKey.X => 1, _ => -1 };
        if (deck < 0) return false;
        if (down && repeat) return true;
        _keyCut[deck] = down;
        ApplyCut(_decks[deck]);
        return true;
    }

    /// <summary>The window lost focus: a key held now comes up in another window, so its cut is let go here.</summary>
    private void ReleaseKeyCuts()
    {
        for (int i = 0; i < _decks.Length; i++)
        {
            _keyCut[i] = false;
            ApplyCut(_decks[i]);
        }
    }

    private void ApplyCut(Deck d)
    {
        bool held = _padCut[d.Index] || _keyCut[d.Index];
        Drive(d, () => _mixer.SetCut(d.Index, held));
        if (d.CutPad is not { } pad) return;
        pad.Background = held ? d.Color : NightCard;
        pad.BorderBrush = held ? d.Color : NightLine;
    }

    /// <summary>Runs a deck's model with that deck marked active, so <see cref="OnPulsed"/> knows which one pulsed.</summary>
    private void Drive(Deck d, Action action)
    {
        var previous = _active;
        _active = d;
        try { action(); }
        finally { _active = previous; }
    }

    private void OnPulsed(HapticEvent e)
    {
        if (!e.Source.StartsWith("turntable", StringComparison.Ordinal) || !(e.Sent || e.Outcome == PulseOutcome.Muted)) return;
        _pulseCount++;
        var d = _active;
        // The stylus glows with what passes under it; the mixer's pulses are felt at the mixer, not the record.
        if (d is not null && e.Source is not ("turntable.crossfader" or "turntable.cut"))
        {
            d.FlashMs = e.TimeMs;
            d.FlashStrength = e.Kind == PulseKind.Texture ? 0.45 : 1;
            d.StylusGlow.Fill = Wave(e.Waveform);
        }
        if (e.Kind == PulseKind.Texture) return;
        string deck = d is null ? "a deck" : "deck " + d.Letter;
        string what = e.Source switch
        {
            "turntable.scratch" => e.Waveform switch
            {
                Waveform.Align => $"the cue on {deck}",
                Waveform.Step => $"a {d?.Model.LastOnset?.Label.ToLowerInvariant() ?? "hit"} on {deck}",
                Waveform.Collide => $"{deck} changing direction",
                _ => deck,
            },
            "turntable.start" => $"{deck}'s motor starting",
            "turntable.pitch" => e.Waveform == Waveform.Align ? $"{deck}'s pitch back at 0 %" : $"{deck}'s pitch fader",
            "turntable.crossfader" => CrossfaderChange(),
            "turntable.cut" => $"cut {d?.Letter} {(e.Waveform == Waveform.Press ? "down" : "up")}",
            _ => e.Source,
        };
        SetPill(_feltPill, $"{Waveforms.Info(e.Waveform).Name}: {what}", WaveTint(e.Waveform), Wave(e.Waveform));
    }

    private string CrossfaderChange()
    {
        var changes = new List<string>();
        for (int i = 0; i < _decks.Length; i++)
            if (_mixer.IsOpen(i) != _wasOpen[i]) changes.Add($"deck {_decks[i].Letter} cut {(_mixer.IsOpen(i) ? "in" : "out")}");
        return changes.Count == 0 ? "the crossfader" : string.Join(", ", changes);
    }

    internal override void Tick(double nowMs)
    {
        double dt = double.IsNaN(_lastTickMs) ? 0 : Math.Min(0.1, (nowMs - _lastTickMs) / 1000);
        _lastTickMs = nowMs;
        // The audio thread runs the platters while sound is rendering; without an audio device the frame loop does.
        bool audio = Services.Audio.Rendering(nowMs);
        int reversals = 0;
        foreach (var d in _decks)
        {
            d.Model.Tick(nowMs);
            if (!audio) d.Platter.Advance(dt);
            Render(d, nowMs);
            reversals += d.Model.Reversals;
        }
        SetText(StatValue(_reversals), reversals.ToString(CultureInfo.InvariantCulture));
        SetText(StatValue(_pulses), _pulseCount.ToString("N0", CultureInfo.InvariantCulture));
    }

    private static void Render(Deck d, double nowMs)
    {
        double angle = d.Platter.Angle;
        d.Spin.Angle = HapticMath.Mod(angle * 180 / Math.PI, 360);
        double seconds = d.Platter.SecondsAt(angle);
        double rpm = d.Platter.Omega / (2 * Math.PI) * 60, pitch = d.Platter.Pitch * 100;
        string speed = (Math.Abs(rpm) < 0.05 ? "0.0" : rpm.ToString("0.0;−0.0", CultureInfo.InvariantCulture)) + " rpm";
        if (Math.Abs(pitch) >= 0.05) speed += " · " + pitch.ToString("+0.0;−0.0", CultureInfo.InvariantCulture) + " %";
        SetText(d.Speed, speed);
        var (bar, beat) = Tracks.BarBeat(seconds);
        SetText(d.Where, string.Create(CultureInfo.InvariantCulture, $"{seconds:0.0} s · bar {bar}.{beat}"));
        double width = d.Strip.ActualWidth;
        if (width > 0) Canvas.SetLeft(d.Playhead, seconds / d.Record.Seconds * width - 1);
        d.HandRing.Opacity = d.Model.HandDown ? 0.9 : 0;
        double age = nowMs - d.FlashMs;
        d.StylusGlow.Opacity = age < 300 ? d.FlashStrength * (1 - age / 300) : 0;
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    protected override void OnShown()
    {
        Services.Mixer.Decks = [_decks[0].Platter, _decks[1].Platter];
        _lastTickMs = double.NaN;
        Services.WantFrames();
    }

    protected override void OnHidden()
    {
        foreach (var d in _decks)
        {
            d.Dragging = false;
            Lift(d);
            SetMotor(d, false);
            _padCut[d.Index] = _keyCut[d.Index] = false;
            ApplyCut(d);
        }
        Services.Mixer.Decks = [];
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        var root = Root;
        var (a, b) = (_decks[0], _decks[1]);
        foreach (var d in _decks)
        {
            string p = d.Prefix[3..];
            smoke.Visible(p + ".record.visible", d.Host, root);
            smoke.Visible(p + ".strip.visible", d.Strip, root);
            smoke.Visible(p + ".motor.visible", d.Motor, root);
            smoke.Visible(p + ".cue.visible", d.Cue, root);
            smoke.Visible(p + ".pitch.visible", d.Pitch, root);
            smoke.Visible(p + ".cut.visible", d.CutPad, root);
        }
        smoke.Visible("crossfader.visible", _crossfader, root);

        // Two different tracks, each exactly 17 turns of the platter at 33⅓ RPM, and both decks in the audio mix.
        double turns = Tracks.Revolutions * 60 / TurntableDeck.Rpm;
        smoke.Check("tracks", a.Record.Name != b.Record.Name && _decks.All(d => Math.Abs(d.Record.Seconds - turns) < 0.001),
            string.Join("; ", _decks.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Letter}: {d.Record.Name}, {d.Record.Seconds:0.000} s, {d.Record.Onsets.Count} onsets"))));
        var playing = Services.Mixer.Decks;
        smoke.Check("mixer.decks", playing.Length == 2 && ReferenceEquals(playing[0], a.Platter) && ReferenceEquals(playing[1], b.Platter), $"{playing.Length} decks in the mix");

        // Both motors: a Grow as each starts, then 33⅓ RPM within a fraction of a second, drawn turning, and both decks heard.
        long mark = Bus.Mark;
        long renderedA = a.Platter.RenderedSamples, renderedB = b.Platter.RenderedSamples;
        bool invoked = Smoke.Invoke(a.Motor!);
        await Smoke.Wait(300);
        invoked &= Smoke.Invoke(b.Motor!);
        await Smoke.Wait(700);
        smoke.Check("motor.grow", invoked && smoke.Count(mark, Waveform.Grow, "turntable.start") == 2, smoke.Summary(mark));
        foreach (var d in _decks)
        {
            double rpm = d.Platter.Omega / (2 * Math.PI) * 60;
            smoke.Check(d.Prefix[3..] + ".speed", Math.Abs(rpm - TurntableDeck.Rpm) < 2.5 && d.Motor!.Content as string == "Stop",
                string.Create(CultureInfo.InvariantCulture, $"{rpm:0.00} rpm"));
        }
        double spinA = a.Spin.Angle, spinB = b.Spin.Angle;
        await Smoke.Wait(120);
        static bool Turned(double before, double after) => Math.Abs(HapticMath.WrapAngle((after - before) * Math.PI / 180)) > 0.05;
        smoke.Check("records.turn", Turned(spinA, a.Spin.Angle) && Turned(spinB, b.Spin.Angle),
            string.Create(CultureInfo.InvariantCulture, $"A {spinA:0.0}° → {a.Spin.Angle:0.0}°, B {spinB:0.0}° → {b.Spin.Angle:0.0}°"));
        if (Services.Audio.Running)
            smoke.Check("audio.decks", a.Platter.RenderedSamples > renderedA && b.Platter.RenderedSamples > renderedB,
                $"A {a.Platter.RenderedSamples - renderedA:N0}, B {b.Platter.RenderedSamples - renderedB:N0} samples rendered");
        else smoke.Note("audio.decks", "no audio device: the frame loop ran the platters");

        // Cue: deck A's needle drops back on the hook while its motor keeps turning.
        Smoke.Invoke(a.Cue!);
        await Smoke.Wait(50);
        double cued = a.Platter.PositionSeconds;
        smoke.Check("a.cue", cued < 0.3 && a.Platter.MotorOn, string.Create(CultureInfo.InvariantCulture, $"{cued:0.000} s into the track 50 ms after the cue"));

        // A hand on deck A: back to 20° before the cue, then two turns forward through the hook and into the beat.
        double pointer = 0, degreesPerSecond = TurntableDeck.NominalOmega * 180 / Math.PI;
        async Task Turn(Deck d, double degrees, double stepDegrees)
        {
            int steps = (int)Math.Ceiling(Math.Abs(degrees) / stepDegrees);
            for (int i = 0; i < steps; i++)
            {
                pointer += degrees / steps;
                DragTo(d, Polar(pointer));
                await Smoke.Wait(16);
            }
        }
        PressAt(a, Polar(pointer));
        smoke.Check("a.hand.grabs", a.Model.HandDown);
        await Turn(a, -(a.Platter.SecondsAt(a.Model.HandAngle) * degreesPerSecond + 20), 10);
        await Smoke.Wait(350);
        // The first step forward is this turn's one change of direction; after it the hand only goes one way.
        await Turn(a, 6, 6);
        await Smoke.Wait(150);
        mark = Bus.Mark;
        int reversals = a.Model.Reversals;
        double from = a.Model.HandAngle / TurntableDeck.NominalOmega;
        await Turn(a, 720, 6);
        double to = a.Model.HandAngle / TurntableDeck.NominalOmega;
        int hits = 0, cues = 0;
        foreach (var onset in a.Record.Onsets)
        {
            if (!HapticMath.CrossesPeriodic(from, to, onset.Seconds, a.Record.Seconds)) continue;
            if (onset.Cue) cues++;
            else hits++;
        }
        string passed = string.Create(CultureInfo.InvariantCulture, $"{from:0.00} s → {to:0.00} s passed {Plural(cues, "cue")} and {Plural(hits, "hit")}; ");
        smoke.Check("scratch.cue", cues == 1 && smoke.Count(mark, Waveform.Align, "turntable.scratch") == 1, passed + smoke.Summary(mark));
        smoke.Check("scratch.hits", hits >= 5 && smoke.Count(mark, Waveform.Step, "turntable.scratch") == hits, passed + smoke.Summary(mark));
        smoke.Check("scratch.grain", smoke.Count(mark, Waveform.Hover, "turntable.scratch") >= 15, smoke.Summary(mark));
        smoke.Check("scratch.steady", smoke.Count(mark, Waveform.Collide) == 0 && a.Model.Reversals == reversals, "no direction change felt on a one-way turn");

        // Cue with the hand still down: the record stays held, now at the hook. Then a baby scratch: rock 40° back and forth across it.
        Smoke.Invoke(a.Cue!);
        await Smoke.Wait(30);
        double offCue = Math.Min(a.Platter.PositionSeconds, a.Record.Seconds - a.Platter.PositionSeconds);
        smoke.Check("a.cue.held", a.Model.HandDown && offCue < 0.05, string.Create(CultureInfo.InvariantCulture, $"{offCue * 1000:0.0} ms from the cue"));
        await Turn(a, -20, 5);
        await Smoke.Wait(200);
        mark = Bus.Mark;
        reversals = a.Model.Reversals;
        for (int stroke = 0; stroke < 4; stroke++) await Turn(a, stroke % 2 == 0 ? 40 : -40, 5);
        smoke.Check("baby.reversals", a.Model.Reversals - reversals == 4, $"{a.Model.Reversals - reversals} direction changes; {smoke.Summary(mark)}");
        smoke.Check("baby.collide", smoke.Count(mark, Waveform.Collide, "turntable.scratch") >= 3, smoke.Summary(mark));
        smoke.Check("baby.cue", smoke.Count(mark, Waveform.Align, "turntable.scratch") >= 3, smoke.Summary(mark));
        Lift(a);
        smoke.Check("a.hand.lifts", !a.Model.HandDown);

        // Two-finger scroll on deck B while it plays: held while scrolling, let go 150 ms after, and its own stylus glows.
        await Smoke.Wait(200);
        mark = Bus.Mark;
        bool held = false;
        for (int i = 0; i < 30; i++)
        {
            WheelBy(b, 24);
            held |= b.Model.HandDown;
            await Smoke.Wait(16);
        }
        smoke.Check("wheel.grabs", held, smoke.Summary(mark));
        smoke.Check("wheel.grain", smoke.Count(mark, Waveform.Hover, "turntable.scratch") >= 5, smoke.Summary(mark));
        smoke.Check("wheel.glow", b.FlashMs > a.FlashMs, "deck B's stylus lit for deck B's pulses");
        await Smoke.Wait(350);
        smoke.Check("wheel.lets-go", !b.Model.HandDown && b.Platter.MotorOn, "released once scrolling stopped; the motor takes over");
        smoke.Check("readout.pulses", _pulseCount >= 40, $"{_pulseCount} pulses counted on the page");
        await smoke.CaptureAsync(Tag);

        // Pitch fader: a Step per percent out and back, an Align landing on zero, and the speed readout showing it.
        mark = Bus.Mark;
        string atThree = "";
        foreach (double percent in new[] { 1.0, 2, 3, 2, 1, 0 })
        {
            a.Pitch!.Request(percent);
            await Smoke.Wait(60);
            if (percent == 3) atThree = a.Speed.Text;
        }
        smoke.Check("pitch.detents", smoke.Count(mark, Waveform.Step, "turntable.pitch") >= 4 && smoke.Count(mark, Waveform.Align, "turntable.pitch") == 1, smoke.Summary(mark));
        smoke.Check("pitch.readout", atThree.EndsWith("+3.0 %", StringComparison.Ordinal) && a.Platter.Pitch == 0 && a.Pitch!.Value == 0 && !a.Speed.Text.Contains('%'),
            $"\"{atThree}\" at +3 %, then \"{a.Speed.Text}\"");

        // Crossfader: an Align each time a deck cuts in or out, and each end silences the far deck.
        mark = Bus.Mark;
        bool mixed = true;
        var states = new List<string>();
        foreach (var (value, gainA, gainB) in new[] { (0.02, 1.0, 0.0), (0.5, 1, 1), (0.98, 0, 1), (0.5, 1, 1) })
        {
            _crossfader!.Request(value);
            await Smoke.Wait(100);
            mixed &= a.Platter.Gain == gainA && b.Platter.Gain == gainB;
            states.Add(_mixValue.Text);
        }
        smoke.Check("crossfader.cuts", mixed && smoke.Count(mark, Waveform.Align, "turntable.crossfader") == 4
            && string.Join(", ", states) == "A only, A + B, B only, A + B", $"{string.Join(", ", states)}; {smoke.Summary(mark)}");

        // Cut pads: Press going down, Release coming up, that deck silent in between while the other plays on.
        foreach (var d in _decks)
        {
            var other = _decks[1 - d.Index];
            await Smoke.Wait(100);
            mark = Bus.Mark;
            PadCut(d.Index, true);
            await Smoke.Wait(80);
            bool silent = d.Platter.Gain == 0 && other.Platter.Gain == 1 && _mixer.CutHeld(d.Index);
            PadCut(d.Index, false);
            await Smoke.Wait(40);
            smoke.Check(d.Prefix[3..] + ".cut.pad", silent && d.Platter.Gain == 1 && smoke.Count(mark, Waveform.Press, "turntable.cut") == 1
                && smoke.Count(mark, Waveform.Release, "turntable.cut") == 1, smoke.Summary(mark));
        }

        // Keys: holding X cuts deck B (auto-repeat changes nothing, other keys pass through), letting go brings it back.
        await Smoke.Wait(100);
        mark = Bus.Mark;
        bool handled = KeyCut(VirtualKey.X, true, false) & KeyCut(VirtualKey.X, true, true) & !KeyCut(VirtualKey.Q, true, false);
        await Smoke.Wait(60);
        bool keyCut = b.Platter.Gain == 0 && a.Platter.Gain == 1;
        handled &= KeyCut(VirtualKey.X, false, false);
        await Smoke.Wait(40);
        smoke.Check("b.cut.key", handled && keyCut && b.Platter.Gain == 1 && smoke.Count(mark, Waveform.Press, "turntable.cut") == 1
            && smoke.Count(mark, Waveform.Release, "turntable.cut") == 1, smoke.Summary(mark));

        // Holding Z while switching windows: the key comes up elsewhere, so the cut lets go when the window loses focus.
        await Smoke.Wait(100);
        KeyCut(VirtualKey.Z, true, false);
        await Smoke.Wait(60);
        bool cutA = a.Platter.Gain == 0;
        Services.Deactivate();
        smoke.Check("a.cut.deactivated", cutA && a.Platter.Gain == 1 && !_mixer.CutHeld(0));

        bool reversed = Smoke.Toggle(_reverse!) && _decks.All(d => d.Model.ReverseWheel);
        Smoke.Toggle(_reverse!);
        smoke.Check("reverse.toggle", reversed && !_decks.Any(d => d.Model.ReverseWheel));

        // Stop: both platters brake to a stop.
        Smoke.Invoke(a.Motor!);
        Smoke.Invoke(b.Motor!);
        await Smoke.Wait(900);
        double leftA = Math.Abs(a.Platter.Omega) / TurntableDeck.NominalOmega, leftB = Math.Abs(b.Platter.Omega) / TurntableDeck.NominalOmega;
        smoke.Check("motors.brake", !a.Platter.MotorOn && !b.Platter.MotorOn && leftA < 0.25 && leftB < 0.25,
            $"A {leftA:P0}, B {leftB:P0} of full speed 0.9 s after stopping");
    }

    /// <summary>One turntable: its platter and record, the model of the hand on it, and what's drawn for it.</summary>
    private sealed class Deck
    {
        internal Deck(int index, Record record, HapticBus bus)
        {
            Index = index;
            Letter = index == 0 ? "A" : "B";
            Key = index == 0 ? "Z" : "X";
            Prefix = "dj-" + Letter.ToLowerInvariant();
            Color = Hex(index == 0 ? "5B5FC7" : "C2255C");
            WaveHex = index == 0 ? "8E91F0" : "F07AA0";
            Platter = new TurntableDeck(record);
            Model = new TurntableModel(bus, Platter);
            HandRing = new Shapes.Ellipse { Width = 2 * RecordRadius + 8, Height = 2 * RecordRadius + 8, Stroke = Color, StrokeThickness = 4, Opacity = 0, IsHitTestVisible = false };
        }

        internal int Index { get; }

        internal string Letter { get; }

        /// <summary>The key that holds this deck's cut button.</summary>
        internal string Key { get; }

        /// <summary>The start of this deck's AutomationIds: "dj-a" or "dj-b".</summary>
        internal string Prefix { get; }

        internal SolidColorBrush Color { get; }

        internal string WaveHex { get; }

        internal TurntableDeck Platter { get; }

        internal TurntableModel Model { get; }

        internal Record Record => Platter.Record;

        internal RotateTransform Spin { get; } = new() { CenterX = Center, CenterY = Center };

        internal Canvas Surface { get; } = new() { Width = Size, Height = Size, Background = Transparent };

        internal Canvas Strip { get; } = new() { Height = 30, Background = Transparent };

        internal Shapes.Rectangle Playhead { get; } = new() { Width = 2, Fill = White };

        internal Shapes.Ellipse HandRing { get; }

        internal Shapes.Ellipse Fingertip { get; } = new()
        {
            Width = 36,
            Height = 36,
            Fill = Brush(255, 255, 255, 0x38),
            Stroke = Brush(255, 255, 255, 0xA0),
            StrokeThickness = 1.5,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };

        internal Shapes.Ellipse StylusGlow { get; } = new() { Width = 22, Height = 22, Opacity = 0, IsHitTestVisible = false };

        internal TextBlock Speed { get; } = Set(Small("0.0 rpm", NightMuted), t => { t.TextWrapping = TextWrapping.NoWrap; t.MinWidth = 118; t.TextAlignment = TextAlignment.Right; });

        internal TextBlock Where { get; } = Set(Small("0.0 s · bar 1.1", NightMuted), t => { t.TextWrapping = TextWrapping.NoWrap; t.MinWidth = 100; t.TextAlignment = TextAlignment.Right; });

        internal ContentControl? Host { get; set; }

        internal Button? Motor { get; set; }

        internal Button? Cue { get; set; }

        internal DragTrack? Pitch { get; set; }

        internal Border? CutPad { get; set; }

        internal double PointerAngle { get; set; }

        internal uint PointerId { get; set; }

        internal bool Dragging { get; set; }

        internal double FlashMs { get; set; } = double.NegativeInfinity;

        internal double FlashStrength { get; set; }
    }
}
