using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace HapticsShowcase.App.Views;

/// <summary>Helpers for building the UI in code: the Fluent palette (indigo accent), type ramp, cards, pills, buttons and layout.</summary>
internal static class Ui
{
    internal static readonly SolidColorBrush Accent = Brush(0x5B, 0x5F, 0xC7);
    internal static readonly SolidColorBrush AccentDeep = Brush(0x44, 0x47, 0x91);
    internal static readonly SolidColorBrush AccentTint = Brush(0xEE, 0xEF, 0xFB);
    internal static readonly SolidColorBrush Paper = Brush(0xF6, 0xF6, 0xF9);
    internal static readonly SolidColorBrush Card = Brush(0xFF, 0xFF, 0xFF);
    internal static readonly SolidColorBrush Ink = Brush(0x1B, 0x1B, 0x22);
    internal static readonly SolidColorBrush Muted = Brush(0x5C, 0x5F, 0x6B);
    internal static readonly SolidColorBrush Line = Brush(0xE1, 0xE2, 0xEA);
    internal static readonly SolidColorBrush Faint = Brush(0xF0, 0xF0, 0xF5);
    internal static readonly SolidColorBrush AmberInk = Brush(0x7A, 0x4B, 0x00);
    internal static readonly SolidColorBrush AmberTint = Brush(0xFF, 0xF3, 0xD6);
    internal static readonly SolidColorBrush GreenInk = Brush(0x0E, 0x6B, 0x35);
    internal static readonly SolidColorBrush GreenTint = Brush(0xE3, 0xF4, 0xE8);
    internal static readonly SolidColorBrush GreyInk = Brush(0x5C, 0x5F, 0x66);
    internal static readonly SolidColorBrush GreyTint = Brush(0xEC, 0xED, 0xF0);
    internal static readonly SolidColorBrush RedInk = Brush(0xA4, 0x26, 0x2C);
    internal static readonly SolidColorBrush RedTint = Brush(0xFD, 0xE7, 0xE9);
    internal static readonly SolidColorBrush White = Brush(0xFF, 0xFF, 0xFF);
    internal static readonly SolidColorBrush Night = Brush(0x14, 0x15, 0x22);
    internal static readonly SolidColorBrush NightCard = Brush(0x1F, 0x20, 0x33);
    internal static readonly SolidColorBrush NightLine = Brush(0x34, 0x36, 0x52);
    internal static readonly SolidColorBrush NightMuted = Brush(0xA4, 0xA7, 0xC4);
    internal static readonly SolidColorBrush Transparent = new(Color.FromArgb(0, 0, 0, 0));

    internal static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    internal static readonly FontFamily Mono = new("Cascadia Mono, Cascadia Code, Consolas");
    internal static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private static readonly Dictionary<Waveform, SolidColorBrush> WaveBrushes = Waveforms.All.ToDictionary(w => w.Waveform, w => Hex(w.Color));
    private static readonly Dictionary<Waveform, SolidColorBrush> WaveTints = Waveforms.All.ToDictionary(w => w.Waveform, w => Hex(w.Color, 0x2E));

    internal static SolidColorBrush Brush(byte r, byte g, byte b, byte a = 255) => new(Color.FromArgb(a, r, g, b));

