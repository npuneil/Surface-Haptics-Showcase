namespace HapticsShowcase.App;

/// <summary>The app's folders (install and per-user data) and its log.</summary>
internal static class AppPaths
{
    private static readonly object LogGate = new();

    internal const string AppName = "SurfaceHapticsShowcase";

    internal static string BaseDirectory => AppContext.BaseDirectory;

    internal static string AssetsDirectory => Path.Combine(BaseDirectory, "Assets");

    internal static string DataRoot { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

    internal static string LogsDirectory => Ensure(Path.Combine(DataRoot, "logs"));

    internal static string ReportsDirectory => Ensure(Path.Combine(DataRoot, "reports"));

    internal static string LogFile => Path.Combine(LogsDirectory, $"showcase-{DateTime.Now:yyyyMMdd}.log");

    internal static string Ensure(string directory)
    {
        Directory.CreateDirectory(directory);
        return directory;
    }

    internal static void Log(string message)
    {
        try
        {
            lock (LogGate) File.AppendAllText(LogFile, $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void LogError(string context, Exception exception) => Log($"ERROR {context}: {exception}");

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    internal static void WriteJsonAtomic(string path, JsonNode value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, value.ToJsonString(Json));
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>One clock for the whole app: the haptic bus, every model and the frame loop agree on what "now" is.</summary>
internal static class Clock
{
    internal static double NowMs => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
}
