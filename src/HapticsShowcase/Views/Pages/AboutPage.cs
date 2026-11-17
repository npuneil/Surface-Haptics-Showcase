using System.Reflection;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Where the baseline came from (Microsoft's Sensory Studio sample: credited and linked, none of its code copied, its license
/// being pending), what this showcase follows from it and what it adds, the five principles and the code that keeps each, how
/// it's built, privacy, and how to test it. Numbers are read from the code that enforces them.
/// </summary>
internal sealed class AboutPage(Services services) : ShowcasePage(services)
{
    internal const string SensoryStudioUrl = "https://github.com/Windows-Design-Research/SensoryStudio";

    private readonly TextBlock _version = Id(Small(""), "about-version");
    private readonly List<FrameworkElement> _principles = [];
    private HyperlinkButton _link = null!;
    private FrameworkElement _principlesCard = null!, _closing = null!;

    internal override string Tag => "about";

    internal static string Version =>
        typeof(AboutPage).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(AboutPage).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    /// <summary>The data folder as %LOCALAPPDATA%\…, so the page (and screenshots of it) don't show a user name.</summary>
    private static string DataFolder
    {
        get
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return local.Length > 0 && AppPaths.DataRoot.StartsWith(local, StringComparison.OrdinalIgnoreCase)
                ? "%LOCALAPPDATA%" + AppPaths.DataRoot[local.Length..]
                : AppPaths.DataRoot;
        }
    }

    protected override FrameworkElement Build()
    {
        double floor = HapticBus.StrengthFloor;
        var pulses = Waveforms.Language.Concat([Waveform.Press, Waveform.Release]).ToList();
        string priorities = string.Join(" > ", pulses.GroupBy(w => Waveforms.Info(w).Priority).OrderByDescending(g => g.Key)
            .Select(g => string.Join(" = ", g.Select(w => Waveforms.Info(w).Name))));
        double shortest = pulses.Min(HapticBus.CooldownMs), longest = pulses.Max(HapticBus.CooldownMs);
        string Which(double ms) => string.Join(" and ", pulses.Where(w => HapticBus.CooldownMs(w) == ms).Select(w => Waveforms.Info(w).Name));
        int claimed = UseCases.Prototypes.SelectMany(p => p.Feels).Distinct().Count();
        string fallbacks = string.Join(", ", Waveforms.All
            .Where(w => w.Optional && w.Kind is WaveformKind.Pulse or WaveformKind.Outcome && w.Waveform != Waveform.Click)
            .Select(w => $"{w.Name} as {Waveforms.Info(w.Fallback).Name}"));
        var audio = Services.Audio;
        string sound = audio.Running
            ? $"sound renders in {audio.QuantumSamples * 1000.0 / Math.Max(1, audio.SampleRate):0.#} ms buffers at {audio.SampleRate / 1000.0:0.#} kHz"
            : "sound, when it's on, renders in small AudioGraph buffers";

        var header = Stack(6,
            Eyebrow("About"),
            H1("Built on Sensory Studio's lead"),
            Set(Body(
                $"The haptics baseline comes from Sensory Studio, Microsoft's exploratory haptics sample. On it, this showcase builds " +
                $"{UseCases.Prototypes.Count} prototypes, chosen from {UseCases.All.Count} ranked use cases, and the tools to see and test what they pulse."),
                t => { t.MaxWidth = 860; t.HorizontalAlignment = HorizontalAlignment.Left; }));

        _link = Named(new HyperlinkButton
        {
            Content = "Sensory Studio on GitHub",
            NavigateUri = new Uri(SensoryStudioUrl),
            Padding = new Thickness(0, 4, 0, 4),
        }, "about-sensory-studio", "Sensory Studio on GitHub");
        var baseline = CardBorder(Lead(16, GlyphTile("\uE943", 18), Stack(10,
            H2("The baseline: Sensory Studio"),
            Body("Sensory Studio is an exploratory sample from the Human Centered Design team in Windows & Devices, inspired by " +
                 "inclusive design research and conversations with neurodivergent people: digital fidgeting, layered with tactile " +
                 "feedback. In its Zen Garden you rake virtual sand and move stones; its Power Orb is a floating particle orb you glide " +
                 "over, press and squeeze. It runs on the Logitech MX Master 4, Surface Mouse 2nd Edition and other devices that support " +
                 "advanced haptics on Windows."),
            Lead(8, Glyph("\uE946", 14, AmberInk), Small(
                "Its license is pending: no open-source license has been granted yet. So this showcase copies none of its code. It " +
                "credits and links to it, and re-implements the conventions below from scratch.", Ink)),
            _link)), 24);

        var followed = CardBorder(Stack(10,
            H3("Followed from Sensory Studio"),
            Small("Checked against its haptic service, and kept the same here."),
            Bullet($"Raw waveform IDs, sent with fallback 0 for the {Waveforms.Mandatory.Count} every haptic touchpad and mouse must play."),
            Bullet("Haptics only when the API is present, supported, and a haptic device is connected."),
            Bullet($"Intensity = ({floor:P0} + {1 - floor:P0} × the strength slider) × the request: a floor so the low end is still felt."),
            Bullet("Intensity only where the controller supports it; full strength sent plain; a refused scaled send retried without it."),
            Bullet($"A bounded warm-up: a Stop every 100 ms until the device answers, at most {InputHapticsOutput.WarmUpLimit} tries. An unbounded one would keep cancelling real feedback."),
            Bullet("A failed call turns haptics off rather than throwing into input handling."),
            Bullet("No controller pinned: each pulse follows the device that's driving the pointer."),
            Bullet($"Its vocabulary, less Click: {string.Join(", ", Waveforms.Language.Select(w => Waveforms.Info(w).Name))}, with Success and Error optional.")));

        var added = CardBorder(Stack(10,
            H3("Added here"),
            Small("What a showcase of many prototypes needed on top."),
            Bullet($"An explicit fallback for each optional pulse ({fallbacks}), because a touchpad may lack them. No Click outside the Lab: Windows' implementation guide forbids it on touchpads."),
            Bullet("The waveforms each device reports it plays, shown in the Lab and written to the log."),
            Bullet($"One bus for every pulse, with timing rules: textures and detents at least {Bus.TextureGapMs:0} ms apart, {Bus.EventQuietMs:0} ms of quiet after an event, a cooldown per event."),
            Bullet("One pulse per input: when several could fire, a priority order picks the most important."),
            Bullet("A pulse monitor that draws every pulse as it fires, including the ones held back."),
            Bullet("Sound in step with the haptics, from a low-latency AudioGraph."),
            Bullet("Continuous and pen waveforms to try in the Lab, where an error never switches haptics off."),
            Bullet("Each prototype lists the waveforms it uses, and the smoke test fails if a page pulses anything else."),
            Bullet("A self-test and a smoke test that drive every page through its own handlers, with no injected input.")));

        var principles = Stack(0,
            H2("Five principles, and the code that keeps them"),
            Set(Small("Each number below is read from the code that enforces it."), t => t.Margin = new Thickness(0, 4, 0, 14)),
            Principle("\uE73E", "Meaningful", $"Every pulse marks a moment: a snap, a boundary, an outcome. The {UseCases.Prototypes.Count} prototypes use {claimed} waveforms between them, each lists its own, and the smoke test fails if a page pulses one it doesn't list."),
            Principle("\uE8FD", "Distinct", $"One input fires at most one pulse, the most important: {priorities}."),
            Principle("\uE769", "Restrained", $"Textures and detents at least {Bus.TextureGapMs:0} ms apart, {Bus.EventQuietMs:0} ms of quiet after an event, and a cooldown per event from {shortest:0} ms ({Which(shortest)}) to {longest:0} ms ({Which(longest)})."),
            Principle("\uE916", "Synchronized", $"Pulses fire in the input handler, on the UI thread, before the frame that draws the change; {sound}."),
            Principle("\uE713", "In your control", $"The Haptics switch mutes every pulse (the monitor still shows them, faint), Strength scales them with a {floor:P0} floor, and Sound has its own switch."));

        string exe = Path.GetFileName(Environment.ProcessPath) ?? "SurfaceHapticsShowcase.exe";
        var stack = CardBorder(Stack(8,
            H3("Under the hood"),
            Small($".NET {Environment.Version.ToString(3)}, WinUI 3 (Windows App SDK), unpackaged and self-contained, {RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}.", Ink),
            Small("Haptics: Windows.Devices.Haptics.InputHapticsManager, Windows 11 24H2 and later."),
            Small("Sound: Windows.Media.Audio.AudioGraph."),
            Small("Every model and generator lives in a library with no Windows dependency, covered by its own tests.")));
        var privacy = CardBorder(Stack(8,
            H3("Privacy"),
            Small("Everything runs on this PC: no network calls, no telemetry, no account.", Ink),
            Small($"Logs and test reports stay in {DataFolder}.")));
        var test = CardBorder(Stack(8,
            H3("Test it yourself"),
            Small($"The same exe is the demo and its own test rig. Run {exe} with:"),
            Code("--self-test\n--smoke --screenshots .\\shots\n--page lab\n--help", 12)));

        _version.Text = $"Surface Haptics Showcase {Version}. Original work; haptic conventions follow Sensory Studio and Windows haptics design guidance.";
        _principlesCard = CardBorder(principles, 24);
        _closing = new AdaptiveGrid(300, 3).With(stack, privacy, test);
        return Page(Stack(24,
            header,
            baseline,
            new AdaptiveGrid(420, 2).With(followed, added),
            _principlesCard,
            _closing,
            _version));
    }

    private FrameworkElement Principle(string glyph, string name, string text)
    {
        var lead = Lead(10, GlyphTile(glyph, 14), Set(H3(name), t => t.VerticalAlignment = VerticalAlignment.Center));
        lead.VerticalAlignment = VerticalAlignment.Center;
        var row = Columns(16, [200, -1], lead, Set(Body(text, Ink), t => t.VerticalAlignment = VerticalAlignment.Center));
        row.Padding = new Thickness(0, 10, 0, 10);
        row.BorderBrush = Line;
        row.BorderThickness = new Thickness(0, 1, 0, 0);
        _principles.Add(row);
        return Id(row, "about-principle-" + name.Split(' ')[^1].ToLowerInvariant());
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        // Never invoked: that would open a browser. The link's target is what's checked.
        smoke.Check("link", _link.NavigateUri?.AbsoluteUri.TrimEnd('/') == SensoryStudioUrl && _link.ActualWidth > 0,
            _link.NavigateUri?.AbsoluteUri ?? "no link");
        string assembly = typeof(AboutPage).Assembly.GetName().Version?.ToString(3) ?? "?";
        smoke.Check("version", _version.Text.Contains(Version, StringComparison.Ordinal) && Version.StartsWith(assembly, StringComparison.Ordinal),
            $"shows {Version}, assembly {assembly}");
        smoke.Check("principles", _principles.Count == 5 && _principles.All(p => p.ActualHeight > 0), $"{_principles.Count} principles laid out");

        ScrollTo(_principlesCard);
        await Smoke.Wait(250);
        await smoke.CaptureAsync("about-principles");
        ScrollTo(_closing);
        await Smoke.Wait(250);
        await smoke.CaptureAsync("about-end");
        ScrollToTop();
        await Smoke.Wait(150);
    }
}
