namespace HapticsShowcase.App;

/// <summary>Command-line options. Every test mode is a flag here, so the same exe is the demo and its own test rig.</summary>
public sealed class AppOptions
{
    public static readonly string[] PageTags = ["home", "dj", "safe", "fabric", "radiology", "trading", "layout", "usecases", "lab", "about"];

    public const string Usage = """
        Surface Haptics Showcase

          SurfaceHapticsShowcase.exe [options]

          --page <tag>            Open on a page: home, dj, safe, fabric, radiology, trading, layout, usecases, lab, about
          --windowed              Don't maximize the window
          --width <dip> --height <dip>
                                  Window size in DIP (implies --windowed)
          --smoke                 Drive every page through its own handlers, check what it pulsed, report and exit
          --smoke-pages <tags>    With --smoke: only these pages, comma-separated (e.g. dj,safe)
          --screenshots <folder>  With --smoke: also save a PNG of every page there
          --report <file>         With --smoke or --self-test: write the JSON report there
          --self-test             Headless: probe the haptics API, render audio muted, time the asset generators; exit 0 or 1
          --simulate-no-device    Act as if no haptic touchpad, pen or mouse is connected: pulses are shown, not felt
          --help                  This text
        """;

    public string? Page { get; private set; }

    public bool Windowed { get; private set; }

    public int? Width { get; private set; }

    public int? Height { get; private set; }

    public bool Smoke { get; private set; }

    /// <summary>The pages --smoke visits, in order: all of them unless --smoke-pages picked some.</summary>
    public IReadOnlyList<string> SmokePages { get; private set; } = PageTags;

    public string? ScreenshotDirectory { get; private set; }

    public string? ReportPath { get; private set; }

    public bool SelfTest { get; private set; }

    /// <summary>Run the way a PC without a haptic device does, to check that path on one that has one.</summary>
    public bool SimulateNoDevice { get; private set; }

    public bool Help { get; private set; }

    public List<string> Problems { get; } = [];

    public static AppOptions Parse(IReadOnlyList<string> args)
    {
        var options = new AppOptions();
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            string? Value()
            {
                if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) return args[++i];
                options.Problems.Add($"{arg} needs a value.");
                return null;
            }
            int? Dip()
            {
                string? text = Value();
                if (text is null) return null;
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dip) && dip is >= 320 and <= 8000) return dip;
                options.Problems.Add($"{arg} must be a whole number of DIP from 320 to 8000 (got \"{text}\").");
                return null;
            }
            switch (arg.ToLowerInvariant())
            {
                case "--page":
                    string? page = Value()?.ToLowerInvariant();
                    if (page is null) break;
                    if (PageTags.Contains(page)) options.Page = page;
                    else options.Problems.Add($"Unknown page \"{page}\". Pages: {string.Join(", ", PageTags)}.");
                    break;
                case "--windowed": options.Windowed = true; break;
                case "--width": options.Width = Dip(); options.Windowed = true; break;
                case "--height": options.Height = Dip(); options.Windowed = true; break;
                case "--smoke": options.Smoke = true; break;
                case "--exit-after-smoke": options.Smoke = true; break;
                case "--smoke-pages":
                    if (Value() is not { } list) break;
                    var pages = list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.ToLowerInvariant()).ToList();
                    var unknown = pages.Where(p => !PageTags.Contains(p)).ToList();
                    if (unknown.Count > 0) options.Problems.Add($"Unknown page{(unknown.Count == 1 ? "" : "s")} \"{string.Join(", ", unknown)}\". Pages: {string.Join(", ", PageTags)}.");
                    else if (pages.Count > 0) options.SmokePages = PageTags.Where(pages.Contains).ToList();
                    break;
                case "--screenshots": options.ScreenshotDirectory = Value() is { } dir ? Path.GetFullPath(dir) : null; break;
                case "--report": options.ReportPath = Value() is { } file ? Path.GetFullPath(file) : null; break;
                case "--self-test": options.SelfTest = true; break;
                case "--simulate-no-device": options.SimulateNoDevice = true; break;
                case "--help" or "-h" or "/?": options.Help = true; break;
                default: options.Problems.Add($"Unknown option \"{arg}\"."); break;
            }
        }
        if (options.ScreenshotDirectory is not null && !options.Smoke) options.Problems.Add("--screenshots needs --smoke.");
        if (!ReferenceEquals(options.SmokePages, PageTags) && !options.Smoke) options.Problems.Add("--smoke-pages needs --smoke.");
        if (options.Smoke && options.SelfTest) options.Problems.Add("Use --smoke or --self-test, not both.");
        return options;
    }
}
