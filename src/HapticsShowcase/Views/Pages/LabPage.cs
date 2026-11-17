using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// The Haptics lab: feel each waveform on its own (glide across the tiles, or press Play), set the intensity a page asks for, fire
/// a rhythm to feel where a cooldown holds pulses back, try the continuous and pen waveforms, and read what Windows reports about
/// the device. Every number on it comes from the bus or the device as it happens.
/// </summary>
internal sealed class LabPage(Services services) : ShowcasePage(services)
{
    private static readonly Waveform[] Pulses = [.. Waveforms.Pulses];
    private static readonly Waveform[] Continuous = Waveforms.All.Where(w => w.Kind == WaveformKind.Continuous).Select(w => w.Waveform).ToArray();

    private readonly Dictionary<Waveform, Button> _play = [];
    private readonly Dictionary<Waveform, Button> _hold = [];
    private readonly Dictionary<Waveform, double> _lastAt = [];
    private readonly TextBlock _last = Id(Body("Glide across the tiles or press Play: what happened to each pulse shows here."), "lab-last");
    private readonly TextBlock _intensityLine = Id(Small(""), "lab-intensity-line");
    private readonly TextBlock _rhythmResult = Id(Body("Fire a rhythm to see how many pulses get through."), "lab-rhythm-result");
    private readonly TextBlock _holdResult = Id(Small("Nothing played yet."), "lab-hold-result");
    private static readonly string[] DiagnosticLabels = ["Windows API", "Device", "Intensity", "Waveforms", "Warm-up", "Device calls", "Bus", "Held back", "Status", "Last error"];
    private readonly Grid _diagnostics = Id(new Grid { ColumnSpacing = 18, RowSpacing = 6 }, "lab-diagnostics");
    private readonly TextBlock[] _diagnosticValues = new TextBlock[DiagnosticLabels.Length];
    private string _diagnosticsText = "";
    private Slider _intensity = null!, _count = null!, _gap = null!, _duration = null!;
    private ComboBox _rhythmWave = null!;
    private FrameworkElement _lastCard = null!, _reports = null!;
    private Button _fire = null!, _stop = null!, _warmUp = null!;

    private Waveform _rhythmWaveform;
    private int _rhythmTotal, _rhythmFired, _rhythmSent, _rhythmHeld;
    private double _rhythmStart, _rhythmGapMs, _holdingUntil;
    private bool _rhythmRunning;

    internal override string Tag => "lab";

    internal override bool WantsFrames => _rhythmRunning;

    protected override FrameworkElement Build()
    {
        var header = Stack(6,
            Eyebrow("Haptics lab"),
            H1("Feel each pulse on its own"),
            Set(Body(
                "Every prototype is built from these pulses. Glide the pointer across the tiles with a finger on the touchpad and each " +
                "one plays as you enter it; Play repeats one. The first five are the ones every haptic touchpad and mouse must play; the " +
                "rest are optional, and a device that lacks one plays its fallback. Then push the timing rules and see what they hold back, and why."),
                t => { t.MaxWidth = 860; t.HorizontalAlignment = HorizontalAlignment.Left; }));

        var tiles = new AdaptiveGrid(180, 5, 12).With(Pulses.Select(Tile).ToArray());
        tiles.PointerEntered += (_, _) => Services.WarmUp();
        _lastCard = CardBorder(Lead(12, GlyphTile(PageGlyph("lab"), 14), Stack(2, Eyebrow("Last pulse"), _last)), 16);
        _reports = new AdaptiveGrid(420, 2).With(DiagnosticsCard(), RestraintCard());

        var content = Stack(24,
            header,
            tiles,
            _lastCard,
            new AdaptiveGrid(420, 2).With(IntensityCard(), RhythmCard()),
            ContinuousCard(),
            _reports);

        WhileShown(500, () =>
        {
            RefreshIntensity();
            RefreshDiagnostics();
        });
        RefreshIntensity();
        RefreshDiagnostics();
        return Page(content);
    }

    protected override void OnHidden()
    {
        _rhythmRunning = false;
        if (Services.Now < _holdingUntil)
        {
            Services.Haptics.Stop();
            _holdingUntil = 0;
        }
    }

