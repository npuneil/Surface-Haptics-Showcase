using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.System;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Draw;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Commercial prototype 1, Feel the Finding: reading a CT stack in which an AI model has flagged nodules. Two fingers on the
/// touchpad scroll the slices: each arrives with a Step while reading slowly, a flagged slab announces itself with a Grow, and a
/// finding's center slice (its largest cross-section) lands with a sharp Align at any speed, so the reader's eyes stay on the
/// anatomy and the image needs no overlays. Dragging the image sets window and level, with an Align on each standard preset. The
/// challenge hides the marks and records landing on the findings by feel and by eye. Synthetic data, not for clinical use.
/// </summary>
internal sealed class RadiologyPage : ShowcasePage
{
    private const double ImageSize = 512, Gap = 14, StripW = 28;
    // The slice cursor overhangs the strip by 4 DIP each side, so the canvas leaves room for it.
    private const double StripX = ImageSize + Gap, CanvasW = StripX + StripW + 4, CanvasH = ImageSize;
    private const double DipPerPixel = ImageSize / ScanVolume.Size;
    private const double SliceH = CanvasH / ScanVolume.SliceCount;
    /// <summary>Two-finger scroll in wheel units a slice; a mouse wheel notch (120) is one slice.</summary>
    private const double UnitsPerSlice = 20;
    private const double WidthPerDip = 5, LevelPerDip = 2.5;
    private const int LastSlice = ScanVolume.SliceCount - 1, StartSlice = 30;

    private static readonly SolidColorBrush Flag = Brush(0xFF, 0xC8, 0x3D);
    private static readonly SolidColorBrush FlagBand = Brush(0xFF, 0xC8, 0x3D, 0x55);
    private static readonly SolidColorBrush Annotation = Brush(0xC9, 0xCC, 0xDD);
    private static readonly SolidColorBrush Neutral = Brush(0x9A, 0x9C, 0xAE);

