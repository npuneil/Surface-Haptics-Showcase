using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using HapticsShowcase.App.Views.Controls;
using HapticsShowcase.App.Views.Pages;
using Windows.Graphics;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views;

/// <summary>
/// The shell: navigation, the page host, and the pulse monitor strip with the global Haptics, Strength and Sound controls. Runs
/// the frame loop only while something needs it (a page animating, or pulses still scrolling across the monitor).
/// </summary>
internal sealed partial class MainWindow : Window
{
    internal const double DefaultWidth = 1440, DefaultHeight = 900;
    private const double MinimumWidth = 1100, MinimumHeight = 700;

    /// <summary>
    /// Below this window width the nav pane shrinks to its icons, so a page never gets less than about 1,040 DIP: wide enough for
    /// its canvas and its side column. A menu button then opens the full pane over the page.
    /// </summary>
    private const double ExpandedNavWidth = 1360;

    private readonly AppOptions _options;
    private readonly Services _services;
    private readonly Grid _root = new() { Background = Paper, RequestedTheme = ElementTheme.Light };
    private readonly NavigationView _nav = new();
    private readonly Grid _host = new();
    private readonly PulseMonitor _monitor;
    private readonly Dictionary<string, ShowcasePage> _pages = [];
    private readonly Dictionary<string, NavigationViewItem> _items = [];
    private readonly TextBlock _deviceStatus = Id(Small(""), "status-device");
    private readonly TextBlock _audioStatus = Id(Small(""), "status-audio");
    private FrameworkElement? _paneHeader;
    private FrameworkElement? _paneFooter;
    private string? _audioTip;
    private readonly ToggleSwitch _hapticsSwitch;
    private readonly ToggleSwitch _soundSwitch;
    private readonly Slider _strength;
    private readonly DispatcherQueueTimer _statusTimer;
    private ShowcasePage? _current;
    private bool _framing;
    private bool _warmUpStarted;
    private long _frames;
    private double _frameWorkMs;
    private double _frameWorkMaxMs;
    private int _frameErrors;