    private static string Key(Waveform waveform) => Waveforms.Info(waveform).Name.Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();

    private static Slider MakeSlider(string id, string name, double minimum, double maximum, double step, double value) =>
        Named(new Slider
        {
            Minimum = minimum,
            Maximum = maximum,
            StepFrequency = step,
            SmallChange = step,
            LargeChange = step * 4,
            Value = value,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        }, id, name);

    private Border Tile(Waveform waveform)
    {
        var info = Waveforms.Info(waveform);
        var play = Named(Secondary("Play"), "lab-play-" + Key(waveform), "Play " + info.Name);
        play.HorizontalAlignment = HorizontalAlignment.Stretch;
        play.Click += (_, _) => Feel(waveform, "lab.play");
        _play[waveform] = play;
        var tile = Named(CardBorder(Rows(8, [0, -1, 0],
            Stack(8,
                WaveChip(waveform),
                Text(info.Feel, 14, Ink, FontWeights.SemiBold),
                Small(info.UseFor),
                Small($"Cooldown\u00A0{HapticBus.CooldownMs(waveform):0}\u00A0ms · priority\u00A0{info.Priority}" +
                      (info.Optional ? $" · optional, else\u00A0{Waveforms.Info(info.Fallback).Name}" : ""), AccentDeep)),
            new Border(),
            play), 14), "lab-tile-" + Key(waveform), info.Name);
        tile.PointerEntered += (_, _) => Feel(waveform, "lab.hover");
        return tile;
    }

    private Border IntensityCard()
    {
        _intensity = MakeSlider("lab-intensity", "Requested intensity", 10, 100, 5, 100);
        _intensity.ValueChanged += (_, _) => RefreshIntensity();
        return CardBorder(Stack(10,
            H3("Intensity"),
            Small("What a page asks for, from a faint texture grain to a full-strength event. The Strength slider at the bottom scales " +
                  "every request, with a floor so its low end stays perceptible."),
            _intensity,
            _intensityLine));
    }

    private Border RhythmCard()
    {
        _rhythmWave = Named(new ComboBox { Header = "Waveform", MinWidth = 150 }, "lab-rhythm-waveform", "Rhythm waveform");
        foreach (var w in Pulses) _rhythmWave.Items.Add(Waveforms.Info(w).Name);
        _rhythmWave.SelectedIndex = Array.IndexOf(Pulses, Waveform.Collide);
        _count = MakeSlider("lab-rhythm-count", "Pulses in the rhythm", 2, 8, 1, 4);
        _gap = MakeSlider("lab-rhythm-gap", "Gap between pulses", 20, 400, 10, 30);
        _count.ValueChanged += (_, _) => _count.Header = $"Pulses: {_count.Value:0}";
        _gap.ValueChanged += (_, _) => _gap.Header = $"Gap: {_gap.Value:0} ms";
        _count.Header = $"Pulses: {_count.Value:0}";
        _gap.Header = $"Gap: {_gap.Value:0} ms";
        _fire = Named(Primary("Fire"), "lab-rhythm-fire", "Fire the rhythm");
        _fire.Click += (_, _) => FireRhythm();
        _fire.VerticalAlignment = VerticalAlignment.Bottom;
        return CardBorder(Stack(10,
            H3("Rhythm"),
            Small("Fire one waveform several times in a row. Closer than its cooldown, the bus holds pulses back: they'd blur into one."),
            Columns(14, [150, -1, -1, 0], _rhythmWave, _count, _gap, _fire),
            _rhythmResult));
    }