    private readonly ScanVolume _volume = new();
    private readonly ScanNavigator _nav;
    private readonly WindowLeveler _leveler;
    private readonly ScanChallenge _challenge;
    private readonly Canvas _surface = new() { Width = CanvasW, Height = CanvasH, Background = Transparent };
    private readonly Image _image = new() { Width = ImageSize, Height = ImageSize, Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly WriteableBitmap _bitmap = new(ScanVolume.Size, ScanVolume.Size);
    private readonly byte[] _pixels = new byte[ScanVolume.Size * ScanVolume.Size * 4];
    private readonly Canvas _flags = new() { IsHitTestVisible = false };
    private readonly Shapes.Rectangle _cursor = new() { Width = StripW + 8, Height = 4, RadiusX = 2, RadiusY = 2, Fill = White, IsHitTestVisible = false };
    private readonly List<(Shapes.Ellipse Ring, TextBlock Label)> _marks = [];
    private readonly TextBlock _sliceText = Corner(TextAlignment.Right);
    private readonly TextBlock _zText = Corner(TextAlignment.Right);
    private readonly TextBlock _windowText = Corner(TextAlignment.Left);
    private readonly Border _feltPill = Id(Pill("", NightCard, NightMuted), "scan-felt");
    private readonly StackPanel _sliceStat = Stat("", "slice of " + ScanVolume.SliceCount, "scan-slice", White);
    private readonly StackPanel _speedStat = Stat("0", "slices a second", "scan-speed", White);
    private readonly StackPanel _centersStat = Stat("", "centers felt", "scan-centers", White);
    private readonly Button[] _presetButtons = new Button[WindowPreset.All.Count];
    private readonly List<Button> _trayButtons = [];
    private readonly HashSet<int> _centersFelt = [];
    private readonly List<double> _renders = [];
    private readonly Task _warm;
    private double _warmMs;
    private readonly TextBlock _challengeStatus = Id(Small("Press Feel it or Eyes only to start a round."), "scan-challenge-status");
    private readonly TextBlock _feltResult = Id(Small(""), "scan-felt-result");
    private readonly TextBlock _eyesResult = Id(Small(""), "scan-eyes-result");
    private ContentControl? _host;
    private Grid? _tray;
    private ToggleSwitch? _marksToggle;
    private Button? _feltButton, _eyesButton, _markButton;
    private Drag _drag;
    private Point _dragLast;
    private bool _imageDirty = true;
    private int _fromSlice = StartSlice;
    private double _lastScrollMs = double.NegativeInfinity;
    private double _flashMs = double.NegativeInfinity;

    private enum Drag { None, Strip, Window }

    internal RadiologyPage(Services services) : base(services)
    {
        _nav = new ScanNavigator(Bus, _volume, StartSlice);
        _leveler = new WindowLeveler(Bus);
        _challenge = new ScanChallenge(_volume);
        _nav.SliceChanged += _ =>
        {
            _imageDirty = true;
            Services.WantFrames();
        };
        Bus.Pulsed += OnPulsed;
        // Slices are made on first use; make them all now, off the UI thread, so a fast flick never waits for one.
        _warm = Task.Run(() =>
        {
            long start = Stopwatch.GetTimestamp();
            Parallel.For(0, ScanVolume.SliceCount, z => _volume.Slice(z));
            _warmMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        });
    }

    internal override string Tag => "radiology";

    /// <summary>During a challenge round the monitor mustn't say which pulse fired: an Align on screen would give the center away.</summary>
    internal override bool HidesPulses => _challenge.Running;

    internal override bool WantsFrames => _imageDirty || Bus.Now - _lastScrollMs < 300 || Bus.Now - _flashMs < 400;

    protected override FrameworkElement Build()
    {
        var body = Columns(20, [-1, 340], BuildViewer(), BuildSide());
        var stage = Stage("Commercial · prototype 1", "Feel the Finding",
            "Read a CT stack with two fingers on the touchpad. Each slice clicks past while you read slowly, the AI's flagged findings " +
            "announce themselves as you enter them, and every nodule's center slice lands with a sharp click, so your eyes never leave the anatomy.",
            body);
        ShowIdle();
        ShowResults();
        RenderImage();
        UpdateStats();
        return stage;
    }

    private static TextBlock Corner(TextAlignment alignment) =>
        Set(Text("", 11, Annotation), t => { t.TextAlignment = alignment; t.Width = 220; t.IsHitTestVisible = false; });

    private FrameworkElement BuildViewer()
    {
        _image.Source = _bitmap;
        _surface.Children.Add(_image);
        _surface.Children.Add(Place(Stack(0, Text("SYNTHETIC CHEST CT", 11, Annotation, FontWeights.SemiBold), Text("Not patient data · not for clinical use", 11, Annotation)), 10, 8));
        _surface.Children.Add(Place(Stack(0, _sliceText, _zText), ImageSize - 230, 8));
        _surface.Children.Add(Place(_windowText, 10, ImageSize - 24));
        var scale = Corner(TextAlignment.Right);
        scale.Text = $"{ScanVolume.SliceMm.ToString(CultureInfo.InvariantCulture)} mm slices · {ScanVolume.PixelMm.ToString(CultureInfo.InvariantCulture)} mm pixels";
        _surface.Children.Add(Place(scale, ImageSize - 230, ImageSize - 24));
        foreach (var f in _volume.Findings)
        {
            var ring = new Shapes.Ellipse
            {
                Stroke = Flag,
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            var label = Set(Text($"AI {f.Id} · {f.DiameterMm.ToString("0.0", CultureInfo.InvariantCulture)} mm", 11, Flag, FontWeights.SemiBold), t =>
            {
                t.IsHitTestVisible = false;
                t.Visibility = Visibility.Collapsed;
            });
            _surface.Children.Add(ring);
            _surface.Children.Add(label);
            _marks.Add((ring, label));
        }

        // The stack at a glance: a strip with a tick every 10 slices, the AI's flags (hidden in the challenge) and where you are.
        _surface.Children.Add(Box(StripX, 0, StripW, CanvasH, NightCard, 6, NightLine, 1));
        for (int s = 10; s < ScanVolume.SliceCount; s += 10) _surface.Children.Add(Box(StripX + 1, SliceTop(s), 6, 1, NightMuted));
        foreach (var f in _volume.Findings)
        {
            _flags.Children.Add(Box(StripX + 4, SliceTop(f.FirstSlice), StripW - 8, SliceTop(f.LastSlice + 1) - SliceTop(f.FirstSlice), FlagBand, 3));
            _flags.Children.Add(Box(StripX + 2, SliceTop(f.CenterSlice) + SliceH / 2 - 1, StripW - 4, 2, Flag));
        }
        _surface.Children.Add(_flags);
        _surface.Children.Add(_cursor);

        var host = _host = Named(new ContentControl
        {
            Content = new Viewbox { Child = _surface, Stretch = Stretch.Uniform },
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        }, "scan-viewer", "CT viewer: two-finger scroll or arrow keys move through the slices; drag for window and level");
        host.KeyDown += (_, e) => e.Handled = Key(e.Key);
        _surface.PointerEntered += (_, _) => Services.WarmUp();
        _surface.PointerPressed += OnPressed;
        _surface.PointerMoved += OnMoved;
        _surface.PointerReleased += (_, e) => EndDrag(e.Pointer);
        _surface.PointerCanceled += (_, e) => EndDrag(e.Pointer);
        _surface.PointerCaptureLost += (_, e) => EndDrag(e.Pointer);
        _surface.PointerWheelChanged += OnWheel;

        var tray = new FrameworkElement[_volume.Findings.Count];
        for (int i = 0; i < tray.Length; i++)
        {
            var f = _volume.Findings[i];
            var button = Named(new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 7, 12, 8),
                CornerRadius = new CornerRadius(8),
                Content = Stack(1,
                    Set(Text($"{f.Id} · {f.Label}", 13, White, FontWeights.SemiBold), t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }),
                    Set(Text($"{f.Location} · {f.DiameterMm.ToString("0.0", CultureInfo.InvariantCulture)} mm · slice {f.CenterSlice + 1}", 11.5, NightMuted),
                        t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; })),
            }, $"scan-finding-{f.Id}", $"Go to finding {f.Id}: {f.Label}, {f.Location}");
            button.Click += (_, _) => GoTo(f);
            _trayButtons.Add(button);
            tray[i] = button;
        }
        _tray = Columns(10, [-1, -1, -1], tray);

        var hud = Trail(16, Columns(14, [-1, -1, -1], _sliceStat, _speedStat, _centersStat), _feltPill);
        var card = CardBorder(Rows(12, [0, -1, 0], hud, host, _tray), 18, Night, NightLine);
        card.RequestedTheme = ElementTheme.Dark;
        return card;
    }

    private FrameworkElement BuildSide()
    {
        for (int i = 0; i < WindowPreset.All.Count; i++)
        {
            var preset = WindowPreset.All[i];
            var button = _presetButtons[i] = Named(Secondary(preset.Name), "scan-preset-" + preset.Name.ToLowerInvariant(), preset.Name + " window");
            button.Padding = new Thickness(12, 6, 12, 7);
            button.Click += (_, _) => ApplyPreset(preset);
        }
        _marksToggle = Toggle("scan-marks", "AI marks on the image", false, "Shown", "Hidden");
        _marksToggle.Toggled += (_, _) => UpdateOverlay();

        _feltButton = Id(Primary("Feel it"), "scan-start-felt");
        _feltButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _feltButton.Click += (_, _) => StartRound(felt: true);
        _eyesButton = Id(Secondary("Eyes only"), "scan-start-eyes");
        _eyesButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _eyesButton.Click += (_, _) => StartRound(felt: false);
        _markButton = Id(Primary("Mark this slice"), "scan-mark");
        _markButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _markButton.IsEnabled = false;
        _markButton.Click += (_, _) => Mark();

        var reading = CardBorder(Stack(12, Stack(6, H3("Window"), Row(8, _presetButtons)), _marksToggle), 16);

        var challenge = CardBorder(Stack(10,
            Stack(4, H3("Challenge: marks off"), Small("Stop on each nodule's center slice with the marks and flags hidden: once feeling the flags, once by eye alone.")),
            Columns(8, [-1, -1], _feltButton, _eyesButton),
            _markButton,
            _challengeStatus,
            Stack(2, _feltResult, _eyesResult)), 16);

        var legend = FeelLegend("radiology");

        var why = Stack(6,
            Bullet("The AI's findings are felt, not drawn over the image, so nothing covers the anatomy."),
            Bullet($"Flick faster than {ScanNavigator.FastSlicesPerSecond:0} slices a second and the slice clicks drop away, but every finding's center still lands with an Align."),
            Bullet("Window and level click into the standard presets, so there's no need to look at the numbers."));

        var tips = Stack(6,
            Bullet("Two fingers on the touchpad scroll the slices. A mouse wheel moves one a notch; arrow keys and Page Up and Page Down work too."),
            Bullet("Click and drag the image: left and right set the window, up and down the level."),
            Bullet("Drag the strip on the right to scrub the stack. The yellow bands are the AI's flags."),
            Bullet("Synthetic data built from simple shapes: not patient data, and not for clinical use."));

        // Only buttons and text scroll here: the viewer stays outside any ScrollViewer.
        return new ScrollViewer
        {
            Content = Stack(12, reading, challenge,
                CardBorder(Stack(10, H3("What you feel"), legend), 16),
                CardBorder(Stack(6, H3("Why it matters"), why), 16),
                CardBorder(Stack(6, H3("Try it"), tips), 16)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }

    private static double SliceTop(int slice) => slice * SliceH;

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        var point = e.GetCurrentPoint(_surface);
        WheelBy(Services.WheelUnits(point), Services.IsNotch(point));
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        _host?.Focus(FocusState.Pointer);
        var p = e.GetCurrentPoint(_surface).Position;
        if (!_surface.CapturePointer(e.Pointer)) return;
        _drag = p.X >= StripX - 8 ? Drag.Strip : Drag.Window;
        _dragLast = p;
        if (_drag == Drag.Strip) ScrubTo(p.Y);
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_drag == Drag.None) return;
        var p = e.GetCurrentPoint(_surface).Position;
        if (_drag == Drag.Strip) ScrubTo(p.Y);
        else WindowBy(p.X - _dragLast.X, p.Y - _dragLast.Y);
        _dragLast = p;
        e.Handled = true;
    }

    private void EndDrag(Pointer pointer)
    {
        if (_drag == Drag.None) return;
        _drag = Drag.None;
        _surface.ReleasePointerCapture(pointer);
    }

    /// <summary>Two-finger scroll in wheel units (positive is forward, to the next slice).</summary>
    internal void WheelBy(double units, bool notch) => ScrollBy(notch ? units / 120 : units / UnitsPerSlice);

    internal void ScrollBy(double slices)
    {
        if (slices == 0 || double.IsNaN(slices)) return;
        _fromSlice = _nav.Slice;
        _nav.ScrollBy(slices, Bus.Now);
        Scrolled();
    }

    /// <summary>Dragging the strip: the slice under the pointer (past either end pushes against it).</summary>
    internal void ScrubTo(double y)
    {
        _fromSlice = _nav.Slice;
        _nav.ScrollTo(y / SliceH - 0.5, Bus.Now);
        Scrolled();
    }

    private void Scrolled()
    {
        _lastScrollMs = Bus.Now;
        Services.WantFrames();
    }

    /// <summary>Dragging the image: right widens the window, down raises the level.</summary>
    internal void WindowBy(double dx, double dy)
    {
        _leveler.Adjust(dx * WidthPerDip, dy * LevelPerDip);
        _imageDirty = true;
        Services.WantFrames();
    }

    internal void ApplyPreset(WindowPreset preset)
    {
        _leveler.Apply(preset);
        RenderImage();
    }

    internal void GoTo(Finding finding)
    {
        _nav.JumpTo(finding.CenterSlice);
        RenderImage();
        _host?.Focus(FocusState.Programmatic);
    }

    /// <summary>Up and Down move a slice, Page Up and Page Down ten, Home and End jump to the ends; Enter marks in a challenge.</summary>
    internal bool Key(VirtualKey key)
    {
        switch (key)
        {
            case VirtualKey.Up: ScrollBy(-1); return true;
            case VirtualKey.Down: ScrollBy(1); return true;
            case VirtualKey.PageUp: ScrollBy(-10); return true;
            case VirtualKey.PageDown: ScrollBy(10); return true;
            case VirtualKey.Home: _nav.JumpTo(0); return true;
            case VirtualKey.End: _nav.JumpTo(LastSlice); return true;
            case VirtualKey.Enter when _challenge.Running: Mark(); return true;
            default: return false;
        }
    }

    internal void StartRound(bool felt)
    {
        if (_challenge.Running) _challenge.Cancel();
        int round = _challenge.Rounds.Count + 1;
        var (target, start) = _challenge.Start(felt, Bus.Now);
        _nav.Haptics = felt;
        _nav.JumpTo(start);
        _markButton!.IsEnabled = true;
        SetTray(false);
        _challengeStatus.Text = $"Round {round}, {(felt ? "felt" : "eyes only")}: stop on the center slice of the {target.Label.ToLowerInvariant()} in the " +
            $"{target.Location.ToLowerInvariant()}, then Mark (or press Enter). {(felt ? "Feel for its flag." : "Haptics are off.")}";
        SetPill(_feltPill, felt ? "Challenge: feel for it" : "Challenge: eyes only", NightCard, NightMuted);
        RenderImage();
        UpdateStats();
        _host?.Focus(FocusState.Programmatic);
    }

    internal void Mark()
    {
        if (!_challenge.Running) return;
        var round = _challenge.Mark(_nav.Slice, Bus.Now);
        _nav.Haptics = true;
        _markButton!.IsEnabled = false;
        SetTray(true);
        var target = _volume.Findings.First(f => f.Id == round.FindingId);
        string landed = round.Error == 0
            ? "on the center slice"
            : $"{Plural(round.Error, "slice")} ({(round.Error * ScanVolume.SliceMm).ToString("0.0", CultureInfo.InvariantCulture)} mm) from the center";
        _challengeStatus.Text = $"Round {round.Round}, {(round.HapticsOn ? "felt" : "eyes only")}: {landed}, in {round.Seconds.ToString("0.0", CultureInfo.InvariantCulture)} s. " +
            $"The {target.Label.ToLowerInvariant()} is centered on slice {target.CenterSlice + 1}.";
        ShowIdle();
        ShowResults();
        RenderImage();
        UpdateStats();
        if (round.Error == 0) Bus.Pulse(Waveform.Success, 1.0, PulseKind.Event, "scan.challenge");
    }

    private void SetTray(bool on)
    {
        if (_tray is null) return;
        _tray.Opacity = on ? 1 : 0;
        _tray.IsHitTestVisible = on;
        foreach (var button in _trayButtons) button.IsEnabled = on;
    }

    private void ShowIdle() => SetPill(_feltPill, "Scroll the slices to feel the flags", NightCard, NightMuted);

    private void ShowResults()
    {
        _feltResult.Text = Result("Felt", _challenge.Summary(true));
        _eyesResult.Text = Result("Eyes only", _challenge.Summary(false));
    }

    private static string Result(string name, (int Count, double MeanError, double ExactRate, double MeanSeconds) s) => s.Count == 0
        ? $"{name}: no rounds yet"
        : $"{name}: {(int)Math.Round(s.ExactRate * s.Count)} of {Plural(s.Count, "round")} on the center, " +
          $"{s.MeanError.ToString("0.0", CultureInfo.InvariantCulture)} slices off on average, {s.MeanSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s each";

    private void OnPulsed(HapticEvent e)
    {
        if (!e.Source.StartsWith("scan.", StringComparison.Ordinal) || !(e.Sent || e.Outcome == PulseOutcome.Muted)) return;
        _flashMs = e.TimeMs;
        bool hidden = HidesPulses;
        _cursor.Fill = hidden ? Neutral : Wave(e.Waveform);
        var crossed = e.Source == "scan.scroll" && e.Waveform == Waveform.Align ? CenterCrossed() : null;
        if (crossed is not null && !_challenge.Running && _centersFelt.Add(crossed.Id)) UpdateStats();
        Services.WantFrames();
        if (hidden) return;
        var here = _nav.CurrentFinding;
        string what = (e.Source, e.Waveform) switch
        {
            ("scan.window", _) => $"the {_leveler.Preset?.Name ?? "preset"} window",
            ("scan.challenge", _) => "on the center slice",
            (_, Waveform.Align) => crossed is null ? "a finding's center" : $"the center of finding {crossed.Id}",
            (_, Waveform.Grow) => here is null ? "entering a flag" : $"entering finding {here.Id}'s flag",
            (_, Waveform.Collide) => _nav.Slice == 0 ? "the first slice" : "the last slice",
            _ => here is null ? "a slice" : $"a slice in finding {here.Id}'s flag",
        };
        SetPill(_feltPill, $"{Waveforms.Info(e.Waveform).Name}: {what}", WaveTint(e.Waveform), Wave(e.Waveform));
    }

    /// <summary>The finding whose center slice the last scroll arrived on or passed.</summary>
    private Finding? CenterCrossed()
    {
        int lo = Math.Min(_fromSlice, _nav.Slice), hi = Math.Max(_fromSlice, _nav.Slice);
        return _volume.Findings.FirstOrDefault(f => f.CenterSlice >= lo && f.CenterSlice <= hi);
    }

    internal override void Tick(double nowMs)
    {
        if (_imageDirty) RenderImage();
        if (nowMs - _flashMs > 250 && !ReferenceEquals(_cursor.Fill, White)) _cursor.Fill = White;
        UpdateStats();
    }

    protected override void OnShown()
    {
        if (_imageDirty) RenderImage();
        UpdateStats();
    }

    protected override void OnHidden()
    {
        _drag = Drag.None;
        if (!_challenge.Running) return;
        _challenge.Cancel();
        _nav.Haptics = true;
        _markButton!.IsEnabled = false;
        SetTray(true);
        _challengeStatus.Text = "Round cancelled when you left the page. Press Feel it or Eyes only to start another.";
        ShowIdle();
        UpdateOverlay();
    }

    private void RenderImage()
    {
        _imageDirty = false;
        var hu = _volume.Slice(_nav.Slice);
        long start = Stopwatch.GetTimestamp();
        ScanVolume.Window(hu, _pixels, _leveler.Width, _leveler.Level);
        _pixels.CopyTo(0, _bitmap.PixelBuffer, 0, _pixels.Length);
        _bitmap.Invalidate();
        _renders.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        UpdateOverlay();
    }

    private void UpdateOverlay()
    {
        int slice = _nav.Slice;
        Place(_cursor, StripX - 4, SliceTop(slice) + SliceH / 2 - 2);
        bool marks = _marksToggle?.IsOn == true && !_challenge.Running;
        for (int i = 0; i < _marks.Count; i++)
        {
            var f = _volume.Findings[i];
            var (ring, label) = _marks[i];
            bool show = marks && f.Contains(slice);
            ring.Visibility = label.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) continue;
            double r = Math.Max(f.RadiusAt(slice), 1.5) * DipPerPixel + 7, cx = f.X * DipPerPixel, cy = f.Y * DipPerPixel;
            ring.Width = ring.Height = 2 * r;
            Place(ring, cx - r, cy - r);
            Place(label, cx + r + 5, cy - 8);
        }
        _flags.Visibility = _challenge.Running ? Visibility.Collapsed : Visibility.Visible;
        var preset = _leveler.Preset;
        SetText(_sliceText, $"Slice {slice + 1} / {ScanVolume.SliceCount}");
        SetText(_zText, $"z {(slice * ScanVolume.SliceMm).ToString("0.0", CultureInfo.InvariantCulture)} mm");
        SetText(_windowText, $"W {Hu(_leveler.Width)}  L {Hu(_leveler.Level)}{(preset is null ? "" : "  " + preset.Name)}");
        SetText(StatValue(_sliceStat), (slice + 1).ToString(CultureInfo.InvariantCulture));
        for (int i = 0; i < _presetButtons.Length; i++)
        {
            if (_presetButtons[i] is not { } button) continue;
            bool on = WindowPreset.All[i] == preset;
            button.BorderBrush = on ? Accent : Line;
            button.Background = on ? AccentTint : Card;
        }
    }

    private void UpdateStats()
    {
        double speed = Bus.Now - _lastScrollMs < 250 ? _nav.Speed : 0;
        SetText(StatValue(_speedStat), speed.ToString("0", CultureInfo.InvariantCulture));
        SetText(StatValue(_centersStat), _challenge.Running ? "—" : $"{_centersFelt.Count} of {_volume.Findings.Count}");
    }

    private static string Hu(double value) =>
        value < 0 ? "−" + (-value).ToString("0", CultureInfo.InvariantCulture) : value.ToString("0", CultureInfo.InvariantCulture);

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    /// <summary>Distinct grays in the shown image, and the share that's black.</summary>
    private (int Grays, double Black) Histogram()
    {
        var seen = new HashSet<byte>();
        int black = 0;
        for (int i = 0; i < _pixels.Length; i += 4)
        {
            seen.Add(_pixels[i]);
            if (_pixels[i] == 0) black++;
        }
        return (seen.Count, black / (_pixels.Length / 4.0));
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        var root = Root;
        smoke.Visible("viewer.visible", _host, root);
        smoke.Visible("presets.visible", _presetButtons[1], root);
        smoke.Visible("tray.visible", _trayButtons[^1], root);
        smoke.Visible("challenge.visible", _feltButton, root);
        await _warm;
        smoke.Check("volume.cached", _warm.IsCompletedSuccessfully, $"all {ScanVolume.SliceCount} slices made off the UI thread in {_warmMs:0} ms");
        RenderImage();
        var (grays, black) = Histogram();
        smoke.Check("scan.rendered", grays >= 64 && black < 0.05, $"slice {_nav.Slice + 1} in the lung window: {grays} grays, {black:0%} black");

        async Task Scroll(int slices, double units, double gapMs)
        {
            for (int i = 0; i < slices; i++)
            {
                WheelBy(units, notch: false);
                await Smoke.Wait(gapMs);
            }
        }

        // Reading slowly (about 12 slices a second) through finding 1: a Step a slice, firmer inside the flag, a Grow entering
        // it and an Align on its center slice.
        _nav.JumpTo(30);
        await Smoke.Wait(300);
        long mark = Bus.Mark;
        await Scroll(15, UnitsPerSlice, 80);
        var slow = smoke.Sent(mark).Where(e => e.Source == "scan.scroll").ToList();
        string sequence = string.Join(" ", slow.Select(e => e.Waveform));
        smoke.Check("scroll.slow", sequence == "Step Step Step Step Step Grow Step Align Step Step Step Step Step Step Step" && _nav.Slice == 45,
            $"slice 31 → {_nav.Slice + 1}: {sequence}");
        int firm = slow.Count(e => e.Waveform == Waveform.Step && e.Requested > 0.4);
        smoke.Check("scroll.flagged", firm == 3 && _centersFelt.Contains(1), $"{firm} firmer Steps inside the flag (slices 38, 40, 41); finding 1's center felt");

        // A flick down the whole stack: the slice clicks drop away, but all three centers land, and nothing else.
        _nav.JumpTo(0);
        await Smoke.Wait(300);
        mark = Bus.Mark;
        int glided = _nav.StepsGlided;
        await Scroll(39, 3 * UnitsPerSlice, 16);
        var fast = smoke.Sent(mark).Where(e => e.Source == "scan.scroll").ToList();
        double flickSpeed = _nav.Speed;
        smoke.Check("scroll.flick", fast.Count(e => e.Waveform == Waveform.Align) == 3 && fast.All(e => e.Waveform != Waveform.Grow)
            && _nav.StepsGlided - glided >= 100 && _centersFelt.Count == 3 && StatValue(_centersStat).Text == "3 of 3",
            $"slice 1 → {_nav.Slice + 1} at {flickSpeed:0} slices a second: {smoke.Summary(mark)}; {_nav.StepsGlided - glided} slices glided");

        // Pushing past the last slice: one Collide per push.
        mark = Bus.Mark;
        await Scroll(4, UnitsPerSlice, 40);
        smoke.Check("scroll.end", smoke.Count(mark, Waveform.Collide, "scan.scroll") == 1 && _nav.Slice == LastSlice,
            $"four pushes forward from slice 118: {smoke.Summary(mark)}, on slice {_nav.Slice + 1}");

        // Keys: Home jumps without a pulse, and each arrow is a slice.
        Key(VirtualKey.Home);
        await Smoke.Wait(300);
        mark = Bus.Mark;
        for (int i = 0; i < 3; i++)
        {
            Key(VirtualKey.Down);
            await Smoke.Wait(90);
        }
        smoke.Check("keys.scroll", _nav.Slice == 3 && smoke.Count(mark, Waveform.Step, "scan.scroll") == 3, $"Home, then Down ×3: slice {_nav.Slice + 1}; {smoke.Summary(mark)}");
        int before = _nav.Slice;
        WheelBy(120, notch: true);
        smoke.Check("wheel.notch", _nav.Slice == before + 1, $"a notch moved slice {before + 1} → {_nav.Slice + 1}");

        // Window presets: the mediastinal window turns the lungs black.
        Smoke.Invoke(_presetButtons[1]);
        await Smoke.Wait(60);
        (_, black) = Histogram();
        smoke.Check("window.preset", _leveler.Preset?.Name == "Mediastinum" && black > 0.3 && _windowText.Text.EndsWith("Mediastinum", StringComparison.Ordinal)
            && _presetButtons[1].BorderBrush == Accent, $"{_windowText.Text}: {black:0%} of the image black (air and lung)");

        // Dragging the image from Lung toward Bone: an Align as it lands on the preset.
        Smoke.Invoke(_presetButtons[0]);
        await Smoke.Wait(60);
        mark = Bus.Mark;
        for (int i = 0; i < 40; i++)
        {
            WindowBy(2.5, 9);
            await Smoke.Wait(16);
        }
        smoke.Check("window.drag", _leveler.Preset?.Name == "Bone" && smoke.Count(mark, Waveform.Align, "scan.window") == 1,
            $"a 100 × 360 DIP drag from Lung: W {Hu(_leveler.Width)} L {Hu(_leveler.Level)}, {smoke.Summary(mark)}");
        ApplyPreset(WindowPreset.All[0]);

        // The AI's marks, then a slow read into finding 1 for the screenshot.
        bool toggled = Smoke.Toggle(_marksToggle!);
        _nav.JumpTo(33);
        await Smoke.Wait(300);
        await Scroll(5, UnitsPerSlice, 80);
        var ring = _marks[0].Ring;
        smoke.Check("marks.shown", toggled && _nav.Slice == 38 && ring.Visibility == Visibility.Visible && _marks[1].Ring.Visibility == Visibility.Collapsed,
            $"slice {_nav.Slice + 1}: AI 1 ringed, {ring.Width:0} DIP across");
        await Smoke.Wait(350);
        await smoke.CaptureAsync(Tag);

        // Challenge, felt: the marks and flags hide; scroll slowly toward the nodule and stop at the Align.
        Smoke.Invoke(_feltButton!);
        await Smoke.Wait(60);
        var target = _challenge.Target;
        int start = _nav.Slice;
        smoke.Check("challenge.start", target is not null && _challenge.HapticsOn && HidesPulses && _flags.Visibility == Visibility.Collapsed
            && _marks.All(m => m.Ring.Visibility == Visibility.Collapsed) && !_trayButtons[0].IsEnabled && Math.Abs(start - target.CenterSlice) >= 25,
            $"from slice {start + 1}: {_challengeStatus.Text}");
        if (target is null) return;
        // The way there may cross another finding's center: a reader feels each Align, glances at the image, and marks only
        // on the nodule asked for.
        await Smoke.Wait(300);
        mark = Bus.Mark;
        int dir = Math.Sign(target.CenterSlice - start);
        int aligns = 0;
        for (int i = 0; i < ScanVolume.SliceCount; i++)
        {
            long step = Bus.Mark;
            WheelBy(dir * UnitsPerSlice, notch: false);
            await Smoke.Wait(80);
            if (smoke.Count(step, Waveform.Align, "scan.scroll") == 0) continue;
            aligns++;
            if (_nav.CurrentFinding?.Id == target.Id) break;
        }
        string felt = $"{smoke.Summary(mark)} ({Plural(aligns, "center")} felt on the way)";
        long marked = Bus.Mark;
        Smoke.Invoke(_markButton!);
        await Smoke.Wait(60);
        var round = _challenge.Rounds[^1];
        smoke.Check("challenge.felt", round.HapticsOn && round.Error == 0 && smoke.Count(marked, Waveform.Success, "scan.challenge") == 1 && !HidesPulses && _trayButtons[0].IsEnabled,
            $"stopped at the Align after {felt}: {_challengeStatus.Text}");

        // Challenge, eyes only: no pulses at all while scrolling; Enter marks, and a miss is measured in slices.
        Smoke.Invoke(_eyesButton!);
        await Smoke.Wait(60);
        target = _challenge.Target!;
        start = _nav.Slice;
        mark = Bus.Mark;
        await Scroll(10, Math.Sign(target.CenterSlice - start) * UnitsPerSlice, 30);
        bool silent = smoke.Sent(mark).Count == 0 && !_nav.Haptics;
        int landedOn = _nav.Slice;
        bool entered = Key(VirtualKey.Enter);
        round = _challenge.Rounds[^1];
        smoke.Check("challenge.eyes", silent && entered && !round.HapticsOn && round.Error == Math.Abs(landedOn - target.CenterSlice) && _nav.Haptics && !_challenge.Running,
            $"10 slices with haptics off: {smoke.Summary(mark)}; {_challengeStatus.Text}");
        smoke.Check("challenge.results", _feltResult.Text.StartsWith("Felt: 1 of 1 round on the center", StringComparison.Ordinal) && _eyesResult.Text.StartsWith("Eyes only: ", StringComparison.Ordinal)
            && !_eyesResult.Text.Contains("no rounds", StringComparison.Ordinal), $"{_feltResult.Text} | {_eyesResult.Text}");

        // The findings tray jumps straight to a center, silently.
        mark = Bus.Mark;
        Smoke.Invoke(_trayButtons[1]);
        await Smoke.Wait(60);
        smoke.Check("tray.jump", _nav.Slice == _volume.Findings[1].CenterSlice && _nav.CurrentFinding?.Id == 2 && smoke.Sent(mark).Count == 0
            && _marks[1].Ring.Visibility == Visibility.Visible, $"finding 2 → slice {_nav.Slice + 1}; {smoke.Summary(mark)}");

        var renders = Smoke.Timings(_renders.Skip(1));
        smoke.Check("render.fast", renders.Count > 0 && renders.P95 <= 8,
            $"a slice through its window in {renders.Mean:0.00} ms on average, 95% within {renders.P95:0.00} ms (budget 8), {renders.Max:0.00} ms at most over {renders.Count} renders");
    }
}
