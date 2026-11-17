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
/// <param name="Optional">Devices may not implement it, so sends carry a fallback.</param>
public sealed record WaveformInfo(Waveform Waveform, string Name, WaveformKind Kind, string Feel, string UseFor, string Color, int Priority, bool Optional);

public static class Waveforms
{
    public static readonly IReadOnlyList<WaveformInfo> All =
    [
        new(Waveform.Hover, "Hover", WaveformKind.Pulse, "Light pulse", "Hovering a target, entering a drop zone, fine surface texture", "#5AC8FA", 1, false),
        new(Waveform.Collide, "Collide", WaveformKind.Pulse, "Soft pulse", "Reaching a boundary or bumping into an object", "#FF9F0A", 5, false),
        new(Waveform.Align, "Align", WaveformKind.Pulse, "Sharp pulse", "Snapping to a guide, landing on a marker", "#BF5AF2", 4, false),
        new(Waveform.Step, "Step", WaveformKind.Pulse, "Firm pulse", "Passing a detent or a discrete value", "#0A84FF", 2, false),
        new(Waveform.Grow, "Grow", WaveformKind.Pulse, "Dynamic pulse", "Motion, transitions and intelligent system activity", "#30D158", 3, false),
        new(Waveform.Click, "Click", WaveformKind.Pulse, "Crisp click", "A clean mechanical click: ribs, transients, cut-ins", "#64D2FF", 2, false),
        new(Waveform.Press, "Press", WaveformKind.Pulse, "Button down", "Pressing a virtual button", "#8E8E93", 2, false),
        new(Waveform.Release, "Release", WaveformKind.Pulse, "Button up", "Releasing a virtual button", "#AEAEB2", 2, false),
        new(Waveform.Success, "Success", WaveformKind.Outcome, "Positive outcome", "An action completed", "#34C759", 6, true),
        new(Waveform.Error, "Error", WaveformKind.Outcome, "Negative outcome", "An action was blocked or failed", "#FF453A", 6, true),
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

    /// <summary>The pulses the design guidance gives a meaning to, in the order the Lab and the docs show them.</summary>
    public static readonly IReadOnlyList<Waveform> Language =
        [Waveform.Hover, Waveform.Collide, Waveform.Align, Waveform.Step, Waveform.Grow, Waveform.Click, Waveform.Success, Waveform.Error];
}
