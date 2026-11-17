using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace HapticsShowcase.App.Views;

/// <summary>
/// --smoke: opens every page and drives it through the same handlers its pointer, wheel and keyboard input use, then checks what
/// the haptic bus pulsed (waveform, source and timing). Automated runs have no recent real input, so Windows reports pulses as not
/// delivered; the checks read what was sent. Writes a JSON report and exits 0 when every check passed.
/// </summary>
internal sealed partial class MainWindow
{
    private const double SmokeTimeoutSeconds = 420;
    private Smoke? _smoke;
    private Stopwatch _smokeWatch = new();
    private bool _smokeReported;

    private async Task RunSmokeAsync()
    {
        var watch = _smokeWatch = Stopwatch.StartNew();
        var smoke = _smoke = new Smoke(_services.Bus, CaptureAsync);
        AppPaths.Log($"Smoke started: {_root.ActualWidth:0}×{_root.ActualHeight:0} DIP at {_root.XamlRoot?.RasterizationScale:0.##}×");
        var body = SmokeBodyAsync(smoke);
        var finished = await Task.WhenAny(body, Task.Delay(TimeSpan.FromSeconds(SmokeTimeoutSeconds)));
        if (_smokeReported) return;
        _smokeReported = true;
        if (finished != body) smoke.Check("smoke.finished", false, $"timed out after {SmokeTimeoutSeconds} s on page \"{smoke.Page}\"");
        else if (body.Exception is { } failure) smoke.Check("smoke.finished", false, failure.InnerException?.Message ?? failure.Message);

        string report = WriteSmokeReport(smoke, watch.Elapsed);
        bool passed = smoke.Failed == 0 && Program.UnhandledCount == 0;
        Program.ExitCode = passed ? 0 : 1;
        AppPaths.Log($"Smoke {(passed ? "PASSED" : "FAILED")}: {smoke.Passed} passed, {smoke.Failed} failed in {watch.Elapsed.TotalSeconds:0.0} s. Report: {report}");
        Close();
        Application.Current.Exit();
    }

    /// <summary>
    /// The window closed before the smoke finished (someone closed it mid-run): that is a failed run, not a quiet exit 0, so record
    /// it and write the report with every check made so far. Runs from Closed, before the services are disposed.
    /// </summary>
    private void AbandonSmoke(Smoke smoke)
    {
        _smokeReported = true;
        smoke.Check("smoke.finished", false, $"the window was closed on page \"{smoke.Page}\" after {_smokeWatch.Elapsed.TotalSeconds:0.0} s");
        string report = WriteSmokeReport(smoke, _smokeWatch.Elapsed);
        Program.ExitCode = 1;
        AppPaths.Log($"Smoke FAILED: the window was closed mid-run; {smoke.Passed} passed, {smoke.Failed} failed. Report: {report}");
    }

    private string WindowSize()
    {
        try { return $"{_root.ActualWidth:0}x{_root.ActualHeight:0} DIP at {_root.XamlRoot?.RasterizationScale:0.##}x"; }
        catch (COMException) { return "unknown: the window had closed"; }
    }