    internal static Color ColorOf(string hex, byte alpha = 255)
    {
        string h = hex.TrimStart('#');
        return h.Length == 6 && uint.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)
            ? Color.FromArgb(alpha, (byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : Color.FromArgb(alpha, 0x5B, 0x5F, 0xC7);
    }

    /// <summary>A "#RRGGBB" color, or the accent when it doesn't parse.</summary>
    internal static SolidColorBrush Hex(string hex, byte alpha = 255) => new(ColorOf(hex, alpha));

    /// <summary>The waveform's color from the haptic language (shared, do not mutate).</summary>
    internal static SolidColorBrush Wave(Waveform waveform) => WaveBrushes.TryGetValue(waveform, out var brush) ? brush : Accent;

    internal static SolidColorBrush WaveTint(Waveform waveform) => WaveTints.TryGetValue(waveform, out var brush) ? brush : AccentTint;

    internal static TextBlock Text(string value, double size = 14, Brush? foreground = null, FontWeight? weight = null) => new()
    {
        Text = value,
        FontSize = size,
        Foreground = foreground ?? Ink,
        FontWeight = weight ?? FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
    };

    internal static TextBlock Eyebrow(string value, Brush? color = null) =>
        Set(Text(value.ToUpperInvariant(), 12, color ?? Accent, FontWeights.SemiBold), t => t.CharacterSpacing = 100);

    internal static TextBlock H1(string value, Brush? color = null) =>
        Set(Text(value, 34, color ?? Ink, FontWeights.SemiBold), t => { t.FontFamily = Display; t.LineHeight = 42; });

    internal static TextBlock H2(string value, Brush? color = null) => Set(Text(value, 22, color ?? Ink, FontWeights.SemiBold), t => t.FontFamily = Display);

    internal static TextBlock H3(string value, Brush? color = null) => Text(value, 16, color ?? Ink, FontWeights.SemiBold);

    internal static TextBlock Body(string value, Brush? color = null) => Set(Text(value, 14, color ?? Muted), t => t.LineHeight = 21);

    internal static TextBlock Small(string value, Brush? color = null) => Set(Text(value, 12, color ?? Muted), t => t.LineHeight = 17);

    internal static TextBlock Code(string value, double size = 12.5, Brush? color = null) =>
        Set(Text(value, size, color ?? Ink), t => { t.FontFamily = Mono; t.LineHeight = size * 1.45; t.IsTextSelectionEnabled = true; });

    /// <summary>A big measured number with its label underneath. The number's AutomationId is <paramref name="id"/>.</summary>
    internal static StackPanel Stat(string value, string label, string? id = null, Brush? color = null)
    {
        var number = Set(Text(value, 26, color ?? Ink, FontWeights.SemiBold), t => { t.FontFamily = Display; t.TextWrapping = TextWrapping.NoWrap; });
        if (id is not null) Id(number, id);
        return Stack(0, number, Small(label, color is null ? null : NightMuted));
    }

    internal static TextBlock StatValue(StackPanel stat) => (TextBlock)stat.Children[0];

    internal static Border CardBorder(UIElement child, double padding = 20, Brush? background = null, Brush? border = null) => new()
    {
        Child = child,
        Background = background ?? Card,
        BorderBrush = border ?? Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(padding),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };

    internal static Border Pill(string text, Brush background, Brush foreground) => new()
    {
        Background = background,
        CornerRadius = new CornerRadius(999),
        Padding = new Thickness(10, 3, 10, 4),
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        Child = Set(Text(text, 12, foreground, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap),
    };

    internal static void SetPill(Border pill, string text, Brush background, Brush foreground)
    {
        pill.Background = background;
        if (pill.Child is TextBlock t)
        {
            t.Text = text;
            t.Foreground = foreground;
        }
    }

    /// <summary>A waveform's name on its own tint, with a dot in its color: the legend of the haptic language.</summary>
    internal static Border WaveChip(Waveform waveform, string? label = null)
    {
        var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 8, Height = 8, Fill = Wave(waveform), VerticalAlignment = VerticalAlignment.Center };
        return new Border
        {
            Background = WaveTint(waveform),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 2, 10, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Row(6, dot, Set(Text(label ?? Waveforms.Info(waveform).Name, 12, Ink, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap)),
        };
    }

    internal static Button Primary(string label) => new()
    {
        Content = label,
        Style = (Style)Application.Current.Resources["AccentButtonStyle"],
        Padding = new Thickness(18, 9, 18, 10),
        FontWeight = FontWeights.SemiBold,
        CornerRadius = new CornerRadius(8),
    };

    internal static Button Secondary(string label) => new()
    {
        Content = label,
        Padding = new Thickness(16, 8, 16, 9),
        CornerRadius = new CornerRadius(8),
    };

    internal static StackPanel Stack(double spacing, params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = spacing };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    internal static StackPanel Row(double spacing, params UIElement[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    /// <summary>Wrapping row of chips or pills.</summary>
    internal static WrapPanel Wrap(double spacing, IEnumerable<UIElement> children)
    {
        var panel = new WrapPanel { Spacing = spacing };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    /// <summary>A fixed leading element (icon or pill) followed by content that wraps within the remaining width.</summary>
    internal static Grid Lead(double spacing, FrameworkElement lead, FrameworkElement content)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lead.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(content, 1);
        grid.Children.Add(lead);
        grid.Children.Add(content);
        return grid;
    }

    /// <summary>Content that takes the remaining width, followed by a fixed trailing element (a pill or a button).</summary>
    internal static Grid Trail(double spacing, FrameworkElement content, FrameworkElement trail)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        trail.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(trail, 1);
        grid.Children.Add(content);
        grid.Children.Add(trail);
        return grid;
    }

    /// <summary>A grid of columns: positive numbers are pixel widths, negative are star weights (−1 = 1*), 0 is Auto.</summary>
    internal static Grid Columns(double spacing, double[] widths, params FrameworkElement[] children)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        foreach (double w in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w > 0 ? new GridLength(w) : w < 0 ? new GridLength(-w, GridUnitType.Star) : GridLength.Auto });
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    /// <summary>A grid of rows: positive numbers are pixel heights, negative are star weights, 0 is Auto.</summary>
    internal static Grid Rows(double spacing, double[] heights, params FrameworkElement[] children)
    {
        var grid = new Grid { RowSpacing = spacing };
        foreach (double h in heights)
            grid.RowDefinitions.Add(new RowDefinition { Height = h > 0 ? new GridLength(h) : h < 0 ? new GridLength(-h, GridUnitType.Star) : GridLength.Auto });
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetRow(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    internal static T Id<T>(T element, string id) where T : DependencyObject
    {
        AutomationProperties.SetAutomationId(element, id);
        return element;
    }

    internal static T Named<T>(T element, string id, string name) where T : DependencyObject
    {
        AutomationProperties.SetAutomationId(element, id);
        AutomationProperties.SetName(element, name);
        return element;
    }

    internal static T Set<T>(T value, Action<T> configure)
    {
        configure(value);
        return value;
    }

    /// <summary>A scrolling document page. Never put a haptic surface in one: the scroller's touchpad panning swallows its input.</summary>
    internal static ScrollViewer Page(UIElement content) => new()
    {
        Content = new Border
        {
            Child = content,
            Padding = new Thickness(36, 24, 36, 44),
            MaxWidth = 1320,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        },
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    /// <summary>A fixed (non-scrolling) prototype page: a header, then a body that fills the window.</summary>
    internal static Grid Stage(string eyebrow, string title, string summary, FrameworkElement body, FrameworkElement? headerTrail = null)
    {
        var header = Stack(2, Eyebrow(eyebrow), Set(H2(title), t => t.FontSize = 26),
            Set(Body(summary), t => { t.MaxWidth = 900; t.HorizontalAlignment = HorizontalAlignment.Left; }));
        FrameworkElement top = headerTrail is null ? header : Trail(24, header, headerTrail);
        var grid = Rows(16, [0, -1], top, body);
        grid.Padding = new Thickness(28, 18, 28, 16);
        return grid;
    }

    internal static FontIcon Glyph(string glyph, double size = 16, Brush? color = null) =>
        new() { Glyph = glyph, FontSize = size, Foreground = color ?? Accent, FontFamily = Icons };

    /// <summary>A page's icon, shared by the nav pane and the cards that open it.</summary>
    internal static string PageGlyph(string tag) => tag switch
    {
        "home" => "\uE80F",
        "dj" => "\uE8D6",
        "safe" => "\uE72E",
        "fabric" => "\uE719",
        "radiology" => "\uE95E",
        "trading" => "\uE9D2",
        "layout" => "\uE809",
        "usecases" => "\uE8FD",
        "lab" => "\uE945",
        "about" => "\uE946",
        _ => "\uE7C3",
    };

    /// <summary>An icon in a tinted rounded square, for card and step headers.</summary>
    internal static Border GlyphTile(string glyph, double size = 18, Brush? background = null, Brush? color = null) => new()
    {
        Width = size * 2.2,
        Height = size * 2.2,
        CornerRadius = new CornerRadius(10),
        Background = background ?? AccentTint,
        Child = Set(Glyph(glyph, size, color), g => { g.HorizontalAlignment = HorizontalAlignment.Center; g.VerticalAlignment = VerticalAlignment.Center; }),
    };

    internal static TextBlock Bullet(string value, Brush? color = null) => Body("•  " + value, color);

    /// <summary>One line of a "What you feel" legend: the waveform's chip and what it means on this page.</summary>
    internal static Grid FeelRow(Waveform waveform, string text) => Columns(10, [92, -1], WaveChip(waveform), Small(text));

    /// <summary>A prototype's "What you feel" legend, from the catalog the smoke test and docs/HAPTIC-LANGUAGE.md read too.</summary>
    internal static StackPanel FeelLegend(string prototypeId) =>
        Stack(8, UseCases.Prototypes.Single(p => p.Id == prototypeId).Legend.Select(row => (UIElement)FeelRow(row.Waveform, row.Meaning)).ToArray());

    internal static string Plural(int count, string word, string? plural = null) => $"{count} {(count == 1 ? word : plural ?? word + "s")}";

    internal static ToggleSwitch Toggle(string id, string header, bool on, string onText = "On", string offText = "Off") =>
        Named(new ToggleSwitch { Header = header, IsOn = on, OnContent = onText, OffContent = offText, MinWidth = 0 }, id, header);
}

/// <summary>Lays children out left to right, wrapping to a new line when the row is full.</summary>
internal sealed class WrapPanel : Panel
{
    internal double Spacing { get; set; } = 8;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        double x = 0, y = 0, rowHeight = 0, width = 0;
        foreach (var child in Children)
        {
            child.Measure(new Windows.Foundation.Size(availableSize.Width, double.PositiveInfinity));
            var size = child.DesiredSize;
            if (x > 0 && x + size.Width > availableSize.Width)
            {
                y += rowHeight + Spacing;
                x = 0;
                rowHeight = 0;
            }
            x += size.Width + Spacing;
            rowHeight = Math.Max(rowHeight, size.Height);
            width = Math.Max(width, x - Spacing);
        }
        return new Windows.Foundation.Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), y + rowHeight);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        double x = 0, y = 0, rowHeight = 0;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (x > 0 && x + size.Width > finalSize.Width)
            {
                y += rowHeight + Spacing;
                x = 0;
                rowHeight = 0;
            }
            child.Arrange(new Windows.Foundation.Rect(x, y, size.Width, size.Height));
            x += size.Width + Spacing;
            rowHeight = Math.Max(rowHeight, size.Height);
        }
        return finalSize;
    }
}

/// <summary>Wraps equally sized cards into as many columns as fit, reflowing on resize so content never overlaps.</summary>
internal sealed class AdaptiveGrid : Grid
{
    private readonly List<FrameworkElement> _items = [];
    private readonly double _minItemWidth;
    private readonly int _maxColumns;
    private int _columns = -1;