    private Border ContinuousCard()
    {
        _duration = MakeSlider("lab-duration", "How long to hold", 100, 2000, 100, 600);
        _duration.ValueChanged += (_, _) => _duration.Header = $"Hold for {_duration.Value:0} ms";
        _duration.Header = $"Hold for {_duration.Value:0} ms";
        _duration.Width = 400;
        _duration.HorizontalAlignment = HorizontalAlignment.Left;
        var buttons = new List<UIElement>();
        foreach (var w in Continuous)
        {
            var info = Waveforms.Info(w);
            var button = Named(Secondary(info.Name), "lab-hold-" + Key(w), "Hold " + info.Name);
            button.Click += (_, _) => Hold(w);
            _hold[w] = button;
            buttons.Add(button);
        }
        _stop = Named(Secondary("Stop"), "lab-stop", "Stop haptic feedback");
        _stop.Click += (_, _) =>
        {
            Services.Haptics.Stop();
            _holdingUntil = 0;
            _holdResult.Text = "Stopped.";
        };
        buttons.Add(_stop);
        return CardBorder(Stack(10,
            H3("Continuous and pen waveforms"),
            Small("These play straight on the device for a set time, outside the bus, so they don't show on the monitor. The pen " +
                  "textures are for a haptic pen on the screen; many touchpads don't implement them, and Windows says so. An error here " +
                  "is logged without switching haptics off."),
            _duration,
            Wrap(8, buttons),
            _holdResult));
    }

    private Border DiagnosticsCard()
    {
        _warmUp = Named(Secondary("Warm up"), "lab-warmup", "Warm up the haptic device");
        _warmUp.Click += (_, _) =>
        {
            Services.WarmUp();
            RefreshDiagnostics();
        };
        _diagnostics.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _diagnostics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < DiagnosticLabels.Length; i++)
        {
            _diagnostics.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = Text(DiagnosticLabels[i], 12, Muted, FontWeights.SemiBold);
            var value = _diagnosticValues[i] = Small("", Ink);
            Grid.SetRow(label, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            _diagnostics.Children.Add(label);
            _diagnostics.Children.Add(value);
        }
        return CardBorder(Stack(10,
            Trail(12, H3("What Windows reports"), _warmUp),
            Small("Live from InputHapticsManager and the bus, every half second."),
            _diagnostics));
    }

    private Border RestraintCard()
    {
        string cooldowns = string.Join(" · ", Pulses.Select(w => $"{Waveforms.Info(w).Name} {HapticBus.CooldownMs(w):0}"));
        string priorities = string.Join(" > ", Pulses.GroupBy(w => Waveforms.Info(w).Priority).OrderByDescending(g => g.Key)
            .Select(g => string.Join(" = ", g.Select(w => Waveforms.Info(w).Name))));
        double floor = HapticBus.StrengthFloor;
        return CardBorder(Stack(12,
            H3("Restraint, by the numbers"),
            Small("Read from the bus's code, not typed in: change a rule and this card changes with it."),
            Rule("Textures and detents", $"At least {Bus.TextureGapMs:0} ms apart (at most {1000 / Bus.TextureGapMs:0} a second), and {Bus.EventQuietMs:0} ms of quiet after an event so it's felt on its own."),
            Rule("Cooldowns (ms)", cooldowns + ". The same event again inside its cooldown is held back."),
            Rule("One pulse per input", $"When one input could fire several, only the most important plays: {priorities}."),
            Rule("Strength", $"Sent at ({floor:P0} + {1 - floor:P0} × Strength) × requested, never below {HapticBus.MinIntensity:P0}, so the slider's low end is still felt.")));
    }

    private static StackPanel Rule(string label, string text) => Stack(2, Text(label, 12, Muted, FontWeights.SemiBold), Small(text, Ink));

    private HapticEvent Feel(Waveform waveform, string source)
    {
        var e = Bus.Pulse(waveform, _intensity.Value / 100.0, PulseKind.Event, source);
        string name = Waveforms.Info(waveform).Name;
        double cooldown = HapticBus.CooldownMs(waveform);
        string what = e.Outcome switch
        {
            PulseOutcome.Delivered => "felt: the device accepted it" + (Services.Haptics.IntensitySupported == false ? " (at its own strength: no intensity support)" : ""),
            PulseOutcome.NotDelivered => Services.Haptics.Available
                ? "sent, but no device took it. Windows plays pulses on the haptic device that last gave input, so use the touchpad here"
                : "shown, not felt: " + Services.Haptics.Describe().TrimEnd('.'),
            PulseOutcome.Muted => "muted: the Haptics switch at the bottom is off",
            PulseOutcome.Cooldown => _lastAt.TryGetValue(waveform, out double at)
                ? $"held back: {name} played {e.TimeMs - at:0} ms ago, inside its {cooldown:0} ms cooldown"
                : $"held back: inside {name}'s {cooldown:0} ms cooldown",
            _ => "held back by the timing rules",
        };
        if (e.Sent || e.Outcome == PulseOutcome.Muted) _lastAt[waveform] = e.TimeMs;
        _last.Text = $"{name} at {e.Intensity:P0}: {what}.";
        return e;
    }