    private async Task SmokeBodyAsync(Smoke smoke)
    {
        var bus = _services.Bus;
        smoke.Page = "shell";
        await Smoke.Wait(300);
        foreach (string tag in AppOptions.PageTags)
            smoke.Check($"nav.{tag}", Smoke.Find<NavigationViewItem>(_root, "nav-" + tag) is not null);
        smoke.Check("monitor.present", Smoke.Find<FrameworkElement>(_root, "pulse-monitor") is not null);
        bool expanded = _nav.DisplayMode == NavigationViewDisplayMode.Expanded;
        smoke.Check("nav.mode", expanded == _nav.ActualWidth >= ExpandedNavWidth && (_paneHeader?.Visibility == Visibility.Visible) == expanded
            && (_paneFooter?.Visibility == Visibility.Visible) == expanded && _nav.IsPaneToggleButtonVisible != expanded,
            $"{_nav.DisplayMode} at {_nav.ActualWidth:0} DIP wide (expanded from {ExpandedNavWidth:0}): the title and device status " +
            (expanded ? "shown" : "behind the menu button"));
        smoke.Note("haptics.device", $"{_services.Haptics.Describe()} (API {_services.Haptics.ApiPresent}, device {_services.Haptics.DevicePresent})");
        smoke.Note("window", $"{_root.ActualWidth:0}×{_root.ActualHeight:0} DIP at {_root.XamlRoot.RasterizationScale:0.##}×");

        // The global switch mutes; the strength slider scales. Both through UI Automation, like a user.
        await Smoke.Wait(320);
        bool toggled = Smoke.Toggle(_hapticsSwitch);
        var muted = bus.Pulse(Waveform.Success, 1, PulseKind.Event, "smoke.switch");
        Smoke.Toggle(_hapticsSwitch);
        await Smoke.Wait(320);
        var live = bus.Pulse(Waveform.Success, 1, PulseKind.Event, "smoke.switch");
        smoke.Check("haptics.switch", toggled && muted.Outcome == PulseOutcome.Muted && live.Sent && _hapticsSwitch.IsOn,
            $"off: {muted.Outcome}, on again: {live.Outcome}");
        _strength.Value = 20;
        await Smoke.Wait(320);
        var weak = bus.Pulse(Waveform.Success, 1, PulseKind.Event, "smoke.strength");
        _strength.Value = 100;
        await Smoke.Wait(320);
        var strong = bus.Pulse(Waveform.Success, 1, PulseKind.Event, "smoke.strength");
        _strength.Value = 75;
        smoke.Check("haptics.strength", weak.Intensity < strong.Intensity && Math.Abs(bus.Strength - 0.75) < 1e-9,
            $"intensity {weak.Intensity:0.00} at 20%, {strong.Intensity:0.00} at 100%");
        await Smoke.Wait(60);
        smoke.Check("monitor.bars", _monitor.VisibleBars >= 4, $"{_monitor.VisibleBars} bars on the monitor");

        // What each page asked the bus for and what got sent, to check every prototype's "Feels" legend against.
        var requested = new Dictionary<string, HashSet<(Waveform Waveform, string Source)>>();
        var sent = new Dictionary<string, HashSet<Waveform>>();
        foreach (string tag in _options.SmokePages)
        {
            smoke.Page = tag;
            Navigate(tag);
            await Smoke.Wait(350);
            var page = Page(tag);
            smoke.Check("shown", ReferenceEquals(_current, page) && page.IsShown && page.Root.ActualWidth > 0 && page.Root.ActualHeight > 0,
                $"{page.Root.ActualWidth:0}×{page.Root.ActualHeight:0}");
            smoke.Check("nav.selected", ReferenceEquals(_nav.SelectedItem, _items[tag]));
            long mark = bus.Mark;
            try
            {
                await page.SmokeAsync(smoke);
            }
            catch (Exception exception)
            {
                smoke.Check("smoke.ran", false, exception.ToString());
            }
            smoke.Note("pulses", smoke.Summary(mark));
            await smoke.CaptureAsync(tag);
            requested[tag] = bus.Since(mark).Select(e => (e.Waveform, e.Source)).ToHashSet();
            sent[tag] = smoke.Sent(mark).Select(e => e.Waveform).ToHashSet();
        }

        // A prototype's legend must match what it does: every listed waveform sent at least once, every pulse the page requested
        // explained by a row naming its waveform and source, and every waveform and source a row names requested.
        smoke.Page = "claims";
        foreach (var prototype in UseCases.Prototypes.Where(p => sent.ContainsKey(p.Id)))
        {
            var missing = prototype.Feels.Except(sent[prototype.Id]).ToList();
            var unexplained = requested[prototype.Id].Where(p => !prototype.Explains(p.Waveform, p.Source)).ToList();
            var unheard = prototype.Claims.Except(requested[prototype.Id]).ToList();
            static string List(IEnumerable<Waveform> waveforms) => string.Join(", ", waveforms.Select(w => Waveforms.Info(w).Name));
            static string Pairs(IEnumerable<(Waveform Waveform, string Source)> pairs) =>
                string.Join(", ", pairs.Select(p => $"{Waveforms.Info(p.Waveform).Name} from {p.Source}"));
            smoke.Check(prototype.Id, missing.Count == 0 && unexplained.Count == 0 && unheard.Count == 0,
                $"lists {List(prototype.Feels)} from {prototype.Claims.Count} waveform-source pairs"
                + (missing.Count > 0 ? $"; never sent: {List(missing)}" : "")
                + (unexplained.Count > 0 ? $"; unexplained: {Pairs(unexplained)}" : "")
                + (unheard.Count > 0 ? $"; never requested: {Pairs(unheard)}" : ""));
        }

        smoke.Page = "audio";
        if (_services.Audio.Running)
        {
            long before = _services.Audio.Quanta;
            await Smoke.Wait(400);
            long rendered = _services.Audio.Quanta - before;
            smoke.Check("audio.rendering", rendered > 0 && _services.Audio.Errors == 0, $"{rendered} quanta in 400 ms, {_services.Audio.Errors} errors; {_services.Audio.Status}");
        }
        else smoke.Note("audio", _services.Audio.Status);

        smoke.Page = "app";
        Navigate("home");
        await Smoke.Wait(200);
        var frames = FrameStats;
        smoke.Check("frames.ran", frames.Frames > 120, $"{frames.Frames} frames");
        smoke.Check("frames.budget", frames.MeanMs < 4, $"mean {frames.MeanMs:0.000} ms, max {frames.MaxMs:0.0} ms of work a frame");
        smoke.Check("frames.errors", frames.Errors == 0, $"{frames.Errors} errors");
        smoke.Check("haptics.exceptions", _services.Haptics.Exceptions == 0, _services.Haptics.LastError ?? "none");
        if (_options.SimulateNoDevice)
        {
            // With no device every pulse is still decided, counted and drawn, but none may reach Windows.
            var haptics = _services.Haptics;
            smoke.Check("haptics.no-device", !haptics.DevicePresent && !haptics.Available && haptics.Attempts == 0 && bus.Stats.Sent > 0,
                $"{bus.Stats.Sent:N0} pulses shown, {haptics.Attempts} device calls; \"{haptics.Describe()}\"");
        }
        smoke.Check("unhandled", Program.UnhandledCount == 0, $"{Program.UnhandledCount} unhandled UI exceptions");
    }