    internal AdaptiveGrid(double minItemWidth, int maxColumns, double spacing = 16)
    {
        _minItemWidth = minItemWidth;
        _maxColumns = maxColumns;
        ColumnSpacing = spacing;
        RowSpacing = spacing;
        SizeChanged += (_, e) => Reflow(e.NewSize.Width);
    }

    internal int Count => _items.Count;

    internal AdaptiveGrid With(params FrameworkElement[] items)
    {
        foreach (var item in items) { _items.Add(item); Children.Add(item); }
        _columns = -1;
        Reflow(ActualWidth);
        return this;
    }

    private void Reflow(double width)
    {
        int columns = width <= 0 ? 1 : (int)Math.Floor((width + ColumnSpacing) / (_minItemWidth + ColumnSpacing));
        columns = Math.Clamp(columns, 1, Math.Max(1, Math.Min(_maxColumns, _items.Count)));
        if (columns == _columns) return;
        _columns = columns;
        ColumnDefinitions.Clear();
        RowDefinitions.Clear();
        for (int c = 0; c < columns; c++) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int rows = (_items.Count + columns - 1) / columns;
        for (int r = 0; r < rows; r++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < _items.Count; i++)
        {
            SetColumn(_items[i], i % columns);
            SetRow(_items[i], i / columns);
        }
    }
}
