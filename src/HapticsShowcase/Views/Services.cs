using Microsoft.UI.Xaml;

namespace HapticsShowcase.App.Views;

/// <summary>What every page shares: the haptic bus and the Windows device behind it, the audio, navigation and the frame loop.</summary>
internal sealed class Services : IDisposable
{
    internal Services(AppOptions options)
    {
        Options = options;
        Haptics = new InputHapticsOutput(options.SimulateNoDevice);
        Bus = new HapticBus(Haptics, () => Clock.NowMs);
        Mixer = new Mixer { Muted = options.Smoke };
        Audio = new AudioEngine(Mixer);
    }

    internal AppOptions Options { get; }

    internal InputHapticsOutput Haptics { get; }

    internal HapticBus Bus { get; }

    internal Mixer Mixer { get; }

    internal AudioEngine Audio { get; }

    internal float[] TickSound { get; } = Synth.Tick();

    internal float[] ClunkSound { get; } = Synth.Clunk();

    /// <summary>The DJ decks' records (deck A, then B), synthesized in the background from launch so the page opens without a wait.</summary>
    internal Task<Record[]> DjTracks { get; } = Task.WhenAll(Task.Run(Tracks.BrassTacks), Task.Run(Tracks.NeonHit));

    /// <summary>Raised when a page needs the frame loop running (input arrived, something started moving).</summary>
    internal event Action? FramesWanted;

    /// <summary>Raised when the window loses focus: keys held down now will come up somewhere else, so let go of what they hold.</summary>
    internal event Action? Deactivated;

    /// <summary>Raised to open another page by its tag.</summary>
    internal event Action<string>? NavigateRequested;

    /// <summary>Raised when the pointer reaches a haptic surface: input is about to arrive, so warm the device up.</summary>
    internal event Action? WarmUpRequested;

    internal static double Now => Clock.NowMs;

    internal void WantFrames() => FramesWanted?.Invoke();

    internal void Navigate(string tag) => NavigateRequested?.Invoke(tag);

    internal void WarmUp() => WarmUpRequested?.Invoke();

    internal void Deactivate() => Deactivated?.Invoke();

    /// <summary>Wheel units, positive meaning "forward" (scroll down, or right): a mouse notch is 120.</summary>
    internal static double WheelUnits(Microsoft.UI.Input.PointerPoint point)
    {
        int delta = point.Properties.MouseWheelDelta;
        return point.Properties.IsHorizontalMouseWheel ? delta : -delta;
    }

    /// <summary>A mouse wheel moves in whole notches of 120; a precision touchpad scrolls in small, uneven steps.</summary>
    internal static bool IsNotch(Microsoft.UI.Input.PointerPoint point) => point.Properties.MouseWheelDelta % 120 == 0;

    public void Dispose()
    {
        Audio.Dispose();
        Bus.Stop();
    }
}

/// <summary>
/// One page of the showcase. Built on first visit and kept, so a page's state survives navigating away. Pages with haptic surfaces
/// never sit in a ScrollViewer: its touchpad panning would swallow the two-finger input they feel.
/// </summary>
internal abstract class ShowcasePage(Services services)
{
    private readonly List<Microsoft.UI.Dispatching.DispatcherQueueTimer> _timers = [];
    private FrameworkElement? _root;

    protected Services Services { get; } = services;

    protected HapticBus Bus => Services.Bus;

    internal abstract string Tag { get; }

    internal FrameworkElement Root => _root ??= Build();

    internal bool IsBuilt => _root is not null;

    internal bool IsShown { get; private set; }

    protected abstract FrameworkElement Build();

    /// <summary>True while the page needs every frame (something moving). The loop stops when no page or the monitor needs it.</summary>
    internal virtual bool WantsFrames => false;

    /// <summary>True while the page is in a mode where seeing the pulses would give the answer away: the monitor then shows that pulses fired, not which.</summary>
    internal virtual bool HidesPulses => false;

    internal virtual void Tick(double nowMs) { }