    private string WriteSmokeReport(Smoke smoke, TimeSpan elapsed)
    {
        var haptics = _services.Haptics;
        var stats = _services.Bus.Stats;
        var frames = FrameStats;
        var checks = new JsonArray();
        foreach (var c in smoke.Checks)
            checks.Add(new JsonObject { ["page"] = c.Page, ["name"] = c.Name, ["passed"] = c.Passed, ["detail"] = c.Detail });
        var notes = new JsonArray();
        foreach (var n in smoke.Notes) notes.Add(new JsonObject { ["page"] = n.Page, ["name"] = n.Name, ["detail"] = n.Detail });
        var byWaveform = new JsonObject();
        foreach (var (waveform, count) in stats.SentByWaveform.OrderByDescending(p => p.Value)) byWaveform[waveform.ToString()] = count;
        var report = new JsonObject
        {
            ["app"] = "Surface Haptics Showcase",
            ["mode"] = "smoke",
            ["version"] = typeof(MainWindow).Assembly.GetName().Version?.ToString(),
            ["os"] = Environment.OSVersion.VersionString,
            ["architecture"] = RuntimeInformation.ProcessArchitecture.ToString(),
            ["device"] = SelfTest.DeviceModel(),
            ["window"] = WindowSize(),
            ["passed"] = smoke.Failed == 0 && Program.UnhandledCount == 0,
            ["checksPassed"] = smoke.Passed,
            ["checksFailed"] = smoke.Failed,
            ["seconds"] = Math.Round(elapsed.TotalSeconds, 1),
            ["haptics"] = new JsonObject
            {
                ["status"] = haptics.Describe(),
                ["simulatedNoDevice"] = haptics.Simulated,
                ["apiPresent"] = haptics.ApiPresent,
                ["devicePresent"] = haptics.DevicePresent,
                ["attempts"] = haptics.Attempts,
                ["accepted"] = haptics.Accepted,
                ["refused"] = haptics.Refused,
                ["exceptions"] = haptics.Exceptions,
            },
            ["bus"] = new JsonObject
            {
                ["sent"] = stats.Sent,
                ["delivered"] = stats.Delivered,
                ["heldBack"] = stats.Dropped,
                ["muted"] = stats.Count(PulseOutcome.Muted),
                ["sentByWaveform"] = byWaveform,
            },
            ["audio"] = new JsonObject
            {
                ["running"] = _services.Audio.Running,
                ["status"] = _services.Audio.Status,
                ["latencyMs"] = Math.Round(_services.Audio.LatencyMs, 2),
                ["quanta"] = _services.Audio.Quanta,
            },
            ["frames"] = new JsonObject
            {
                ["count"] = frames.Frames,
                ["meanWorkMs"] = Math.Round(frames.MeanMs, 3),
                ["maxWorkMs"] = Math.Round(frames.MaxMs, 2),
                ["errors"] = frames.Errors,
            },
            ["unhandled"] = Program.UnhandledCount,
            ["screenshots"] = _options.ScreenshotDirectory,
            ["checks"] = checks,
            ["notes"] = notes,
        };
        string path = _options.ReportPath ?? Path.Combine(AppPaths.ReportsDirectory, "smoke.json");
        try { AppPaths.WriteJsonAtomic(path, report); }
        catch (Exception exception) { AppPaths.LogError("Smoke report", exception); }
        return path;
    }

