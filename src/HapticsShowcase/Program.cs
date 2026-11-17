using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace HapticsShowcase.App;

internal static class Program
{
    internal const string AppUserModelId = "Microsoft.Surface.HapticsShowcase";

    internal static int ExitCode { get; set; }

    internal static int UnhandledCount;

    [STAThread]
    private static int Main(string[] args)
    {
        var us = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = us;
        _ = Native.SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        // XAML's own handler (in ShowcaseApp) covers the UI thread; these log what happens off it before the process goes down.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppPaths.LogError("Unhandled exception" + (e.IsTerminating ? " (terminating)" : ""), e.ExceptionObject as Exception ?? new InvalidOperationException($"{e.ExceptionObject}"));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Interlocked.Increment(ref UnhandledCount);
            AppPaths.LogError("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
        var options = AppOptions.Parse(args);
        if (options.Problems.Count > 0)
        {
            _ = Native.AttachConsole(-1);
            foreach (string problem in options.Problems) Console.Error.WriteLine(problem);
            Console.Error.WriteLine(AppOptions.Usage);
            return 2;
        }
        if (options.Help)
        {
            _ = Native.AttachConsole(-1);
            Console.WriteLine(AppOptions.Usage);
            return 0;
        }
        // Windows throttles windowless and background processes (EcoQoS); haptic timing and audio quanta must not be slowed.
        Native.OptOutOfPowerThrottling();
        try
        {
            if (options.SelfTest)
            {
                _ = Native.AttachConsole(-1);
                return SelfTest.Run(options);
            }
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(_ =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                GC.KeepAlive(new ShowcaseApp(options));
            });
            return ExitCode;
        }
        catch (Exception exception)
        {
            AppPaths.LogError("Main", exception);
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}

public sealed partial class ShowcaseApp : Application
{
    private readonly AppOptions _options;
    private Views.MainWindow? _window;

    internal ShowcaseApp(AppOptions options)
    {
        _options = options;
        UnhandledException += (_, e) =>
        {
            Interlocked.Increment(ref Program.UnhandledCount);
            AppPaths.LogError("Unhandled UI exception", e.Exception);
            e.Handled = true;
        };
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new Views.MainWindow(_options);
        // Smoke runs show the window without taking focus, so they never interrupt whoever is using the PC.
        if (_options.Smoke) _window.AppWindow.Show(false);
        else _window.Activate();
    }
}
