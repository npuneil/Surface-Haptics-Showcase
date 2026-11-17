namespace HapticsShowcase.Haptics;

/// <summary>
/// The simple-haptics waveforms Windows plays through <c>Windows.Devices.Haptics.InputHapticsManager</c>, by their HID usage IDs
/// (the values of <c>KnownSimpleHapticsControllerWaveforms</c>). Raw IDs keep this library free of Windows dependencies.
/// </summary>
public enum Waveform : ushort
{
    None = 0,
    Stop = 0x1002,
    Click = 0x1003,
    BuzzContinuous = 0x1004,
    RumbleContinuous = 0x1005,
    Press = 0x1006,
    Release = 0x1007,
    Hover = 0x1008,
    Success = 0x1009,
    Error = 0x100A,
    InkContinuous = 0x100B,
    PencilContinuous = 0x100C,
    MarkerContinuous = 0x100D,
    ChiselMarkerContinuous = 0x100E,
    BrushContinuous = 0x100F,
    EraserContinuous = 0x1010,
    GalaxyPenContinuous = 0x1011,
    Collide = 0x1012,
    Align = 0x1013,
    Step = 0x1014,
    Grow = 0x1015,
}

public enum WaveformKind { Pulse, Outcome, Continuous, Control }

/// <summary>What a waveform feels like, what Windows' haptics design guidance uses it for, and how the showcase draws it.</summary>
/// <param name="Priority">When one input event could fire several pulses, only the highest priority one is sent.</param>
/// <param name="Optional">Haptic touchpads and mice don't all implement it (Windows' implementation guide requires only Hover, Collide,
/// Align, Step and Grow, and forbids Click on touchpads), so it's sent with an explicit <paramref name="Fallback"/>.</param>
/// <param name="Fallback">What the device plays instead when it lacks this waveform. <see cref="Waveform.None"/> (0) lets Windows choose,
/// which is only safe for the mandatory five.</param>
public sealed record WaveformInfo(
    Waveform Waveform, string Name, WaveformKind Kind, string Feel, string UseFor, string Color, int Priority, bool Optional,
    Waveform Fallback = Waveform.None);

public static class Waveforms
{
    public static readonly IReadOnlyList<WaveformInfo> All =
    [
        new(Waveform.Hover, "Hover", WaveformKind.Pulse, "Light pulse", "Hovering a target, entering a drop zone, fine surface texture", "#5AC8FA", 1, false),
        new(Waveform.Collide, "Collide", WaveformKind.Pulse, "Soft pulse", "Reaching a boundary or bumping into an object", "#FF9F0A", 5, false),
        new(Waveform.Align, "Align", WaveformKind.Pulse, "Sharp pulse", "Snapping to a guide, landing on a marker", "#BF5AF2", 4, false),
        new(Waveform.Step, "Step", WaveformKind.Pulse, "Firm pulse", "Passing a detent or a discrete value", "#0A84FF", 2, false),
        new(Waveform.Grow, "Grow", WaveformKind.Pulse, "Dynamic pulse", "Motion, transitions and intelligent system activity", "#30D158", 3, false),
        new(Waveform.Click, "Click", WaveformKind.Pulse, "Medium pulse", "A button clicked, on mice and pens: touchpads leave it out, so it can't be mistaken for their own click", "#64D2FF", 2, true, Waveform.Step),
        new(Waveform.Press, "Press", WaveformKind.Pulse, "Button down", "Pressing a virtual button", "#8E8E93", 2, true, Waveform.Step),
        new(Waveform.Release, "Release", WaveformKind.Pulse, "Button up", "Releasing a virtual button", "#AEAEB2", 2, true, Waveform.Hover),
        new(Waveform.Success, "Success", WaveformKind.Outcome, "Positive outcome", "An action completed", "#34C759", 6, true, Waveform.Grow),
        new(Waveform.Error, "Error", WaveformKind.Outcome, "Negative outcome", "An action was blocked or failed", "#FF453A", 6, true, Waveform.Collide),
        new(Waveform.BuzzContinuous, "Buzz", WaveformKind.Continuous, "Continuous buzz", "Sustained alert (Lab only)", "#AC8E68", 0, true),
        new(Waveform.RumbleContinuous, "Rumble", WaveformKind.Continuous, "Continuous rumble", "Sustained low texture (Lab only)", "#A2845E", 0, true),
        new(Waveform.InkContinuous, "Ink", WaveformKind.Continuous, "Pen: ink", "Pen inking texture", "#98989D", 0, true),
        new(Waveform.PencilContinuous, "Pencil", WaveformKind.Continuous, "Pen: pencil", "Pen inking texture", "#98989D", 0, true),
        new(Waveform.MarkerContinuous, "Marker", WaveformKind.Continuous, "Pen: marker", "Pen inking texture", "#98989D", 0, true),
        new(Waveform.ChiselMarkerContinuous, "Chisel marker", WaveformKind.Continuous, "Pen: chisel marker", "Pen inking texture", "#98989D", 0, true),
        new(Waveform.BrushContinuous, "Brush", WaveformKind.Continuous, "Pen: brush", "Pen inking texture", "#98989D", 0, true),
        new(Waveform.EraserContinuous, "Eraser", WaveformKind.Continuous, "Pen: eraser", "Pen erasing texture", "#98989D", 0, true),
        new(Waveform.GalaxyPenContinuous, "Galaxy pen", WaveformKind.Continuous, "Pen: galaxy", "Pen inking texture", "#98989D", 0, true),
        new(Waveform.Stop, "Stop", WaveformKind.Control, "Stops feedback", "Ends a continuous waveform; also used to warm up the device", "#636366", 0, false),
    ];

    private static readonly Dictionary<Waveform, WaveformInfo> ByWaveform = All.ToDictionary(w => w.Waveform);

    private static readonly WaveformInfo Unknown = new(Waveform.None, "None", WaveformKind.Control, "", "", "#636366", -1, false);

    public static WaveformInfo Info(Waveform waveform) => ByWaveform.GetValueOrDefault(waveform, Unknown);

    /// <summary>
    /// The prototypes' vocabulary, in the order the Home page and the Lab show it: the five every haptic touchpad and mouse must play,
    /// then the two outcomes, which are optional and sent with a fallback. Click isn't in it: touchpads are forbidden to play it.
    /// </summary>
    public static readonly IReadOnlyList<Waveform> Language =
        [Waveform.Hover, Waveform.Collide, Waveform.Align, Waveform.Step, Waveform.Grow, Waveform.Success, Waveform.Error];

    /// <summary>The waveforms Windows requires of every haptic touchpad and mouse.</summary>
    public static readonly IReadOnlyList<Waveform> Mandatory = [Waveform.Hover, Waveform.Collide, Waveform.Align, Waveform.Step, Waveform.Grow];

    /// <summary>Every discrete pulse the Lab plays: the language, then the button pulses.</summary>
    public static readonly IReadOnlyList<Waveform> Pulses = [.. Language, Waveform.Press, Waveform.Release, Waveform.Click];
}