    /// <summary>Saves the window's content as a PNG, and checks the image isn't blank.</summary>
    private async Task CaptureAsync(string name)
    {
        if (_options.ScreenshotDirectory is not { } directory || _smoke is not { } smoke) return;
        try
        {
            Directory.CreateDirectory(directory);
            await Smoke.Wait(150);
            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync(_root).AsTask().WaitAsync(TimeSpan.FromSeconds(60));
            byte[] pixels = (await bitmap.GetPixelsAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(60))).ToArray();
            int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
            int colors = CountColors(pixels);
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            double dpi = 96 * (_root.XamlRoot?.RasterizationScale ?? 1);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)width, (uint)height, dpi, dpi, pixels);
            await encoder.FlushAsync();
            var bytes = new byte[stream.Size];
            using (var reader = new DataReader(stream.GetInputStreamAt(0)))
            {
                await reader.LoadAsync((uint)stream.Size);
                reader.ReadBytes(bytes);
            }
            string path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path + ".tmp", bytes);
            File.Move(path + ".tmp", path, overwrite: true);
            smoke.Check("screenshot", width > 600 && height > 400 && colors >= 12, $"{name}.png {width}×{height}, {colors}+ colors, {bytes.Length / 1024:N0} KB");
        }
        catch (Exception exception)
        {
            smoke.Check("screenshot", false, $"{name}: {exception.Message}");
        }
    }

    /// <summary>Distinct colors in a sample of the image, up to 64: a blank or failed render has one or two.</summary>
    private static int CountColors(byte[] bgra)
    {
        var seen = new HashSet<int>();
        for (int i = 0; i + 3 < bgra.Length && seen.Count < 64; i += 4 * 97)
            seen.Add(BitConverter.ToInt32(bgra, i));
        return seen.Count;
    }
}