    internal MainWindow(AppOptions options)
    {
        _options = options;
        _services = new Services(options);
        _monitor = new PulseMonitor(_services.Bus);
        Title = "Surface Haptics Showcase";

        _hapticsSwitch = Toggle("haptics-enabled", "Haptics", true);
        _hapticsSwitch.Toggled += (_, _) => _services.Bus.Enabled = _hapticsSwitch.IsOn;
        _soundSwitch = Toggle("sound-enabled", "Sound", !options.Smoke);
        _soundSwitch.Toggled += (_, _) => { _services.Mixer.Muted = !_soundSwitch.IsOn; RefreshStatus(); };
        _strength = Named(new Slider
        {
            Header = "Strength",
            Minimum = 0,
            Maximum = 100,
            StepFrequency = 5,
            Value = _services.Bus.Strength * 100,
            Width = 132,
        }, "haptics-strength", "Haptic strength");
        _strength.ValueChanged += (_, e) => _services.Bus.Strength = e.NewValue / 100.0;

        BuildShell();
        Content = _root;

        _services.FramesWanted += StartFrames;
        _services.NavigateRequested += Navigate;
        _services.Bus.Pulsed += _ => StartFrames();
        _services.WarmUpRequested += WarmUp;
        _root.Loaded += OnLoaded;
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated) WarmUp();
            else _services.Deactivate();
        };
        Closed += OnClosed;
        SetUpWindow();

        _statusTimer = DispatcherQueue.CreateTimer();
        _statusTimer.Interval = TimeSpan.FromMilliseconds(500);
        _statusTimer.Tick += (_, _) => RefreshStatus();
        _statusTimer.Start();
        RefreshStatus();
        Navigate(options.Page ?? "home");
    }

    internal Services Services => _services;

    /// <summary>Frames the loop has run, and the work each took (page Tick plus monitor), for the smoke report.</summary>
    internal (long Frames, double MeanMs, double MaxMs, int Errors) FrameStats => (_frames, _frames == 0 ? 0 : _frameWorkMs / _frames, _frameWorkMaxMs, _frameErrors);

    private void BuildShell()
    {
        _nav.PaneDisplayMode = NavigationViewPaneDisplayMode.Auto;
        _nav.ExpandedModeThresholdWidth = ExpandedNavWidth;
        _nav.CompactModeThresholdWidth = 0;
        _nav.OpenPaneLength = 272;
        _nav.IsSettingsVisible = false;
        _nav.IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed;
        _nav.IsPaneToggleButtonVisible = false;
        _nav.IsTitleBarAutoPaddingEnabled = false;
        _nav.PaneHeader = _paneHeader = Set(Stack(2,
            Eyebrow("Surface"),
            Set(H3("Haptics Showcase"), t => t.FontSize = 18),
            Small("Feel it on the touchpad")), s => s.Margin = new Thickness(16, 14, 16, 10));

        AddNav("home", "Home");
        _nav.MenuItems.Add(new NavigationViewItemHeader { Content = "Consumer" });
        foreach (var p in UseCases.Prototypes.Where(p => p.Segment == Segment.Consumer)) AddNav(p.Id, p.Title);
        _nav.MenuItems.Add(new NavigationViewItemHeader { Content = "Commercial" });
        foreach (var p in UseCases.Prototypes.Where(p => p.Segment == Segment.Commercial)) AddNav(p.Id, p.Title);
        _nav.MenuItems.Add(new NavigationViewItemHeader { Content = "Explore" });
        AddNav("usecases", "Top 25 use cases");
        AddNav("lab", "Haptics lab");
        AddNav("about", "About");

        _deviceStatus.TextWrapping = TextWrapping.Wrap;
        _audioStatus.TextWrapping = TextWrapping.Wrap;
        _nav.PaneFooter = _paneFooter = Set(Stack(6,
            Set(Text("DEVICE", 11, Muted, FontWeights.SemiBold), t => t.CharacterSpacing = 80),
            _deviceStatus,
            _audioStatus), s => s.Margin = new Thickness(16, 8, 16, 14));
        _nav.DisplayModeChanged += (_, _) => ShowPaneText(false);
        _nav.PaneOpening += (_, _) => ShowPaneText(true);
        _nav.PaneClosing += (_, _) => ShowPaneText(false);
        _nav.SelectionChanged += (_, e) =>
        {
            if (e.SelectedItem is NavigationViewItem { Tag: string tag }) ShowPage(tag);
        };

        // The strip at the bottom: what was pulsed, and the switches that change it, side by side.
        var controls = Row(14, _hapticsSwitch, _strength, _soundSwitch);
        controls.VerticalAlignment = VerticalAlignment.Center;
        var strip = Columns(0, [-1, 0], _monitor, Set(new Border
        {
            Child = controls,
            Background = Night,
            Padding = new Thickness(4, 2, 20, 6),
            RequestedTheme = ElementTheme.Dark,
        }, b => b.VerticalAlignment = VerticalAlignment.Stretch));
        strip.Background = Night;
        _nav.Content = Rows(0, [-1, 0], _host, strip);
        _root.Children.Add(_nav);
    }

    /// <summary>
    /// The pane's title and device status need its full width: shown while it's expanded or opened over the page, hidden while it's
    /// just icons (each item then shows its name as a tooltip). The menu button appears only when the pane can be opened.
    /// </summary>
    private void ShowPaneText(bool opening)
    {
        bool expanded = _nav.DisplayMode == NavigationViewDisplayMode.Expanded;
        if (_nav.IsPaneToggleButtonVisible == expanded) _nav.IsPaneToggleButtonVisible = !expanded;
        var state = expanded || opening ? Visibility.Visible : Visibility.Collapsed;
        foreach (var part in new[] { _paneHeader, _paneFooter })
            if (part is not null && part.Visibility != state) part.Visibility = state;
    }

    private void AddNav(string tag, string label)
    {
        var item = Named(new NavigationViewItem
        {
            Content = label,
            Tag = tag,
            Icon = new FontIcon { Glyph = PageGlyph(tag), FontFamily = Icons },
        }, "nav-" + tag, label);
        _items[tag] = item;
        _nav.MenuItems.Add(item);
    }

    internal void Navigate(string tag)
    {
        if (!_items.TryGetValue(tag, out var item)) return;
        if (!ReferenceEquals(_nav.SelectedItem, item)) _nav.SelectedItem = item;
        else ShowPage(tag);
    }

    internal ShowcasePage? CurrentPage => _current;

    internal ShowcasePage Page(string tag)
    {
        if (_pages.TryGetValue(tag, out var page)) return page;
        page = tag switch
        {
            "home" => new HomePage(_services),
            "dj" => new DjPage(_services),
            "safe" => new SafePage(_services),
            "fabric" => new FabricPage(_services),
            "radiology" => new RadiologyPage(_services),
            "trading" => new TradingPage(_services),
            "layout" => new LayoutPage(_services),
            "usecases" => new UseCasesPage(_services),
            "lab" => new LabPage(_services),
            "about" => new AboutPage(_services),
            _ => throw new ArgumentOutOfRangeException(nameof(tag), tag, "No such page."),
        };
        _pages[tag] = page;
        return page;
    }

    private void ShowPage(string tag)
    {
        var page = Page(tag);
        if (ReferenceEquals(page, _current)) return;
        try { _current?.Hide(); }
        catch (Exception exception) { AppPaths.LogError($"Leaving {_current?.Tag}", exception); }
        _current = page;
        _host.Children.Clear();
        try
        {
            _host.Children.Add(page.Root);
            page.Show();
        }
        catch (Exception exception)
        {
            // A page that fails to build shows why instead of taking the app down.
            AppPaths.LogError($"Showing {tag}", exception);
            _host.Children.Clear();
            _host.Children.Add(Ui.Page(CardBorder(Stack(8, H2("This page hit a problem"), Body(exception.Message), Small(AppPaths.LogFile)))));
        }
        StartFrames();
    }

    private void StartFrames()
    {
        if (_framing) return;
        _framing = true;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, object e)
    {
        long started = Stopwatch.GetTimestamp();
        double now = Clock.NowMs;
        bool keep = false;
        try
        {
            if (_current is { IsShown: true } page)
            {
                page.Tick(now);
                keep = page.WantsFrames;
                _monitor.Blind = page.HidesPulses;
            }
            keep |= _monitor.Update(now);
        }
        catch (Exception exception)
        {
            if (++_frameErrors <= 3) AppPaths.LogError("Frame", exception);
        }
        double work = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _frames++;
        _frameWorkMs += work;
        _frameWorkMaxMs = Math.Max(_frameWorkMaxMs, work);
        if (!keep)
        {
            CompositionTarget.Rendering -= OnRendering;
            _framing = false;
        }
    }

    /// <summary>Haptics need one accepted call before the first real pulse is felt; start the bounded warm-up when input is likely.</summary>
    private void WarmUp()
    {
        if (_services.Haptics.WarmedUp) return;
        _warmUpStarted = true;
        _services.Haptics.WarmUp(DispatcherQueue);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _root.Loaded -= OnLoaded;
        try
        {
            await _services.Audio.StartAsync();
            AppPaths.Log($"Started: {_services.Haptics.Describe()} {_services.Audio.Status}");
            RefreshStatus();
            if (_options.Smoke) await RunSmokeAsync();
        }
        catch (Exception exception)
        {
            AppPaths.LogError("Loaded", exception);
            if (_options.Smoke)
            {
                Program.ExitCode = 1;
                Application.Current.Exit();
            }
        }
    }

    private void RefreshStatus()
    {
        var haptics = _services.Haptics;
        _deviceStatus.Text = haptics.Describe();
        _deviceStatus.Foreground = haptics.Available ? Muted : AmberInk;
        var audio = _services.Audio;
        _audioStatus.Text = audio.Running
            ? $"Sound {(_services.Mixer.Muted ? "off" : "on")}: {audio.SampleRate / 1000.0:0.#} kHz, {audio.QuantumSamples * 1000.0 / Math.Max(1, audio.SampleRate):0.#} ms buffer"
            : audio.Status;
        if (!string.Equals(_audioTip, audio.Status, StringComparison.Ordinal))
        {
            _audioTip = audio.Status;
            ToolTipService.SetToolTip(_audioStatus, audio.Status);
        }
        if (_warmUpStarted && haptics.WarmedUp) _warmUpStarted = false;
    }

    private void SetUpWindow()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        double scale = Math.Max(1, Native.GetDpiForWindow(hwnd) / 96.0);
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double dipWidth = _options.Width ?? DefaultWidth, dipHeight = _options.Height ?? DefaultHeight;
        int width = (int)Math.Min(area.Width, Math.Round(dipWidth * scale));
        int height = (int)Math.Min(area.Height, Math.Round(dipHeight * scale));
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)Math.Min(width, Math.Round(Math.Min(MinimumWidth, dipWidth) * scale));
            presenter.PreferredMinimumHeight = (int)Math.Min(height, Math.Round(Math.Min(MinimumHeight, dipHeight) * scale));
            if (!_options.Windowed && !_options.Smoke) presenter.Maximize();
        }
        string icon = Path.Combine(AppPaths.AssetsDirectory, "AppIcon.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        if (_smoke is { } smoke && !_smokeReported)
        {
            try { AbandonSmoke(smoke); }
            catch (Exception exception) { AppPaths.LogError("Smoke report on close", exception); Program.ExitCode = 1; }
        }
        _statusTimer.Stop();
        if (_framing) CompositionTarget.Rendering -= OnRendering;
        _framing = false;
        try { _current?.Hide(); }
        catch (Exception exception) { AppPaths.LogError("Closing", exception); }
        _services.Dispose();
    }
}