    internal void Show()
    {
        IsShown = true;
        foreach (var timer in _timers) timer.Start();
        OnShown();
    }

    internal void Hide()
    {
        IsShown = false;
        foreach (var timer in _timers) timer.Stop();
        OnHidden();
    }

    /// <summary>Runs <paramref name="tick"/> every <paramref name="ms"/> milliseconds while the page is shown: pages are kept when
    /// you navigate away, so their timers pause instead of running in the background.</summary>
    protected void WhileShown(double ms, Action tick)
    {
        var timer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(ms);
        timer.IsRepeating = true;
        timer.Tick += (_, _) =>
        {
            try { tick(); }
            catch (Exception exception) { AppPaths.LogError($"{Tag} timer", exception); }
        };
        _timers.Add(timer);
        if (IsShown) timer.Start();
    }

    protected virtual void OnShown() { }

    /// <summary>Leaving the page: stop anything audible or moving.</summary>
    protected virtual void OnHidden() { }

    /// <summary>Scrolls a scrolling page, without animation, so the target's top sits <paramref name="above"/> DIP below the top of the view.</summary>
    protected void ScrollTo(FrameworkElement target, double above = 24)
    {
        if (Root is not Microsoft.UI.Xaml.Controls.ScrollViewer scroller) return;
        double y = target.TransformToVisual(scroller).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
        scroller.ChangeView(null, Math.Max(0, scroller.VerticalOffset + y - above), null, true);
    }

    protected void ScrollToTop() => (Root as Microsoft.UI.Xaml.Controls.ScrollViewer)?.ChangeView(null, 0, null, true);

    /// <summary>--smoke: drives the page through its own handlers and checks what it pulsed.</summary>
    internal virtual Task SmokeAsync(Smoke smoke) => Task.CompletedTask;
}

/// <summary>The checks a --smoke run collects, and helpers to drive controls and read the bus's log of what was pulsed.</summary>
internal sealed class Smoke(HapticBus bus, Func<string, Task> capture)
{
    private readonly List<(string Page, string Name, bool Passed, string Detail)> _checks = [];
    private readonly List<(string Page, string Name, string Detail)> _notes = [];

    internal string Page { get; set; } = "";

    internal HapticBus Bus { get; } = bus;

    internal int Passed => _checks.Count(c => c.Passed);

    internal int Failed => _checks.Count(c => !c.Passed);

    internal IReadOnlyList<(string Page, string Name, bool Passed, string Detail)> Checks => _checks;

    internal IReadOnlyList<(string Page, string Name, string Detail)> Notes => _notes;

    /// <summary>Screenshots already taken, by name.</summary>
    internal HashSet<string> Captured { get; } = [];

    internal bool Check(string name, bool passed, string detail = "")
    {
        _checks.Add((Page, name, passed, detail));
        AppPaths.Log($"Smoke {(passed ? "PASS" : "FAIL")} [{Page}] {name}{(detail.Length > 0 ? ": " + detail : "")}");
        return passed;
    }

    /// <summary>A measurement worth reporting that isn't pass or fail (no haptic device here, audio latency, and so on).</summary>
    internal void Note(string name, string detail)
    {
        _notes.Add((Page, name, detail));
        AppPaths.Log($"Smoke NOTE [{Page}] {name}: {detail}");
    }

