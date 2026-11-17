using System.Globalization;
using System.Text;
using HapticsShowcase.Haptics;
using HapticsShowcase.Scenarios;

namespace HapticsShowcase.Catalog;

/// <summary>
/// docs/HAPTIC-LANGUAGE.md, generated from the waveform table, the bus's timing rules and the prototypes' legends, so every number in
/// it is the one the code uses.
/// </summary>
public static class HapticLanguage
{
    public static string Markdown()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            return Build();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static string Build()
    {
        var bus = new HapticBus();
        var md = new StringBuilder();
        void Line(string text = "") => md.Append(text).Append('\n');
        static string Id(Waveform w) => $"`0x{(ushort)w:X4}`";
        static string Name(Waveform w) => Waveforms.Info(w).Name;
        static string Ms(double ms) => $"{ms:0} ms";
        static string Percent(double value) => $"{value * 100:0}%";

        var pulses = Waveforms.All.Where(w => w.Kind is WaveformKind.Pulse or WaveformKind.Outcome).ToList();
        string priorities = string.Join(" > ", pulses
            .GroupBy(w => w.Priority)
            .OrderByDescending(g => g.Key)
            .Select(g => string.Join(" = ", g.Select(w => w.Name))));
        double shortest = pulses.Min(w => HapticBus.CooldownMs(w.Waveform));
        double longest = pulses.Max(w => HapticBus.CooldownMs(w.Waveform));
        string Which(double ms) => string.Join(" and ", pulses.Where(w => HapticBus.CooldownMs(w.Waveform) == ms).Select(w => w.Name));
        var used = pulses.Select(w => w.Waveform).Where(w => UseCases.Prototypes.Any(p => p.Feels.Contains(w))).ToList();

        Line("# The haptic language");
        Line();
        Line("> Generated from `src/HapticsShowcase.Core` (`Haptics/Waveform.cs`, `Haptics/HapticBus.cs`, `Catalog/UseCases.cs`) by " +
             "`tests/HapticsShowcase.Tests --write-docs`. Edit the code, not this file.");
        Line();
        Line("Every pulse in the showcase is one of the simple-haptics waveforms Windows plays through " +
             "`Windows.Devices.Haptics.InputHapticsManager`, sent by its HID usage ID (the values of `KnownSimpleHapticsControllerWaveforms`). " +
             "The device decides how a waveform feels; the app decides when it plays and how strongly. The names and meanings follow " +
             "Windows' haptics design guidance and Microsoft's Sensory Studio sample (see [BASELINE.md](BASELINE.md)).");
        Line();

        Line("## The vocabulary");
        Line();
        Line("| Waveform | ID | Feels like | Use it for | If the device lacks it | Priority | Cooldown |");
        Line("|---|---|---|---|---|:-:|--:|");
        foreach (var w in pulses)
            Line($"| **{w.Name}**{(w.Optional ? " (optional)" : "")} | {Id(w.Waveform)} | {w.Feel} | {w.UseFor} | " +
                 $"{(w.Optional ? $"Plays {Name(w.Fallback)}" : "Every touchpad and mouse has it")} | {w.Priority} | {Ms(HapticBus.CooldownMs(w.Waveform))} |");
        Line();
        Line($"- **Priority.** When one input could fire several pulses, only the most important is sent: {priorities}. A tie goes to the stronger request.");
        Line("- **Cooldown.** An event is held back if the same waveform was sent less than its cooldown ago.");
        Line($"- **Optional.** Windows' input haptics implementation guide requires every haptic touchpad and mouse to play " +
             $"{string.Join(", ", Waveforms.Mandatory.Select(Name))}. The rest are optional, and Click is forbidden on touchpads, where it " +
             "would be confused with the touchpad's own click. So an optional pulse is sent with an explicit fallback from the mandatory " +
             "five, and no prototype uses Click. The Lab lists what the device in use reports it plays.");
        Line();
        Line("### Continuous and pen waveforms");
        Line();
        Line("No prototype uses these. The Lab plays each one for as long as you choose (100 to 2,000 ms), then sends Stop.");
        Line();
        Line("| Waveform | ID | Feels like | Use it for |");
        Line("|---|---|---|---|");
        foreach (var w in Waveforms.All.Where(w => w.Kind is WaveformKind.Continuous or WaveformKind.Control))
            Line($"| {w.Name} | {Id(w.Waveform)} | {w.Feel} | {w.UseFor} |");
        Line();

        Line("## Timing rules");
        Line();
        Line("Every pulse goes through one `HapticBus`. It applies the Haptics switch, the Strength slider and these rules, so that haptics " +
             "stay signals rather than noise. A pulse is one of three kinds:");
        Line();
        Line("| Kind | What it is | Held back when |");
        Line("|---|---|---|");
        Line($"| Texture | Small pulses driven by motion: a groove's grain, a fabric's weave, bars passing the crosshair | Less than {Ms(bus.EventQuietMs)} after an event, or {Ms(bus.TextureGapMs)} after any pulse |");
        Line($"| Detent | One pulse per discrete value: a number on the dial, a CT slice, {OrderTicket.QuantityStep:N0} shares | Less than {Ms(bus.EventQuietMs)} after an event, or {Ms(bus.DetentGapMs)} after any pulse |");
        Line("| Event | A moment that matters: a snap, a boundary, an outcome | The same waveform was sent less than its cooldown ago |");
        Line();
        Line("A muted pulse still counts for timing, so the pulse monitor shows the rhythm you would feel. The bus logs every pulse it is " +
             "offered, including the ones it holds back and why: the monitor draws them, and the tests read them.");
        Line();

        Line("## Strength");
        Line();
        Line($"The intensity sent is `({HapticBus.StrengthFloor:0.00} + {1 - HapticBus.StrengthFloor:0.00} × strength) × request`, kept between " +
             $"{HapticBus.MinIntensity:0.00} and 1. The {Percent(HapticBus.StrengthFloor)} floor, which Sensory Studio uses too, keeps the " +
             $"slider's low end perceptible. The slider starts at {Percent(bus.Strength)}.");
        Line();
        double defaultStrength = bus.Strength;
        double[] strengths = new[] { 0, 0.25, 0.5, defaultStrength, 1 }.Distinct().Order().ToArray();
        Line("| Request | " + string.Join(" | ", strengths.Select(s => $"Strength {Percent(s)}{(s == defaultStrength ? " (default)" : "")}")) + " |");
        Line("|--:|" + string.Concat(strengths.Select(_ => "--:|")));
        foreach (double request in new[] { 1.0, 0.5, 0.1 })
        {
            var cells = strengths.Select(s =>
            {
                bus.Strength = s;
                return $"{bus.Scale(request):0.00}";
            }).ToList();
            Line($"| {request:0.00} | " + string.Join(" | ", cells) + " |");
        }
        bus.Strength = defaultStrength;
        Line();

        Line("## Five principles");
        Line();
        Line($"1. **Meaningful.** Every pulse marks a moment: a snap, a boundary, an outcome. The {UseCases.Prototypes.Count} prototypes use " +
             $"{used.Count} waveforms between them, each lists its own, and the smoke test fails if a page pulses one it doesn't list.");
        Line($"2. **Distinct.** One input fires at most one pulse, the most important: {priorities}.");
        Line($"3. **Restrained.** Textures and detents at least {Ms(bus.TextureGapMs)} apart, {Ms(bus.EventQuietMs)} of quiet after an event, " +
             $"and a cooldown per event from {Ms(shortest)} ({Which(shortest)}) to {Ms(longest)} ({Which(longest)}).");
        Line("4. **Synchronized.** Pulses fire in the input handler, on the UI thread, before the frame that draws the change. Windows sends " +
             "each one to the device that most recently gave the app input, if that input was recent, so it follows whichever touchpad or pen is in use.");
        Line($"5. **In your control.** The Haptics switch mutes every pulse (the monitor still shows them, faint), Strength scales them with " +
             $"a {Percent(HapticBus.StrengthFloor)} floor, and Sound has its own switch.");
        Line();

        Line("## The prototypes");
        Line();
        Line("Each prototype's \"What you feel\" card is drawn from the legends below. Each row also names the sources it covers, as the " +
             "pulse monitor labels them. The app's smoke test drives every page and fails if a listed waveform is never sent, if the page " +
             "requests a pulse no row covers, or if a row's waveform never comes from one of its sources.");
        Line();
        Line("| Prototype | Segment | " + string.Join(" | ", used.Select(Name)) + " |");
        Line("|---|---|" + string.Concat(used.Select(_ => ":-:|")));
        foreach (var p in UseCases.Prototypes)
            Line($"| {p.Title} | {p.Segment} | " + string.Join(" | ", used.Select(w => p.Feels.Contains(w) ? "✓" : "")) + " |");
        foreach (var p in UseCases.Prototypes)
        {
            Line();
            Line($"### {p.Title}");
            Line();
            Line($"{p.Segment}: {p.Tagline}.");
            Line();
            Line("| Waveform | On this page | Sources |");
            Line("|---|---|---|");
            foreach (var row in p.Legend)
                Line($"| {string.Join(", ", row.Waveforms.Select(Name))} | {row.Meaning} | {string.Join(", ", row.Sources.Select(s => $"`{s}`"))} |");
        }
        return md.ToString();
    }
}