    private void FireRhythm()
    {
        int index = Math.Max(0, _rhythmWave.SelectedIndex);
        _rhythmWaveform = Pulses[Math.Min(index, Pulses.Length - 1)];
        _rhythmTotal = (int)Math.Round(_count.Value);
        _rhythmGapMs = _gap.Value;
        _rhythmFired = _rhythmSent = _rhythmHeld = 0;
        _rhythmStart = Services.Now;
        _rhythmRunning = true;
        _rhythmResult.Text = $"Firing {_rhythmTotal} × {Waveforms.Info(_rhythmWaveform).Name}, {_rhythmGapMs:0} ms apart…";
        FireNext();
        Services.WantFrames();
    }

    // Driven by the frame loop: each pulse goes out on the first frame at or after its time.
    internal override void Tick(double nowMs)
    {
        if (!_rhythmRunning) return;
        while (_rhythmFired < _rhythmTotal && nowMs >= _rhythmStart + _rhythmFired * _rhythmGapMs) FireNext();
    }

    private void FireNext()
    {
        var e = Bus.Pulse(_rhythmWaveform, _intensity.Value / 100.0, PulseKind.Event, "lab.rhythm");
        _rhythmFired++;
        if (e.Sent || e.Outcome == PulseOutcome.Muted) _rhythmSent++;
        else _rhythmHeld++;
        if (_rhythmFired < _rhythmTotal) return;

        _rhythmRunning = false;
        string name = Waveforms.Info(_rhythmWaveform).Name;
        double cooldown = HapticBus.CooldownMs(_rhythmWaveform);
        _rhythmResult.Text = _rhythmHeld == 0
            ? $"{_rhythmTotal} asked, all {_rhythmSent} sent: {_rhythmGapMs:0} ms apart is no closer than {name}'s {cooldown:0} ms cooldown, so each one is felt on its own."
            : $"{_rhythmTotal} asked, {_rhythmSent} sent, {_rhythmHeld} held back: {name}'s cooldown is {cooldown:0} ms, so pulses " +
              $"{_rhythmGapMs:0} ms apart would blur into one. Widen the gap past {cooldown:0} ms to feel every one.";
    }

    private void Hold(Waveform waveform)
    {
        var info = Waveforms.Info(waveform);
        var haptics = Services.Haptics;
        if (!Bus.Enabled)
        {
            _holdResult.Text = $"{info.Name}: muted, the Haptics switch at the bottom is off.";
            return;
        }
        if (!haptics.Available)
        {
            _holdResult.Text = $"{info.Name}: not played. {haptics.Describe()}";
            return;
        }
        int errors = haptics.OptionalErrors;
        double intensity = Bus.Scale(_intensity.Value / 100.0);
        var duration = TimeSpan.FromMilliseconds(_duration.Value);
        bool accepted = haptics.SendForDuration(waveform, intensity, duration);
        if (accepted) _holdingUntil = Services.Now + duration.TotalMilliseconds;
        _holdResult.Text = accepted
            ? $"{info.Name} for {duration.TotalMilliseconds:0} ms at {intensity:P0}: accepted by the device."
            : haptics.OptionalErrors > errors
                ? $"{info.Name}: Windows raised an error ({haptics.LastError}). It's logged, and haptics stay on."
                : $"{info.Name}: not played. The device refused it: it may not implement this waveform, or it's had no input lately.";
    }

