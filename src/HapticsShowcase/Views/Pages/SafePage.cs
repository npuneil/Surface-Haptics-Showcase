using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Draw;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Consumer prototype 2, Safe Cracker: a combination dial you open by feel. Two fingers on the touchpad turn it (so do a drag, a mouse
/// wheel and the arrow keys). Every number is a Step detent, firmer every 5 and 10; on the right number, turning the right way, the
/// tumbler drops into its gate with a sharp Align. Turn back or rest there and the wheel sets with a Grow; after three numbers the
/// handle opens the door. The haptics are the game: Expert mode hides the numbers, the hints and which pulse the monitor saw.
/// </summary>
internal sealed class SafePage : ShowcasePage
{
    private const double Size = 520, Center = 260, FaceRadius = 236, KnobRadius = 118, SlipRadius = 60;
    private const double DegreesPerNumber = 360.0 / SafeModel.Numbers;
    private const int FirstSeed = 2027;

    /// <summary>Touchpad wheel units per number: a short two-finger stroke moves a number or two, a long one about a quarter turn.</summary>
    internal const double UnitsPerNumber = 40;

    private static readonly string[] ModeNames = ["Tutorial", "Guided", "Expert"];
    private static readonly string[] Turns = ["Right ↻", "Left ↺", "Right ↻"];

    private readonly RotateTransform _turn = new() { CenterX = Center, CenterY = Center };
    private readonly Canvas _surface = new() { Width = Size, Height = Size, Background = Transparent };
    private readonly Canvas _numerals = new() { Width = Size, Height = Size, IsHitTestVisible = false };
    private readonly Shapes.Ellipse _targetDot = new() { Width = 16, Height = 16, Fill = Wave(Waveform.Align), Stroke = White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Shapes.Ellipse _indexGlow = new() { Width = 34, Height = 34, Opacity = 0, IsHitTestVisible = false };
    private readonly Shapes.Ellipse _fingertip = new() { Width = 36, Height = 36, Fill = Brush(255, 255, 255, 0x38), Stroke = Brush(255, 255, 255, 0xA0), StrokeThickness = 1.5, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Shapes.Ellipse _openRing = new() { Width = 2 * FaceRadius + 22, Height = 2 * FaceRadius + 22, Stroke = Wave(Waveform.Success), StrokeThickness = 8, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Border _openBadge = new()
    {
        Width = 150,
        Height = 40,
        CornerRadius = new CornerRadius(20),
        Background = Wave(Waveform.Success),
        Child = Set(Text("OPEN", 18, White, FontWeights.Bold), t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.CharacterSpacing = 240; }),
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false,
    };
    private readonly Border _feltPill = Id(Pill("Turn the dial to feel the numbers", NightCard, NightMuted), "safe-felt");
    private readonly StackPanel _number = Stat("00", "on the dial", "safe-number", White);
    private readonly StackPanel _wheels = Stat("0 of 3", "wheels set", "safe-wheels", White);
    private readonly StackPanel _direction = Stat("Right ↻", "next turn", "safe-direction", White);
    private readonly StackPanel _attempts = Stat("0", "wrong pulls", "safe-attempts", White);
    private readonly StackPanel _time = Stat("—", "to open", "safe-time", White);
    private readonly TextBlock _status = Id(Body(""), "safe-status");
    private readonly TextBlock _modeHint = Small("");
    private readonly Slot[] _slots = new Slot[3];
    private readonly SelectorBarItem[] _modeItems = new SelectorBarItem[3];
    private SafeModel _model;
    private int _seed = FirstSeed;
    private SafeMode _mode = SafeMode.Tutorial;
    private ContentControl? _dialHost;
    private Button? _pullButton;
    private Button? _newButton;
    private SelectorBar? _modeBar;
    private double _pointerAngle;
    private bool _dragging;
    private bool _jammed;
    private double _flashMs = double.NegativeInfinity;
    private double _flashStrength;
    private int _opened;
    private double _bestSeconds = double.PositiveInfinity;

    private sealed record Slot(Border Card, TextBlock Value, TextBlock State);

    internal SafePage(Services services) : base(services)
    {
        _model = NewModel(_seed);
        Bus.Pulsed += OnPulsed;
    }

    internal override string Tag => "safe";

    internal override bool HidesPulses => _mode == SafeMode.Expert;

    // Frames run while the tumbler waits in its gate (resting there sets the wheel) and while a pulse's glow fades.
    internal override bool WantsFrames =>
        _dragging || (_model.Armed && !_model.Open && _model.WheelsSet < 2) || Bus.Now - _flashMs < 400;

    private SafeModel NewModel(int seed)
    {
        var model = new SafeModel(Bus, SafeModel.RandomCombination(seed));
        model.Happened += OnHappened;
        return model;
    }

    protected override FrameworkElement Build()
    {
        var body = Columns(20, [-1, 340], BuildVault(), BuildSide());
        var stage = Stage("Consumer · prototype 2", "Safe Cracker",
            "Turn the dial with two fingers on the touchpad and find the combination by feel. Every number clicks under your fingers; on " +
            "the right one the tumbler drops into its gate with a sharper click. Turn right, left, right, then pull the handle.",
            body);
        SetMode(_mode);
        return stage;
    }

    private FrameworkElement BuildVault()
    {
        DrawDial();
        var host = _dialHost = Named(new ContentControl
        {
            Content = new Viewbox { Child = _surface, Stretch = Stretch.Uniform },
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        }, "safe-dial", "Combination dial: two-finger scroll, drag or arrow keys to turn");
        host.KeyDown += (_, e) => e.Handled = Key(e.Key);
        _surface.PointerEntered += (_, _) => Services.WarmUp();
        _surface.PointerPressed += OnPressed;
        _surface.PointerMoved += OnMoved;
        _surface.PointerReleased += (_, e) => EndDrag(e.Pointer);
        _surface.PointerCanceled += (_, e) => EndDrag(e.Pointer);
        _surface.PointerCaptureLost += (_, e) => EndDrag(e.Pointer);
        _surface.PointerWheelChanged += OnWheel;

        var cards = new FrameworkElement[3];
        for (int i = 0; i < 3; i++)
        {
            var value = Set(Text("?", 26, White, FontWeights.SemiBold), t => t.FontFamily = Display);
            var state = Set(Text("", 12, NightMuted), t => t.TextWrapping = TextWrapping.NoWrap);
            var card = Id(new Border
            {
                Background = NightCard,
                BorderBrush = NightLine,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 8, 14, 10),
                Child = Stack(0, Text($"Wheel {i + 1} · {Turns[i]}", 12, NightMuted, FontWeights.SemiBold), value, state),
            }, $"safe-wheel-{i + 1}");
            _slots[i] = new Slot(card, value, state);
            cards[i] = card;
        }

        var stats = Columns(14, [-1, -1, -1, -1, -1], _number, _wheels, _direction, _attempts, _time);
        var card3 = CardBorder(Rows(12, [0, -1, 0], Trail(16, stats, _feltPill), host, Columns(12, [-1, -1, -1], cards)), 18, Night, NightLine);
        card3.RequestedTheme = ElementTheme.Dark;
        return card3;
    }

    private FrameworkElement BuildSide()
    {
        var bar = _modeBar = Id(new SelectorBar(), "safe-mode");
        for (int i = 0; i < ModeNames.Length; i++)
        {
            var item = _modeItems[i] = Named(new SelectorBarItem { Text = ModeNames[i] }, "safe-mode-" + ModeNames[i].ToLowerInvariant(), ModeNames[i]);
            bar.Items.Add(item);
        }
        bar.SelectedItem = _modeItems[(int)_mode];
        bar.SelectionChanged += (sender, _) =>
        {
            int index = Array.IndexOf(_modeItems, sender.SelectedItem);
            if (index >= 0 && (SafeMode)index != _mode) SetMode((SafeMode)index);
        };

        _pullButton = Id(Primary("Pull the handle"), "safe-pull");
        _pullButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _pullButton.Click += (_, _) => Pull();
        _newButton = Id(Secondary("New safe"), "safe-new");
        _newButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _newButton.Click += (_, _) => NewSafe();

        var controls = CardBorder(Stack(12,
            Stack(4, H3("Mode"), bar, _modeHint),
            Columns(8, [-1, -1], _pullButton, _newButton),
            _status), 16);

        var legend = FeelLegend("safe");

        var how = Stack(6,
            Bullet("Turn right (clockwise) to the first number and feel the tumbler catch."),
            Bullet("Turn back, or hold still, to set wheel 1. Turn left to the second number and set it the same way."),
            Bullet("Turn right to the third number, then pull the handle."),
            Bullet("Go two numbers past and the tumbler drops out of its gate: come round again."));

        var tips = Stack(6,
            Bullet("Two fingers on the touchpad turn the dial. A mouse wheel moves one number a notch."),
            Bullet("Or drag the dial round, or click it and use the arrow keys (Page Up and Page Down move ten)."),
            Bullet("Turn the sound on: the tumbler sounds different too. Expert mode hides the numbers, so close your eyes."));

        // Only text scrolls here: the dial stays outside any ScrollViewer.
        var scroller = new ScrollViewer
        {
            Content = Stack(12,
                CardBorder(Stack(10, H3("What you feel"), legend), 16),
                CardBorder(Stack(6, H3("How to open it"), how), 16),
                CardBorder(Stack(6, H3("Try it"), tips), 16)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        return Rows(12, [0, -1], controls, scroller);
    }

    /// <summary>Where number <paramref name="n"/> sits on the dial face before it turns: counter-clockwise from twelve o'clock.</summary>
    private static double FaceAngle(double n) => -Math.PI / 2 - n * 2 * Math.PI / SafeModel.Numbers;

    private void DrawDial()
    {
        var c = _surface.Children;

        // The door around the dial: a steel ring with rivets, and the index mark at twelve o'clock.
        c.Add(Circle(Center, Center, 257, Gradient("353A4C", "15171F"), Hex("4B5066"), 2));
        for (int i = 0; i < 24; i++)
        {
            if (i == 18) continue;
            var p = Polar(Center, Center, i * Math.PI / 12, 247);
            c.Add(Circle(p.X, p.Y, 2.4, Hex("5E637C")));
        }

        // The dial turns as a whole: face, ticks, numbers, the target mark (Tutorial) and the knob with its finger bar.
        var dial = new Canvas { Width = Size, Height = Size, RenderTransform = _turn, IsHitTestVisible = false };
        dial.Children.Add(Circle(Center, Center, FaceRadius, Gradient("3D4155", "1F212D"), Hex("5A5F78"), 1.5));
        dial.Children.Add(Circle(Center, Center, 200, null, Hex("2B2E3D"), 1));
        for (int n = 0; n < SafeModel.Numbers; n++)
        {
            bool ten = n % 10 == 0, five = n % 5 == 0;
            dial.Children.Add(Spoke(Center, Center, FaceAngle(n), ten ? 204 : five ? 213 : 221, 232, ten ? 3 : five ? 2 : 1.2,
                ten ? Hex("ECEDF5") : five ? Hex("C3C6D6") : Hex("868AA2")));
        }
        for (int n = 0; n < SafeModel.Numbers; n += 10)
        {
            double a = FaceAngle(n);
            var p = Polar(Center, Center, a, 181);
            var label = Label(n.ToString(CultureInfo.InvariantCulture), p.X, p.Y, 22, Hex("F1F2F8"), 48, FontWeights.SemiBold);
            label.RenderTransform = new RotateTransform { Angle = a * 180 / Math.PI + 90, CenterX = 24, CenterY = 22 * 0.68 };
            _numerals.Children.Add(label);
        }
        dial.Children.Add(_numerals);
        dial.Children.Add(_targetDot);
        dial.Children.Add(Circle(Center, Center, KnobRadius, Gradient("50566C", "262937"), Hex("6C718A"), 2));
        for (int i = 0; i < 60; i++) dial.Children.Add(Spoke(Center, Center, i * Math.PI / 30, 104, 116, 2.4, Hex("1E2029")));
        dial.Children.Add(Circle(Center, Center, 98, Gradient("464B60", "2A2D3B"), Hex("5F6480"), 1));
        dial.Children.Add(Box(Center - 86, Center - 16, 172, 32, Gradient("6E7390", "33364A", diagonal: false), 16, Hex("7C819C"), 1));
        dial.Children.Add(Circle(Center, Center, 22, Gradient("9095AE", "454A60"), Hex("A0A5BE"), 1));
        c.Add(dial);

        // Light falls from the top left, so the sheen stays still while the dial turns.
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        foreach (var (alpha, offset) in new (byte, double)[] { (0x24, 0.08), (0, 0.42), (0, 0.72), (0x10, 0.94) })
            sheen.GradientStops.Add(new GradientStop { Color = ColorOf("FFFFFF", alpha), Offset = offset });
        c.Add(Set(Circle(Center, Center, FaceRadius, sheen), e => e.IsHitTestVisible = false));
        c.Add(Place(_openRing, Center - _openRing.Width / 2, Center - _openRing.Height / 2));

        var index = new Shapes.Polygon { Fill = Hex("F2C14E"), Stroke = Hex("15171F"), StrokeThickness = 1, IsHitTestVisible = false };
        index.Points.Add(new Point(Center - 12, 1));
        index.Points.Add(new Point(Center + 12, 1));
        index.Points.Add(new Point(Center, 27));
        c.Add(index);
        c.Add(Place(_indexGlow, Center - _indexGlow.Width / 2, 36 - _indexGlow.Height / 2));
        c.Add(Place(_openBadge, Center - _openBadge.Width / 2, Center - _openBadge.Height / 2));
        c.Add(_fingertip);
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        _dialHost?.Focus(FocusState.Pointer);
        var p = e.GetCurrentPoint(_surface).Position;
        double dx = p.X - Center, dy = p.Y - Center;
        if (dx * dx + dy * dy > FaceRadius * FaceRadius || !_surface.CapturePointer(e.Pointer)) return;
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
        var point = e.GetCurrentPoint(_surface);
        WheelBy(Services.WheelUnits(point), Services.IsNotch(point));
    }

    internal void PressAt(Point point)
    {
        _pointerAngle = Math.Atan2(point.Y - Center, point.X - Center);
        ShowFingertip(point);
        Services.WantFrames();
    }

    /// <summary>The hand moves round the dial: it turns by the angle swept round the spindle (slipping near the centre).</summary>
    internal void DragTo(Point point)
    {
        double dx = point.X - Center, dy = point.Y - Center;
        double angle = Math.Atan2(dy, dx), radius = Math.Sqrt(dx * dx + dy * dy);
        double swept = HapticMath.WrapAngle(angle - _pointerAngle) * Math.Min(1, radius / SlipRadius);
        _pointerAngle = angle;
        ShowFingertip(point);
        TurnBy(swept * 180 / Math.PI / DegreesPerNumber);
    }

    internal void Lift() => _fingertip.Visibility = Visibility.Collapsed;

    /// <summary>Two-finger scroll in wheel units (positive turns right). A mouse wheel notch is exactly one number.</summary>
    internal void WheelBy(double units, bool notch) => TurnBy(notch ? units / 120 : units / UnitsPerNumber);

    /// <summary>Arrow keys turn one number (right and up turn right); Page Up and Page Down turn ten.</summary>
    internal bool Key(VirtualKey key)
    {
        double numbers = key switch
        {
            VirtualKey.Right or VirtualKey.Up => 1,
            VirtualKey.Left or VirtualKey.Down => -1,
            VirtualKey.PageUp => 10,
            VirtualKey.PageDown => -10,
            _ => 0,
        };
        if (numbers == 0) return false;
        TurnBy(numbers);
        return true;
    }

    internal void TurnBy(double numbers)
    {
        if (numbers == 0 || double.IsNaN(numbers)) return;
        if (!_model.Open) _jammed = false;
        _model.Turn(numbers, Bus.Now);
        Render();
        Services.WantFrames();
    }

    internal void Pull()
    {
        _model.Pull(Bus.Now);
        Render();
        Services.WantFrames();
    }

    internal void NewSafe()
    {
        _model.Happened -= OnHappened;
        _model = NewModel(++_seed);
        _jammed = false;
        ResetPill();
        Render();
    }

    private void SetMode(SafeMode mode)
    {
        _mode = mode;
        _numerals.Visibility = mode == SafeMode.Expert ? Visibility.Collapsed : Visibility.Visible;
        _modeHint.Text = mode switch
        {
            SafeMode.Tutorial => "The combination and every hint are shown: learn what the tumbler feels like.",
            SafeMode.Guided => "Directions and progress are shown. Find the numbers by feel.",
            _ => "No numbers and no hints, and the pulse monitor won't say which pulse fired. Close your eyes.",
        };
        ResetPill();
        Render();
        Services.WantFrames();
    }

    private void ResetPill() =>
        SetPill(_feltPill, _mode == SafeMode.Expert ? "Eyes closed: feel for it" : "Turn the dial to feel the numbers", NightCard, NightMuted);

    private void ShowFingertip(Point point)
    {
        Place(_fingertip, point.X - _fingertip.Width / 2, point.Y - _fingertip.Height / 2);
        _fingertip.Visibility = _dragging ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnHappened(SafeEvent e, int value)
    {
        var mixer = Services.Mixer;
        switch (e)
        {
            case SafeEvent.Detent:
                mixer.Play(Services.TickSound, value % 10 == 0 ? 0.24f : value % 5 == 0 ? 0.16f : 0.1f);
                break;
            case SafeEvent.Tumbler:
                mixer.Play(Services.ClunkSound, 0.3f);
                break;
            case SafeEvent.WheelSet:
                mixer.Play(Services.ClunkSound, 0.55f);
                break;
            case SafeEvent.Opened:
                mixer.Play(Services.ClunkSound, 1f);
                _opened++;
                if (_model.StartedMs is { } started && _model.OpenedMs is { } opened) _bestSeconds = Math.Min(_bestSeconds, (opened - started) / 1000);
                break;
            case SafeEvent.Jammed:
                _jammed = true;
                mixer.Play(Services.ClunkSound, 0.8f);
                break;
        }
    }

    private void OnPulsed(HapticEvent e)
    {
        if (!e.Source.StartsWith("safe.", StringComparison.Ordinal) || !(e.Sent || e.Outcome == PulseOutcome.Muted)) return;
        bool tell = _mode != SafeMode.Expert;
        _flashMs = e.TimeMs;
        // In Expert every flash looks the same, or the glow would point at the tumbler.
        _flashStrength = !tell ? 0.5 : e.Waveform == Waveform.Step ? 0.4 : 1;
        _indexGlow.Fill = tell ? Wave(e.Waveform) : Hex("C3C6D6");
        if (e.Waveform == Waveform.Step || !tell) return;
        string what = e.Waveform switch
        {
            Waveform.Align => _mode == SafeMode.Tutorial ? $"the tumbler on {_model.Target:00}" : "a tumbler in its gate",
            Waveform.Grow => $"wheel {_model.WheelsSet} set",
            Waveform.Success => "the door opens",
            Waveform.Error => "the handle jams",
            _ => e.Source,
        };
        SetPill(_feltPill, $"{Waveforms.Info(e.Waveform).Name}: {what}", WaveTint(e.Waveform), Wave(e.Waveform));
    }

    internal override void Tick(double nowMs)
    {
        if (_model.Armed && !_model.Open)
        {
            int set = _model.WheelsSet;
            _model.Rest(nowMs);
            if (_model.WheelsSet != set) Render();
        }
        double age = nowMs - _flashMs;
        _indexGlow.Opacity = age < 300 ? _flashStrength * (1 - age / 300) : 0;
    }

    protected override void OnShown()
    {
        Render();
        Services.WantFrames();
    }

    protected override void OnHidden()
    {
        _dragging = false;
        Lift();
    }

    private void Render()
    {
        var m = _model;
        bool expert = _mode == SafeMode.Expert, tutorial = _mode == SafeMode.Tutorial;
        _turn.Angle = HapticMath.Mod(m.Dial * DegreesPerNumber, 360);
        SetText(StatValue(_number), expert ? "—" : m.Number.ToString("00", CultureInfo.InvariantCulture));
        SetText(StatValue(_wheels), m.Open ? "3 of 3" : expert ? "?" : $"{m.WheelsSet} of 3");
        SetText(StatValue(_direction), m.Open ? "—" : expert ? "?" : m.RequiredDirection > 0 ? "Right ↻" : "Left ↺");
        SetText(StatValue(_attempts), m.Attempts.ToString(CultureInfo.InvariantCulture));
        SetText(StatValue(_time), m.Open && m.StartedMs is { } s && m.OpenedMs is { } o ? $"{(o - s) / 1000:0.0} s" : "—");

        var target = Polar(Center, Center, FaceAngle(m.Target), 190);
        Place(_targetDot, target.X - _targetDot.Width / 2, target.Y - _targetDot.Height / 2);
        _targetDot.Visibility = tutorial && !m.Open ? Visibility.Visible : Visibility.Collapsed;
        _openRing.Visibility = _openBadge.Visibility = m.Open ? Visibility.Visible : Visibility.Collapsed;
        if (_pullButton is not null) _pullButton.IsEnabled = !m.Open;
        for (int i = 0; i < _slots.Length; i++)
            if (_slots[i] is { } slot) RenderSlot(slot, i);
        SetText(_status, Status());
    }

    private void RenderSlot(Slot slot, int i)
    {
        var m = _model;
        bool current = !m.Open && i == m.WheelsSet;
        SetText(slot.Value, m.Open || _mode == SafeMode.Tutorial ? m.Combination[i].ToString("00", CultureInfo.InvariantCulture) : "?");
        (string state, Brush border, Brush color) = 0 switch
        {
            _ when m.Open => ("Open", Wave(Waveform.Success), Wave(Waveform.Success)),
            _ when _mode == SafeMode.Expert => ("", NightLine, NightMuted),
            _ when i < m.WheelsSet => ("Set", Wave(Waveform.Success), Wave(Waveform.Success)),
            _ when current && m.Armed && _mode == SafeMode.Tutorial => ("In the gate", Wave(Waveform.Align), Wave(Waveform.Align)),
            _ when current && _mode == SafeMode.Tutorial => ($"Turn to {m.Target:00}", Accent, White),
            _ when current => ("Find it by feel", Accent, White),
            _ => ("Waiting", NightLine, NightMuted),
        };
        SetText(slot.State, state);
        slot.State.Foreground = color;
        slot.Card.BorderBrush = border;
    }

    private string Status()
    {
        var m = _model;
        var c = m.Combination;
        if (m.Open)
        {
            double seconds = m.StartedMs is { } s && m.OpenedMs is { } o ? (o - s) / 1000 : 0;
            string attempts = m.Attempts > 0 ? $", after {Plural(m.Attempts, "wrong pull")}" : "";
            string best = _opened > 1 ? $" Best this session: {_bestSeconds:0.0} s." : "";
            return $"Open in {seconds:0.0} s{attempts}. The combination was {c[0]:00} · {c[1]:00} · {c[2]:00}.{best} New safe for another.";
        }
        if (_jammed) return "The handle won't budge, so the wheels reset. Start again: turn right to the first number.";
        string turn = m.RequiredDirection > 0 ? "right (clockwise)" : "left (counter-clockwise)";
        int w = m.WheelsSet;
        return _mode switch
        {
            SafeMode.Expert => "Right, left, right, then pull the handle. No numbers and no hints: feel for each tumbler.",
            SafeMode.Tutorial when m.Armed && w < 2 => $"The tumbler is in its gate on {m.Target:00}. Turn back, or hold still, to set wheel {w + 1}.",
            SafeMode.Tutorial when m.Armed => $"The last tumbler is in its gate on {m.Target:00}. Pull the handle.",
            SafeMode.Tutorial when w == 0 => $"Turn {turn} to {m.Target:00} and feel the tumbler catch: a sharper click than the numbers around it.",
            SafeMode.Tutorial => $"Wheel {w} is set. Turn {turn} to {m.Target:00}.",
            _ when w == 0 => $"Turn {turn} and feel for the number where the tumbler catches: a sharper click than the rest.",
            _ when w == 1 => $"Wheel 1 is set. Turn {turn} and feel for the second tumbler.",
            _ => $"Wheel 2 is set. Turn {turn} to the last tumbler, then pull the handle.",
        };
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        var root = Root;
        smoke.Visible("dial.visible", _dialHost, root);
        smoke.Visible("mode.visible", _modeBar, root);
        smoke.Visible("pull.visible", _pullButton, root);
        smoke.Visible("new.visible", _newButton, root);
        smoke.Visible("wheels.visible", _slots[2].Card, root);
        var c = _model.Combination;

        // Two fingers on the touchpad, half a number a stroke, until just past the number.
        async Task DialTo(double target)
        {
            for (int guard = 0; guard < 2000 && !_model.Open && Math.Abs(target - _model.Dial) > 1e-9; guard++)
            {
                double step = Math.Sign(target - _model.Dial) * Math.Min(0.5, Math.Abs(target - _model.Dial));
                WheelBy(step * UnitsPerNumber, notch: false);
                await Smoke.Wait(16);
            }
        }
        double Past(int number, int direction)
        {
            double gap = HapticMath.Mod(direction * (number - _model.Dial), SafeModel.Numbers);
            if (gap < 0.6) gap += SafeModel.Numbers;
            return _model.Dial + direction * (gap + 0.25);
        }

        // A pull before dialing anything jams: Error, and the attempt counts.
        long mark = Bus.Mark;
        bool pulled = Smoke.Invoke(_pullButton!);
        await Smoke.Wait(80);
        smoke.Check("pull.jams", pulled && smoke.Count(mark, Waveform.Error, "safe.handle") == 1 && _model.Attempts == 1 && _status.Text.Contains("won't budge"), smoke.Summary(mark));

        // Wheel 1: right to the first number. A Step for every number on the way, firmer on fives and tens, then the tumbler.
        await Smoke.Wait(200);
        mark = Bus.Mark;
        await DialTo(Past(c[0], +1));
        var steps = smoke.Sent(mark).Where(e => e.Waveform == Waveform.Step && e.Source == "safe.dial").ToList();
        int tens = (c[0] - 1) / 10, fives = (c[0] - 1) / 5 - tens;
        smoke.Check("tumbler.1", _model.Armed && smoke.Count(mark, Waveform.Align, "safe.dial") == 1, $"{smoke.Summary(mark)} turning right to {c[0]:00}");
        smoke.Check("detents", steps.Count >= c[0] - 2, $"{steps.Count} Steps over {c[0] - 1} numbers");
        smoke.Check("detents.firmer", steps.Count(e => e.Requested >= 0.8) == tens && steps.Count(e => e.Requested is > 0.5 and < 0.8) == fives,
            $"{steps.Count(e => e.Requested >= 0.8)} firmest (expected {tens} tens), {steps.Count(e => e.Requested is > 0.5 and < 0.8)} firmer (expected {fives} fives)");
        smoke.Check("tutorial.gate", _slots[0].State.Text == "In the gate" && _status.Text.Contains("in its gate"), _status.Text);

        // Turning back sets it.
        mark = Bus.Mark;
        await DialTo(_model.Dial - 1);
        smoke.Check("wheel1.turn-back", _model.WheelsSet == 1 && smoke.Count(mark, Waveform.Grow, "safe.dial") == 1 && _slots[0].State.Text == "Set", smoke.Summary(mark));

        // Wheel 2: left to the second number, then hold still until it sets.
        mark = Bus.Mark;
        await DialTo(Past(c[1], -1));
        smoke.Check("tumbler.2", _model.Armed && smoke.Count(mark, Waveform.Align, "safe.dial") == 1, $"{smoke.Summary(mark)} turning left to {c[1]:00}");
        mark = Bus.Mark;
        await Smoke.Wait(SafeModel.DwellMs + 300);
        smoke.Check("wheel2.rest", _model.WheelsSet == 2 && smoke.Count(mark, Waveform.Grow, "safe.wheel") == 1, smoke.Summary(mark));

        // Wheel 3: right to the last number, and the handle opens the door.
        mark = Bus.Mark;
        await DialTo(Past(c[2], +1));
        smoke.Check("tumbler.3", _model.Armed && smoke.Count(mark, Waveform.Align, "safe.dial") == 1, $"{smoke.Summary(mark)} turning right to {c[2]:00}");
        mark = Bus.Mark;
        Smoke.Invoke(_pullButton!);
        await Smoke.Wait(80);
        smoke.Check("door.opens", _model.Open && smoke.Count(mark, Waveform.Success, "safe.handle") == 1, smoke.Summary(mark));
        smoke.Check("door.shown", _openRing.Visibility == Visibility.Visible && StatValue(_time).Text.EndsWith(" s", StringComparison.Ordinal) && !_pullButton!.IsEnabled,
            $"{StatValue(_time).Text}: {_status.Text}");
        mark = Bus.Mark;
        TurnBy(5);
        await Smoke.Wait(40);
        smoke.Check("door.quiet", smoke.Sent(mark).Count == 0, "an open safe's dial is quiet");
        await smoke.CaptureAsync(Tag);

        // A new safe has a new combination, with the wheels and the attempts cleared.
        Smoke.Invoke(_newButton!);
        await Smoke.Wait(60);
        smoke.Check("new.safe", !_model.Open && _model.WheelsSet == 0 && _model.Attempts == 0 && _model.Dial == 0 && !_model.Combination.SequenceEqual(c) && _pullButton!.IsEnabled,
            string.Join(" · ", _model.Combination.Select(n => n.ToString("00", CultureInfo.InvariantCulture))));

        // Modes, picked through UI Automation.
        bool guided = Smoke.Select(_modeItems[1]);
        await Smoke.Wait(60);
        smoke.Check("mode.guided", guided && _mode == SafeMode.Guided && _slots[0].Value.Text == "?" && _numerals.Visibility == Visibility.Visible && _targetDot.Visibility == Visibility.Collapsed,
            $"wheel 1 shows \"{_slots[0].Value.Text}\": {_status.Text}");
        bool expert = Smoke.Select(_modeItems[2]);
        await Smoke.Wait(60);
        smoke.Check("mode.expert", expert && HidesPulses && _numerals.Visibility == Visibility.Collapsed && StatValue(_number).Text == "—" && _slots[0].State.Text == "",
            _modeHint.Text);

        // Arrow keys turn a number each (no injected input: the handler is called as the key event would).
        mark = Bus.Mark;
        for (int i = 0; i < 3; i++)
        {
            Key(VirtualKey.Right);
            await Smoke.Wait(30);
        }
        Key(VirtualKey.Left);
        await Smoke.Wait(30);
        smoke.Check("keys.turn", Math.Abs(_model.Dial - 2) < 1e-9 && smoke.Count(mark, Waveform.Step, "safe.dial") >= 3, $"dial at {_model.Dial:0.##}; {smoke.Summary(mark)}");
        smoke.Check("expert.glow", _indexGlow.Fill is SolidColorBrush { Color: var glow } && glow == ColorOf("C3C6D6"), "every flash is the same neutral grey in Expert");

        Smoke.Select(_modeItems[0]);
        await Smoke.Wait(60);
        smoke.Check("mode.tutorial", _mode == SafeMode.Tutorial && !HidesPulses && _targetDot.Visibility == Visibility.Visible
            && _slots[0].Value.Text == _model.Combination[0].ToString("00", CultureInfo.InvariantCulture), _status.Text);

        // A mouse wheel notch is one number; a drag round the dial turns it with the hand.
        double dial = _model.Dial;
        WheelBy(120, notch: true);
        smoke.Check("wheel.notch", Math.Abs(_model.Dial - dial - 1) < 1e-9, $"a notch turned the dial {_model.Dial - dial:0.###}");
        await Smoke.Wait(40);
        mark = Bus.Mark;
        dial = _model.Dial;
        double angle = -Math.PI / 2;
        PressAt(Polar(Center, Center, angle, 200));
        for (int i = 0; i < 12; i++)
        {
            angle += DegreesPerNumber * Math.PI / 180;
            DragTo(Polar(Center, Center, angle, 200));
            await Smoke.Wait(30);
        }
        Lift();
        smoke.Check("drag.turns", Math.Abs(_model.Dial - dial - 12) < 1e-6 && smoke.Count(mark, Waveform.Step, "safe.dial") >= 10,
            $"{_model.Dial - dial:0.###} numbers for 43.2° of drag; {smoke.Summary(mark)}");
        NewSafe();
    }
}