    /// <summary>
    /// The mean, 95th percentile (nearest rank) and worst of some timings. Per-frame budgets judge the 95th percentile:
    /// the worst single frame on a shared PC says more about other processes than about the page, so it's only reported.
    /// </summary>
    internal static (double Mean, double P95, double Max, int Count) Timings(IEnumerable<double> milliseconds)
    {
        double[] sorted = [.. milliseconds.Order()];
        return sorted.Length == 0 ? (0, 0, 0, 0)
            : (sorted.Average(), sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1], sorted[^1], sorted.Length);
    }

    /// <summary>Saves a screenshot named after the page (no-op without --screenshots).</summary>
    internal async Task CaptureAsync(string name)
    {
        if (!Captured.Add(name)) return;
        await capture(name);
    }

    /// <summary>Checks that <paramref name="element"/> is laid out and wholly inside <paramref name="container"/> (nothing clipped).</summary>
    internal bool Visible(string name, FrameworkElement? element, FrameworkElement container)
    {
        if (element is null) return Check(name, false, "not found");
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0) return Check(name, false, "not laid out");
        var bounds = element.TransformToVisual(container).TransformBounds(new Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
        bool inside = bounds.X >= -1 && bounds.Y >= -1 && bounds.Right <= container.ActualWidth + 1 && bounds.Bottom <= container.ActualHeight + 1;
        return Check(name, inside, $"{bounds.X:0},{bounds.Y:0} {bounds.Width:0}×{bounds.Height:0} in {container.ActualWidth:0}×{container.ActualHeight:0}");
    }

    /// <summary>Finds an element by AutomationId in the visual tree.</summary>
    internal static T? Find<T>(DependencyObject root, string automationId) where T : DependencyObject
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (node is T match && Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(node) == automationId) return match;
            int count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++) queue.Enqueue(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
        }
        return null;
    }

    /// <summary>Presses a button through UI Automation, the way assistive technology would: no injected input.</summary>
    internal static bool Invoke(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase button)
    {
        var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(button)
            ?? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(button);
        if (peer?.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke) is not Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider invoker) return false;
        invoker.Invoke();
        return true;
    }

    /// <summary>Flips a toggle switch through UI Automation.</summary>
    internal static bool Toggle(Microsoft.UI.Xaml.Controls.ToggleSwitch toggle)
    {
        var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(toggle)
            ?? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(toggle);
        if (peer?.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Toggle) is not Microsoft.UI.Xaml.Automation.Provider.IToggleProvider toggler) return false;
        toggler.Toggle();
        return true;
    }

    /// <summary>Selects an item (a SelectorBar segment, a list entry) through UI Automation.</summary>
    internal static bool Select(UIElement item)
    {
        var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(item)
            ?? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(item);
        if (peer?.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.SelectionItem) is not Microsoft.UI.Xaml.Automation.Provider.ISelectionItemProvider selector) return false;
        selector.Select();
        return true;
    }

    /// <summary>Expands an expander through UI Automation.</summary>
    internal static bool Expand(UIElement expander)
    {
        var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(expander)
            ?? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(expander);
        if (peer?.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.ExpandCollapse) is not Microsoft.UI.Xaml.Automation.Provider.IExpandCollapseProvider expandable) return false;
        expandable.Expand();
        return true;
    }

    /// <summary>Sets a slider's value through UI Automation.</summary>
    internal static bool SetValue(UIElement slider, double value)
    {
        var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(slider)
            ?? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(slider);
        if (peer?.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.RangeValue) is not Microsoft.UI.Xaml.Automation.Provider.IRangeValueProvider range) return false;
        range.SetValue(value);
        return true;
    }

    internal static Task Wait(double ms) => Task.Delay(TimeSpan.FromMilliseconds(ms));

    /// <summary>Pulses the bus passed on since <paramref name="mark"/> (felt, or offered to the device, or muted by the user).</summary>
    internal List<HapticEvent> Sent(long mark) =>
        Bus.Since(mark).Where(e => e.Sent || e.Outcome == PulseOutcome.Muted).ToList();

    internal int Count(long mark, Waveform waveform) => Sent(mark).Count(e => e.Waveform == waveform);

    internal int Count(long mark, Waveform waveform, string source) => Sent(mark).Count(e => e.Waveform == waveform && e.Source == source);

    /// <summary>"Hover×12 Click×3 Align×1" for the pulses since the mark: the detail line of a check.</summary>
    internal string Summary(long mark)
    {
        var sent = Sent(mark);
        if (sent.Count == 0) return "no pulses";
        return string.Join(" ", sent.GroupBy(e => e.Waveform).OrderByDescending(g => g.Count()).Select(g => $"{g.Key}×{g.Count()}"));
    }
}
