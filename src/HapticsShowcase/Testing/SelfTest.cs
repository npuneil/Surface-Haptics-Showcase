using System.Reflection;
using Windows.Devices.Haptics;
using Windows.Foundation.Metadata;

namespace HapticsShowcase.App;

/// <summary>
/// --self-test: proves this PC can run the showcase without opening a window. Probes the haptics API, checks the app's raw
/// waveform IDs against Windows' own <see cref="KnownSimpleHapticsControllerWaveforms"/>, renders audio muted through the real
/// AudioGraph (and checks the turntable spun at 33⅓ inside it), and times every asset generator.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416", Justification = "Every InputHapticsManager call is guarded at runtime by ApiInformation.IsTypePresent, which the analyzer can't see.")]
internal static class SelfTest
{
    private sealed record Check(string Name, bool Passed, string Detail, bool Required);

    internal static int Run(AppOptions options)
    {
        var checks = new List<Check>();
        var timings = new JsonObject();
        void Add(string name, bool passed, string detail, bool required = true)
        {
            checks.Add(new Check(name, passed, detail, required));
            Console.WriteLine($"{(passed ? "PASS" : required ? "FAIL" : "note")}  {name}: {detail}");
        }

        // Haptics: the API, the device, and the waveform IDs the app sends.
        bool api = Try(() => ApiInformation.IsTypePresent("Windows.Devices.Haptics.InputHapticsManager"));
        bool supported = api && Try(InputHapticsManager.IsSupported);
        bool device = supported && Try(InputHapticsManager.IsHapticDevicePresent);
        Add("haptics.api", true, api ? $"InputHapticsManager present, IsSupported={supported}" : "InputHapticsManager missing (needs Windows 11 24H2+): pulses will be shown, not felt", required: false);
        Add("haptics.device", true, device ? "a haptic input device is present" : "no haptic touchpad, pen or mouse found", required: false);
        var (matched, mismatched, unknown) = CompareWaveforms();
        Add("haptics.waveform-ids", mismatched.Count == 0,
            mismatched.Count == 0
                ? $"{matched} of the app's waveform IDs match Windows' KnownSimpleHapticsControllerWaveforms" + (unknown.Count > 0 ? $" ({unknown.Count} not projected by this SDK: {string.Join(", ", unknown)})" : "")
                : "mismatched: " + string.Join("; ", mismatched));
        Add("haptics.waveform-coverage", matched >= 10, $"{matched} waveform IDs confirmed against the platform (need at least 10)");

        // Assets: every generator the app runs at startup or on first visit, timed.
        var trackA = Time(timings, "trackBrassTacksMs", Tracks.BrassTacks);
        var trackB = Time(timings, "trackNeonHitMs", Tracks.NeonHit);
        double turns = Tracks.Revolutions * 60 / TurntableDeck.Rpm;
        foreach (var (name, track) in new[] { ("audio.track-a", trackA), ("audio.track-b", trackB) })
            Add(name, Math.Abs(track.Seconds - turns) < 0.001 && track.Onsets.Count(o => o.Cue) == 1 && track.Samples.Max(Math.Abs) > 0.05f,
                $"{track.Name}: {track.Seconds:0.000} s ({Tracks.Revolutions} turns at 33⅓ RPM), {track.Onsets.Count} onsets, {track.Style}");
        var volume = Time(timings, "scanVolumeMs", () => new ScanVolume());
        var pixels = new byte[ScanVolume.Size * ScanVolume.Size * 4];
        Time(timings, "windowAllSlicesMs", () =>
        {
            for (int z = 0; z < ScanVolume.SliceCount; z++) ScanVolume.Window(volume.Slice(z), pixels, 1500, -600);
            return 0;
        });
        Add("radiology.volume", volume.Findings.Count == 3, $"{ScanVolume.SliceCount} slices of {ScanVolume.Size}², {volume.Findings.Count} findings");
        var fabricBuffer = new byte[960 * 640 * 4];
        foreach (var fabric in Fabrics.All)
            Time(timings, $"fabric{fabric.Kind}Ms", () => { FabricRenderer.Render(fabric.Kind, fabricBuffer, 960, 640, 1.5); return 0; });
        var series = Time(timings, "marketSeriesMs", () => MarketSeries.Generate());
        Add("trading.series", series.Bars.Count == 180, $"{series.Symbol}: {series.Bars.Count} bars, support {series.Support:0.00}, resistance {series.Resistance:0.00}");
        var layout = Time(timings, "layoutMs", () => new LayoutModel(new HapticBus()));
        Add("layout.hall", layout.Machines.Count > 0, $"{layout.Machines.Count} machines, {layout.Columns.Count} columns, {layout.Bays.Count} bays");
        double slowest = timings.Select(t => t.Value!.GetValue<double>()).Max();
        Add("assets.timing", slowest < 2000, $"slowest generator {slowest:0} ms (budget 2000 ms, cold start)");

        // Catalog: the brief asked for the top 25 of each segment and three prototypes of each.
        int consumer = UseCases.Ranked(Segment.Consumer).Count, commercial = UseCases.Ranked(Segment.Commercial).Count;
        Add("catalog.top25", consumer == 25 && commercial == 25, $"{consumer} consumer and {commercial} commercial use cases ranked");
        int consumerPrototypes = UseCases.Prototypes.Count(p => p.Segment == Segment.Consumer);
        int commercialPrototypes = UseCases.Prototypes.Count(p => p.Segment == Segment.Commercial);
        Add("catalog.prototypes", consumerPrototypes == 3 && commercialPrototypes == 3, $"{consumerPrototypes} consumer and {commercialPrototypes} commercial prototypes (3 and 3 expected)");

        // Audio: the real graph, muted, with the turntable's motor on. Its physics only advance inside the audio render, so the
        // platter's angle after rendering proves the deck and the device clock agree.
        var deck = new TurntableDeck(trackA) { MotorOn = true };
        var mixer = new Mixer { Muted = true, Decks = [deck] };
        using (var engine = new AudioEngine(mixer))
        {
            bool started = Task.Run(engine.StartAsync).GetAwaiter().GetResult();
            if (!started)
            {
                Add("audio.graph", true, engine.Status + " (the turntable falls back to the frame loop)", required: false);
            }
            else
            {
                var watch = Stopwatch.StartNew();
                Thread.Sleep(1200);
                double seconds = watch.Elapsed.TotalSeconds;
                long frames = mixer.FramesRendered;
                double rendered = frames / (double)engine.SampleRate;
                Add("audio.graph", rendered > 0.6 * seconds, $"{engine.Status}; rendered {rendered:0.00} s of audio in {seconds:0.00} s");
                // Spin-up takes ~0.22 s (time constant), so after ~1 s the platter turns at close to 33⅓ RPM.
                double rpm = deck.Omega / TurntableDeck.NominalOmega * TurntableDeck.Rpm;
                Add("audio.turntable", Math.Abs(rpm - TurntableDeck.Rpm) < 1.0, $"platter at {rpm:0.00} RPM after {rendered:0.00} s rendered (33.33 expected)");
                timings["audioLatencyMs"] = Math.Round(engine.LatencyMs, 2);
                timings["audioQuantumMs"] = Math.Round(engine.QuantumSamples * 1000.0 / Math.Max(1, engine.SampleRate), 2);
            }
        }

        string? exe = Environment.ProcessPath;
        int icons = exe is null ? 0 : Native.IconCount(exe);
        Add("app.icon", icons > 0, $"{icons} icon(s) in {Path.GetFileName(exe)}", required: false);

        int failed = checks.Count(c => c.Required && !c.Passed);
        var report = new JsonObject
        {
            ["app"] = "Surface Haptics Showcase",
            ["mode"] = "self-test",
            ["version"] = typeof(SelfTest).Assembly.GetName().Version?.ToString(),
            ["os"] = Environment.OSVersion.VersionString,
            ["architecture"] = RuntimeInformation.ProcessArchitecture.ToString(),
            ["device"] = DeviceModel(),
            ["passed"] = failed == 0,
            ["checks"] = new JsonArray(checks.Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name,
                ["passed"] = c.Passed,
                ["required"] = c.Required,
                ["detail"] = c.Detail,
            }).ToArray()),
            ["timingsMs"] = timings,
        };
        string path = options.ReportPath ?? Path.Combine(AppPaths.ReportsDirectory, "self-test.json");
        AppPaths.WriteJsonAtomic(path, report);
        Console.WriteLine(failed == 0 ? $"SELF-TEST PASSED ({checks.Count} checks). Report: {path}" : $"SELF-TEST FAILED: {failed} required check(s). Report: {path}");
        return failed == 0 ? 0 : 1;
    }

    internal static string DeviceModel()
    {
        try
        {
            var info = new Windows.Security.ExchangeActiveSyncProvisioning.EasClientDeviceInformation();
            return string.IsNullOrWhiteSpace(info.SystemProductName) ? "Windows PC" : info.SystemProductName.Trim();
        }
        catch
        {
            return "Windows PC";
        }
    }

    /// <summary>Reads each static ushort on KnownSimpleHapticsControllerWaveforms and compares it to the app's ID of the same name.</summary>
    internal static (int Matched, List<string> Mismatched, List<string> Unavailable) CompareWaveforms()
    {
        int matched = 0;
        var mismatched = new List<string>();
        var unavailable = new List<string>();
        var known = typeof(KnownSimpleHapticsControllerWaveforms).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(ushort)).ToDictionary(p => p.Name);
        foreach (var waveform in Enum.GetValues<Waveform>().Where(w => w is not Waveform.None and not Waveform.Stop))
        {
            if (!known.TryGetValue(waveform.ToString(), out var property))
            {
                unavailable.Add(waveform.ToString());
                continue;
            }
            try
            {
                ushort value = (ushort)property.GetValue(null)!;
                if (value == (ushort)waveform) matched++;
                else mismatched.Add($"{waveform}: app 0x{(ushort)waveform:X4}, Windows 0x{value:X4}");
            }
            catch
            {
                unavailable.Add(waveform.ToString());
            }
        }
        return (matched, mismatched, unavailable);
    }

    private static T Time<T>(JsonObject timings, string name, Func<T> work)
    {
        var watch = Stopwatch.StartNew();
        T result = work();
        timings[name] = Math.Round(watch.Elapsed.TotalMilliseconds, 1);
        return result;
    }

    private static bool Try(Func<bool> probe)
    {
        try { return probe(); }
        catch { return false; }
    }
}
