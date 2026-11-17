using System.Diagnostics;
using HapticsShowcase.Catalog;
using HapticsShowcase.Haptics;

namespace HapticsShowcase.Tests;

/// <summary>
/// A small, dependency-free test runner (this machine's NuGet feed has no test frameworks). Every test drives the Core models
/// through a <see cref="HapticBus"/> on a fake clock, so timing rules are exact and runs are repeatable.
/// <c>--write-docs</c> regenerates the docs generated from code (<see cref="Docs"/>).
/// </summary>
internal static class Program
{
    private static readonly List<(string Name, Action Body)> Tests = [];

    /// <summary>The files in docs/ generated from code: <c>--write-docs</c> writes them, and a test fails if one is out of date.</summary>
    internal static readonly (string File, Func<string> Generate)[] Docs =
    [
        ("USE-CASES.md", UseCases.Markdown),
        ("HAPTIC-LANGUAGE.md", HapticLanguage.Markdown),
    ];

    private static int Main(string[] args)
    {
        if (args.Contains("--write-docs"))
        {
            string docs = Path.Combine(RepoRoot() ?? throw new InvalidOperationException("Run from inside the repo."), "docs");
            foreach (var (file, generate) in Docs)
            {
                string path = Path.Combine(docs, file);
                File.WriteAllText(path, generate());
                Console.WriteLine($"Wrote {path}");
            }
            return 0;
        }
        string? filter = args.SkipWhile(a => a != "--filter").Skip(1).FirstOrDefault();
        CoreTests.Register(Add);
        ScenarioTests.Register(Add);
        // Last, once the scenario tests have driven every model.
        Add("catalog: every pulse the scenario tests requested is in its prototype's legend", CoreTests.LegendsExplainRequests);

        int passed = 0, failed = 0;
        var total = Stopwatch.StartNew();
        foreach (var (name, body) in Tests)
        {
            if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            var watch = Stopwatch.StartNew();
            try
            {
                body();
                passed++;
                Console.WriteLine($"  PASS  {name} ({watch.Elapsed.TotalMilliseconds:0} ms)");
            }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine($"  FAIL  {name}: {(e is TestFailure ? e.Message : e.ToString())}");
            }
        }
        Console.WriteLine();
        Console.WriteLine($"{passed} passed, {failed} failed ({total.Elapsed.TotalSeconds:0.0} s)");
        return failed == 0 ? 0 : 1;
    }

    private static void Add(string name, Action body) => Tests.Add((name, body));

    internal static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "HapticsShowcase.Core"))) return dir.FullName;
        return null;
    }
}

internal sealed class TestFailure(string message) : Exception(message);

internal static class Assert
{
    public static void True(bool condition, string what)
    {
        if (!condition) throw new TestFailure(what);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new TestFailure($"{what}: expected {expected}, got {actual}");
    }

    public static void Near(double expected, double actual, double tolerance, string what)
    {
        if (!(Math.Abs(expected - actual) <= tolerance)) throw new TestFailure($"{what}: expected {expected} ± {tolerance}, got {actual}");
    }

    public static void InRange(double low, double high, double actual, string what)
    {
        if (!(actual >= low && actual <= high)) throw new TestFailure($"{what}: expected {low} to {high}, got {actual}");
    }
}

/// <summary>A bus on a fake clock with a recording output.</summary>
internal sealed class Rig
{
    /// <summary>Every waveform and source any rig's bus was asked for in this run, for the legend test that runs last.</summary>
    public static readonly HashSet<(Waveform Waveform, string Source)> Requested = [];

    public Rig()
    {
        Bus = new HapticBus(Output, () => Now);
        Bus.Pulsed += e => Requested.Add((e.Waveform, e.Source));
    }

    public double Now;

    public RecordingHapticOutput Output { get; } = new();

    public HapticBus Bus { get; }

    public List<HapticEvent> Since(long mark) => Bus.Since(mark);

    /// <summary>Pulses the bus passed to the device since <paramref name="mark"/>, optionally of one waveform.</summary>
    public List<HapticEvent> Sent(long mark = 1, Waveform? waveform = null) =>
        Bus.Since(mark).Where(e => e.Sent && (waveform is null || e.Waveform == waveform)).ToList();

    public int Count(Waveform waveform, long mark = 1) => Sent(mark, waveform).Count;

    public void Wait(double ms) => Now += ms;
}