    private void RefreshIntensity()
    {
        double requested = _intensity.Value / 100.0;
        double factor = HapticBus.StrengthFloor + (1 - HapticBus.StrengthFloor) * Math.Clamp(Bus.Strength, 0, 1);
        _intensity.Header = $"Requested: {requested:P0}";
        _intensityLine.Text = $"{requested:P0} requested × {factor:P0} for Strength {Bus.Strength:P0} = sent at {Bus.Scale(requested):P0}" +
            (Services.Haptics.IntensitySupported == false ? ". This device plays every pulse at its own strength." : ".");
    }

    private void RefreshDiagnostics()
    {
        var h = Services.Haptics;
        var s = Bus.Stats;
        string Yes(bool value) => value ? "yes" : "no";
        string warmUp = !h.DevicePresent ? "not needed: no haptic device to wake"
            : !h.Available ? "stopped: haptics are off after an error"
            : h.WarmedUp ? $"answered after {h.WarmUpAttempts} of {InputHapticsOutput.WarmUpLimit} tries"
            : h.WarmUpAttempts >= InputHapticsOutput.WarmUpLimit ? $"no answer in {InputHapticsOutput.WarmUpLimit} tries; tries again on the next touch"
            : h.WarmUpAttempts > 0 ? $"trying ({h.WarmUpAttempts} of {InputHapticsOutput.WarmUpLimit})"
            : "not started yet";
        _warmUp.IsEnabled = h.Available;
        int offered = Enum.GetValues<PulseOutcome>().Sum(s.Count);
        string[] values =
        [
            $"InputHapticsManager {(h.ApiPresent ? "present" : "missing")}, supported: {Yes(h.Supported)}",
            $"present: {Yes(h.DevicePresent)}, last used: {h.DeviceName.ToLowerInvariant()}",
            h.IntensitySupported is { } supported
                ? (supported ? "supported" : "not supported: the device plays its own strength")
                : "unknown until a haptic device gives input",
            h.DescribeWaveforms(),
            warmUp,
            $"{h.Attempts:N0} made, {h.Accepted:N0} accepted, {h.Refused:N0} refused, {h.Exceptions:N0} errors"
                + (h.OptionalErrors > 0 ? $", {h.OptionalErrors:N0} from continuous waveforms" : ""),
            $"{offered:N0} offered, {s.Sent:N0} sent, {s.Delivered:N0} felt, {s.Count(PulseOutcome.Muted):N0} muted",
            $"{s.Count(PulseOutcome.Cooldown):N0} cooldown, {s.Count(PulseOutcome.RateLimited):N0} too soon, {s.Count(PulseOutcome.Suppressed):N0} after an event",
            h.Describe(),
            h.LastError ?? "none",
        ];
        for (int i = 0; i < values.Length; i++)
            if (!string.Equals(_diagnosticValues[i].Text, values[i], StringComparison.Ordinal)) _diagnosticValues[i].Text = values[i];
        _diagnosticsText = string.Join('\n', DiagnosticLabels.Select((label, i) => $"{label}: {values[i]}"));
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        // Every tile's Play button pulses its own waveform, once.
        long mark = Bus.Mark;
        int invoked = 0;
        foreach (var w in Pulses)
        {
            if (Smoke.Invoke(_play[w])) invoked++;
            await Smoke.Wait(40);
        }
        var wrong = Pulses.Where(w => smoke.Count(mark, w, "lab.play") != 1).Select(w => w.ToString()).ToList();
        smoke.Check("play.all", invoked == Pulses.Length && wrong.Count == 0,
            wrong.Count == 0 ? $"{Pulses.Length} waveforms, one pulse each: {smoke.Summary(mark)}" : "not exactly once: " + string.Join(", ", wrong));

        // Hovering Align twice quickly: the second is inside its cooldown and the page says so; after the cooldown it plays again.
        await Smoke.Wait(350);
        var first = Feel(Waveform.Align, "lab.hover");
        var second = Feel(Waveform.Align, "lab.hover");
        string explained = _last.Text;
        double cooldown = HapticBus.CooldownMs(Waveform.Align);
        await Smoke.Wait(cooldown + 40);
        var third = Feel(Waveform.Align, "lab.hover");
        smoke.Check("hover.cooldown", first.Sent && second.Outcome == PulseOutcome.Cooldown && explained.Contains($"{cooldown:0} ms cooldown", StringComparison.Ordinal) && third.Sent,
            $"{first.Outcome}, then {second.Outcome} (\"{explained}\"), then {third.Outcome} after {cooldown + 40:0} ms");

        // Intensity: a 40% request goes out at 40% scaled by the Strength slider, and the line says the same number.
        bool set = Smoke.SetValue(_intensity, 40);
        await Smoke.Wait(60);
        mark = Bus.Mark;
        Smoke.Invoke(_play[Waveform.Step]);
        await Smoke.Wait(60);
        var step = Bus.Since(mark).LastOrDefault(e => e.Source == "lab.play");
        string expected = $"sent at {Bus.Scale(0.4):P0}";
        smoke.Check("intensity", set && step.Waveform == Waveform.Step && Math.Abs(step.Requested - 0.4) < 1e-9
            && Math.Abs(step.Intensity - Bus.Scale(0.4)) < 1e-9 && _intensityLine.Text.Contains(expected, StringComparison.Ordinal),
            $"requested {step.Requested:0.00}, sent {step.Intensity:0.00}: \"{_intensityLine.Text}\"");
        Smoke.SetValue(_intensity, 100);

        // Rhythm: four Collides 150 ms apart all get through; 30 ms apart, its 90 ms cooldown holds some back.
        _rhythmWave.SelectedIndex = Array.IndexOf(Pulses, Waveform.Collide);
        foreach (var (gap, name, all) in new[] { (150.0, "rhythm.spaced", true), (30.0, "rhythm.tight", false) })
        {
            Smoke.SetValue(_count, 4);
            Smoke.SetValue(_gap, gap);
            await Smoke.Wait(HapticBus.CooldownMs(Waveform.Collide) + 60);
            mark = Bus.Mark;
            bool fired = Smoke.Invoke(_fire);
            await Smoke.Wait(3 * gap + 400);
            int sent = smoke.Count(mark, Waveform.Collide, "lab.rhythm");
            int held = Bus.Since(mark).Count(e => e.Source == "lab.rhythm" && e.Outcome == PulseOutcome.Cooldown);
            bool shape = all ? sent == 4 && held == 0 : sent >= 1 && held >= 1 && sent + held == 4;
            smoke.Check(name, fired && !_rhythmRunning && shape && _rhythmSent == sent && _rhythmHeld == held,
                $"{gap:0} ms apart: {sent} sent, {held} held back. \"{_rhythmResult.Text}\"");
        }

        // A continuous waveform never switches haptics off, whatever the device makes of it.
        ScrollTo(_lastCard);
        await Smoke.Wait(250);
        await smoke.CaptureAsync("lab-controls");
        Smoke.SetValue(_duration, _duration.Minimum);
        int exceptions = Services.Haptics.Exceptions;
        bool available = Services.Haptics.Available;
        bool holding = Smoke.Invoke(_hold[Waveform.BuzzContinuous]);
        await Smoke.Wait(150);
        string result = _holdResult.Text;
        Smoke.Invoke(_stop);
        smoke.Check("continuous", holding && Services.Haptics.Exceptions == exceptions && Services.Haptics.Available == available
            && result.StartsWith("Buzz", StringComparison.Ordinal), result);
        Smoke.SetValue(_duration, 600);

        RefreshDiagnostics();
        smoke.Check("diagnostics", _diagnosticsText.Contains($"{Bus.Stats.Sent:N0} sent", StringComparison.Ordinal)
            && _diagnosticsText.Contains(Services.Haptics.Describe(), StringComparison.Ordinal)
            && _diagnosticValues.All(v => v.ActualHeight > 0), _diagnosticsText.Split('\n')[0]);
        ScrollTo(_reports);
        await Smoke.Wait(250);
        await smoke.CaptureAsync("lab-diagnostics");
        ScrollToTop();
        await Smoke.Wait(150);
        Feel(Waveform.Align, "lab.hover");
    }
}
