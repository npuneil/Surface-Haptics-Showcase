using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Draw;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Consumer prototype 3, Feel the Fabric: a product page whose swatch you can feel. A finger on the touchpad gliding the pointer
/// over it (or a haptic pen on the screen) crosses the fabric's raised features, each one a pulse: corduroy's ribs click one way
/// and go quiet the other, denim ticks across its twill, velvet is plush against the nap and smooth with it (and keeps the
/// trail), silk is almost nothing. The swatch is drawn from the same geometry the model feels, so what you see is what you feel.
/// </summary>
internal sealed class FabricPage : ShowcasePage
{
    private const double W = 640, H = 440, ThumbH = 44, RingSize = 28;

    private readonly FabricModel _model;
    private readonly VelvetNap _nap = new(W, H);
    private readonly Canvas _surface = new() { Width = W, Height = H, Background = Transparent };
    private readonly Image _image = new() { Width = W, Height = H, Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Shapes.Ellipse _ring = new() { Width = RingSize, Height = RingSize, StrokeThickness = 2.5, Stroke = White, Opacity = 0, IsHitTestVisible = false };
    private readonly Border _feltPill = Id(Pill("Glide over the fabric to feel it", Faint, Muted), "fabric-felt");
    private readonly StackPanel _crossed = Stat("0", "features crossed", "fabric-crossed");
    private readonly StackPanel _pulses = Stat("0", "haptic pulses", "fabric-pulses");
    private readonly StackPanel _speed = Stat("0", "DIP a second", "fabric-speed");
    private readonly StackPanel _bagStat = Stat("0", "in your bag", "fabric-bag");
    private readonly TextBlock _fabricName = Eyebrow("");
    private readonly TextBlock _product = Id(H2(""), "fabric-product");
    private readonly TextBlock _price = Set(H2(""), t => { t.VerticalAlignment = VerticalAlignment.Bottom; t.TextWrapping = TextWrapping.NoWrap; });
    private readonly TextBlock _hint = Id(Body(""), "fabric-hint");
    private readonly TextBlock _feel = Text("", 15, Ink, FontWeights.SemiBold);
    private readonly TextBlock _recipe = Small("");
    private readonly StackPanel _chips = Row(6);
    private readonly TextBlock _status = Id(Small("Your bag is empty."), "fabric-status");
    private readonly Dictionary<FabricKind, Button> _tiles = [];
    private readonly List<FabricInfo> _bag = [];
    private readonly List<double> _renders = [];
    private readonly List<double> _napRenders = [];
    private Viewbox? _view;
    private Button? _addButton;
    private Button? _smoothButton;
    private WriteableBitmap? _bitmap;
    private byte[] _pixels = [];
    private int _widthPx, _heightPx;
    private double _scale = 1;
    private (double X0, double Y0, double X1, double Y1)? _dirty;
    private bool _touching;
    private bool _watchingScale;
    private Point _last;
    private double _lastMoveMs = double.NegativeInfinity;
    private double _flashMs = double.NegativeInfinity;
    private int _pulseCount;
    private string? _pillText;

    internal FabricPage(Services services) : base(services)
    {
        _model = new FabricModel(Bus);
        Bus.Pulsed += OnPulsed;
    }

    internal override string Tag => "fabric";

    internal override bool WantsFrames => _dirty is not null || Bus.Now - _lastMoveMs < 300 || Bus.Now - _flashMs < 400;

    protected override FrameworkElement Build()
    {
        var body = Columns(20, [-1, 340], BuildSwatch(), BuildSide());
        var stage = Stage("Consumer · prototype 3", "Feel the Fabric",
            "Shop by touch. Rest a finger on the touchpad and glide the pointer over the swatch: corduroy's ribs click one way and go " +
            "quiet the other, denim ticks across its twill, velvet is plush against the nap, and silk is almost nothing.",
            body);
        ShowFabric();
        return stage;
    }

    private FrameworkElement BuildSwatch()
    {
        _surface.Children.Add(_image);
        _surface.Children.Add(new Shapes.Rectangle { Width = W, Height = H, Stroke = Line, StrokeThickness = 1, IsHitTestVisible = false });
        _surface.Children.Add(_ring);
        _surface.Clip = new RectangleGeometry { Rect = new Rect(0, 0, W, H) };
        _view = Named(new Viewbox { Child = _surface, Stretch = Stretch.Uniform }, "fabric-swatch", "Fabric swatch: glide over it to feel the texture");
        _surface.PointerEntered += (_, _) => Services.WarmUp();
        _surface.PointerMoved += OnMoved;
        _surface.PointerPressed += OnPressed;
        _surface.PointerReleased += OnReleased;
        _surface.PointerExited += (_, _) => Exit();
        _surface.PointerCanceled += (_, _) => Exit();
        _surface.PointerCaptureLost += (_, _) => Exit();
        _surface.Loaded += (_, _) =>
        {
            // Drawn at the display's own pixel density, and again if the window moves to a display with another.
            if (!_watchingScale && _surface.XamlRoot is { } xamlRoot)
            {
                _watchingScale = true;
                xamlRoot.Changed += (_, _) => RenderSwatch(force: false);
            }
            RenderSwatch(force: false);
        };

        var header = Trail(16, Stack(2, _fabricName, _product), _price);
        var stats = Columns(14, [-1, -1, -1, -1], _crossed, _pulses, _speed, _bagStat);
        return CardBorder(Rows(12, [0, -1, 0, 0], header, _view, _hint, Trail(16, stats, _feltPill)), 18);
    }

    private FrameworkElement BuildSide()
    {
        var tiles = new FrameworkElement[Fabrics.All.Count];
        for (int i = 0; i < tiles.Length; i++)
        {
            var info = Fabrics.All[i];
            var kind = info.Kind;
            var tile = Named(new Button
            {
                Padding = new Thickness(4, 4, 4, 6),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = Stack(4,
                    new Image { Source = Thumbnail(kind), Height = ThumbH, Stretch = Stretch.UniformToFill },
                    Set(Text(info.Name, 11.5, Ink, FontWeights.SemiBold), t =>
                    {
                        t.TextWrapping = TextWrapping.NoWrap;
                        t.TextTrimming = TextTrimming.CharacterEllipsis;
                        t.HorizontalAlignment = HorizontalAlignment.Center;
                    })),
            }, "fabric-" + kind.ToString().ToLowerInvariant(), info.Name);
            tile.Click += (_, _) => SelectFabric(kind);
            _tiles[kind] = tile;
            tiles[i] = tile;
        }
        var grid = Rows(8, [0, 0], Columns(8, [-1, -1, -1], tiles[0], tiles[1], tiles[2]), Columns(8, [-1, -1, -1], tiles[3], tiles[4], tiles[5]));

        _addButton = Id(Primary("Add to bag"), "fabric-add");
        _addButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _addButton.Click += (_, _) => AddToBag();
        _smoothButton = Id(Secondary("Smooth the pile"), "fabric-smooth");
        _smoothButton.Click += (_, _) => SmoothPile();

        var controls = CardBorder(Stack(12,
            Stack(8, H3("Fabrics"), grid),
            Stack(6, _feel, _chips, _recipe),
            Columns(8, [-1, 0], _addButton, _smoothButton),
            _status), 16);

        var legend = FeelLegend("fabric");

        var why = Stack(6,
            Bullet("Texture is what a product photo can't show. Each fabric here has its own feel, so the swatch answers \"what's it like?\""),
            Bullet("What you see is what you feel: the swatch is drawn from the same geometry the haptics follow."),
            Bullet("Texture has a direction, like the real thing: corduroy and denim go quiet when you trace along their grain."));

        var tips = Stack(6,
            Bullet("Rest a finger on the touchpad and glide: no click needed. Slow strokes feel best."),
            Bullet("Corduroy: across the ribs, then along them. Velvet: stroke up, then down, and look at the trail."),
            Bullet("Feel the leather, then the silk. A haptic pen on the screen feels the fabric too."));

        // Only text scrolls here: the swatch stays outside any ScrollViewer.
        var scroller = new ScrollViewer
        {
            Content = Stack(12,
                CardBorder(Stack(10, H3("What you feel"), legend), 16),
                CardBorder(Stack(6, H3("Why it matters"), why), 16),
                CardBorder(Stack(6, H3("Try it"), tips), 16)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        return Rows(12, [0, -1], controls, scroller);
    }

    private static WriteableBitmap Thumbnail(FabricKind kind)
    {
        const double scale = 2;
        int w = (int)(100 * scale), h = (int)(ThumbH * scale);
        var pixels = new byte[w * h * 4];
        FabricRenderer.Render(kind, pixels, w, h, scale);
        var bitmap = new WriteableBitmap(w, h);
        pixels.CopyTo(0, bitmap.PixelBuffer, 0, pixels.Length);
        bitmap.Invalidate();
        return bitmap;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_surface);
        // The touchpad moves the pointer with a finger on it; a pen or a finger on the screen feels the fabric only in contact.
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse && !point.IsInContact)
        {
            Exit();
            return;
        }
        StrokeTo(point.Position);
        e.Handled = true;
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse) return;
        _surface.CapturePointer(e.Pointer);
        StrokeTo(e.GetCurrentPoint(_surface).Position);
        e.Handled = true;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse) return;
        _surface.ReleasePointerCapture(e.Pointer);
        Exit();
    }

    /// <summary>The finger glides to <paramref name="p"/> (swatch DIP): the model feels what it crossed, and velvet's pile is brushed.</summary>
    internal void StrokeTo(Point p)
    {
        double x = Math.Clamp(p.X, 0, W), y = Math.Clamp(p.Y, 0, H), now = Bus.Now;
        _model.Move(x, y, now);
        if (_touching && _model.Fabric == FabricKind.Velvet && _nap.Brush(_last.X, _last.Y, x, y) is { } changed) Dirty(changed);
        _touching = true;
        _last = new Point(x, y);
        _lastMoveMs = now;
        Place(_ring, x - RingSize / 2, y - RingSize / 2);
        Services.WantFrames();
    }

    /// <summary>The finger left the swatch (or lifted): the next move starts a new stroke.</summary>
    internal void Exit()
    {
        _model.Lift();
        _touching = false;
        _ring.Opacity = 0;
    }

    internal void SelectFabric(FabricKind kind)
    {
        if (kind == _model.Fabric) return;
        _model.Fabric = kind;
        Exit();
        RenderSwatch();
        ShowFabric();
    }

    internal void AddToBag()
    {
        var info = Fabrics.Info(_model.Fabric);
        _bag.Add(info);
        _model.AddToBag();
        _status.Text = $"Added: {info.Product}. Your bag: {Plural(_bag.Count, "item")}, {Price(_bag.Sum(f => f.Price))}.";
        UpdateStats();
        Services.WantFrames();
    }

    internal void SmoothPile()
    {
        _nap.Reset();
        if (_model.Fabric == FabricKind.Velvet) RenderSwatch();
    }

    private void ShowFabric()
    {
        var info = Fabrics.Info(_model.Fabric);
        _fabricName.Text = info.Name.ToUpperInvariant();
        _product.Text = info.Product;
        _price.Text = Price(info.Price);
        _feel.Text = info.Feel;
        _recipe.Text = "How it's made to feel: " + info.Recipe + ".";
        _hint.Text = Hint(info.Kind);
        _chips.Children.Clear();
        foreach (var waveform in WavesOf(info.Kind)) _chips.Children.Add(WaveChip(waveform));
        if (_addButton is not null) _addButton.Content = $"Add to bag · {Price(info.Price)}";
        if (_smoothButton is not null) _smoothButton.Visibility = info.Kind == FabricKind.Velvet ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (kind, tile) in _tiles)
        {
            bool selected = kind == info.Kind;
            tile.BorderBrush = selected ? Accent : Line;
            tile.Background = selected ? AccentTint : Card;
        }
        _pillText = null;
        SetPill(_feltPill, "Glide over the fabric to feel it", Faint, Muted);
        UpdateStats();
    }

    private static string Hint(FabricKind kind) => kind switch
    {
        FabricKind.Corduroy => "Glide across the ribs, left and right: a click on each one. Up and down, along them, it's smooth.",
        FabricKind.Denim => "Glide across the diagonal twill: fine, even ticks, firmer on the odd thick slub yarn. Trace along a twill line and it goes quiet.",
        FabricKind.CableKnit => "Cross the cables: a firm bump at each edge and twist, and a faint purl texture in the channels between.",
        FabricKind.Leather => "Wander anywhere: an irregular grain, with a tick on every crease between the pebbles.",
        FabricKind.Velvet => "Stroke up, against the nap: a plush, dense grain. Stroke down, with it: smooth. The pile keeps your trail.",
        _ => "Almost nothing: a faint whisper now and then. Feel the leather, then come back to the silk.",
    };

    private static Waveform[] WavesOf(FabricKind kind) => kind switch
    {
        FabricKind.Corduroy => [Waveform.Click],
        FabricKind.CableKnit => [Waveform.Collide, Waveform.Hover],
        _ => [Waveform.Hover],
    };

    private static string Price(decimal price) => "$" + price.ToString("#,0", CultureInfo.InvariantCulture);

    private void OnPulsed(HapticEvent e)
    {
        if (!e.Source.StartsWith("fabric.", StringComparison.Ordinal) || !(e.Sent || e.Outcome == PulseOutcome.Muted)) return;
        _pulseCount++;
        _flashMs = e.TimeMs;
        _ring.Stroke = Wave(e.Waveform);
        string what = e.Source == "fabric.bag" ? "added to your bag" : _model.Fabric switch
        {
            FabricKind.Corduroy => "a rib",
            FabricKind.Denim => e.Requested >= 0.6 ? "a slub yarn" : "a twill line",
            FabricKind.CableKnit => e.Waveform == Waveform.Collide ? "a cable" : "the purl between",
            FabricKind.Leather => "a crease",
            FabricKind.Velvet => "against the nap",
            _ => "silk's whisper",
        };
        string text = $"{Waveforms.Info(e.Waveform).Name}: {what}";
        if (text == _pillText) return;
        _pillText = text;
        SetPill(_feltPill, text, WaveTint(e.Waveform), Ink);
    }

    internal override void Tick(double nowMs)
    {
        FlushNap();
        double age = nowMs - _flashMs;
        double rest = _touching ? 0.3 : 0;
        _ring.Opacity = _touching && age < 250 ? Math.Max(rest, 1 - age / 250) : rest;
        UpdateStats();
    }

    protected override void OnShown()
    {
        RenderSwatch(force: false);
        UpdateStats();
    }

    protected override void OnHidden() => Exit();

    private void UpdateStats()
    {
        SetText(StatValue(_crossed), _model.Crossings.ToString("#,0", CultureInfo.InvariantCulture));
        SetText(StatValue(_pulses), _pulseCount.ToString("#,0", CultureInfo.InvariantCulture));
        double speed = Bus.Now - _lastMoveMs < 200 ? _model.Speed : 0;
        SetText(StatValue(_speed), (Math.Round(speed / 10) * 10).ToString("#,0", CultureInfo.InvariantCulture));
        SetText(StatValue(_bagStat), _bag.Count.ToString(CultureInfo.InvariantCulture));
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    /// <summary>Draws the whole swatch. Without <paramref name="force"/>, only when the display's pixel density changed.</summary>
    private void RenderSwatch(bool force = true)
    {
        double scale = Math.Clamp(_surface.XamlRoot?.RasterizationScale ?? 2, 1, 3);
        int w = (int)Math.Round(W * scale), h = (int)Math.Round(H * scale);
        bool resized = _bitmap is null || w != _widthPx || h != _heightPx;
        if (!force && !resized) return;
        if (resized)
        {
            _bitmap = new WriteableBitmap(w, h);
            _pixels = new byte[w * h * 4];
            (_widthPx, _heightPx, _scale) = (w, h, w / W);
            _image.Source = _bitmap;
        }
        _dirty = null;
        long start = Stopwatch.GetTimestamp();
        FabricRenderer.Render(_model.Fabric, _pixels, _widthPx, _heightPx, _scale, _model.Fabric == FabricKind.Velvet ? _nap : null);
        _pixels.CopyTo(0, _bitmap!.PixelBuffer, 0, _pixels.Length);
        _bitmap.Invalidate();
        _renders.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    private void Dirty((double X, double Y, double Width, double Height) r) =>
        _dirty = _dirty is { } d
            ? (Math.Min(d.X0, r.X), Math.Min(d.Y0, r.Y), Math.Max(d.X1, r.X + r.Width), Math.Max(d.Y1, r.Y + r.Height))
            : (r.X, r.Y, r.X + r.Width, r.Y + r.Height);

    /// <summary>Redraws only the rows of velvet the strokes since the last frame brushed.</summary>
    private void FlushNap()
    {
        if (_dirty is not { } d || _bitmap is null) return;
        _dirty = null;
        if (_model.Fabric != FabricKind.Velvet) return;
        int x0 = (int)Math.Floor(d.X0 * _scale), x1 = (int)Math.Ceiling(d.X1 * _scale);
        int y0 = Math.Clamp((int)Math.Floor(d.Y0 * _scale), 0, _heightPx), y1 = Math.Clamp((int)Math.Ceiling(d.Y1 * _scale), 0, _heightPx);
        if (y1 <= y0) return;
        long start = Stopwatch.GetTimestamp();
        FabricRenderer.Render(FabricKind.Velvet, _pixels, _widthPx, _heightPx, _scale, _nap, x0, y0, x1, y1);
        int offset = y0 * _widthPx * 4;
        _pixels.CopyTo(offset, _bitmap.PixelBuffer, (uint)offset, (y1 - y0) * _widthPx * 4);
        _bitmap.Invalidate();
        _napRenders.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    /// <summary>The swatch's green channel at a DIP point: velvet's trail shows as lighter (with the nap) or deeper (against it).</summary>
    private int Green(double x, double y) => _pixels[((int)(y * _scale) * _widthPx + (int)(x * _scale)) * 4 + 1];

    private int SampledColors()
    {
        var seen = new HashSet<int>();
        for (int i = 0; i + 3 < _pixels.Length; i += 4 * 97) seen.Add(BitConverter.ToInt32(_pixels, i));
        return seen.Count;
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        var root = Root;
        smoke.Visible("swatch.visible", _view, root);
        smoke.Visible("tiles.visible", _tiles[FabricKind.Silk], root);
        smoke.Visible("add.visible", _addButton, root);
        smoke.Check("swatch.rendered", _bitmap is not null && _widthPx >= W && SampledColors() >= 32,
            $"{_widthPx}×{_heightPx} px ({_scale:0.##} a DIP), {SampledColors()} colors sampled");

        // A finger gliding over the swatch, 4 DIP a move, a frame apart (about 250 DIP a second: unhurried).
        async Task<long> Glide(double x0, double y0, double x1, double y1)
        {
            Exit();
            await Smoke.Wait(150);
            long start = Bus.Mark;
            int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) / 4));
            for (int i = 0; i <= n; i++)
            {
                StrokeTo(new Point(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n));
                await Smoke.Wait(16);
            }
            Exit();
            return start;
        }
        async Task Pick(FabricKind kind)
        {
            Smoke.Invoke(_tiles[kind]);
            await Smoke.Wait(60);
        }
        static int Bands(double from, double to, double width) => (int)(Math.Floor(to / width) - Math.Floor(from / width));

        // Corduroy: a Click on every rib crossed, and nothing tracing along one.
        int crossed = _model.Crossings;
        long mark = await Glide(20, 200, 320, 200);
        int ribs = Bands(20, 320, FabricModel.CordWale);
        smoke.Check("corduroy.across", smoke.Count(mark, Waveform.Click, "fabric.corduroy") == ribs && _model.Crossings - crossed == ribs,
            $"{smoke.Summary(mark)} over {ribs} ribs");
        mark = await Glide(306, 40, 306, 400);
        smoke.Check("corduroy.along", smoke.Sent(mark).Count == 0, $"along a rib for 360 DIP: {smoke.Summary(mark)}");

        // Denim: a light Hover on each twill line crossed, firmer on slubs; tracing along the twill is quiet.
        int colors = SampledColors();
        await Pick(FabricKind.Denim);
        smoke.Check("fabric.switch", _product.Text == Fabrics.Info(FabricKind.Denim).Product && _tiles[FabricKind.Denim].BorderBrush == Accent && SampledColors() != colors,
            $"{_product.Text}, redrawn in {_renders[^1]:0} ms");
        crossed = _model.Crossings;
        mark = await Glide(20, 220, 320, 220);
        int lines = Bands(FabricModel.TwillU(20, 220), FabricModel.TwillU(320, 220), FabricModel.TwillSpacing);
        var denim = smoke.Sent(mark).Where(e => e.Source == "fabric.denim").ToList();
        smoke.Check("denim.across", _model.Crossings - crossed == lines && denim.Count >= lines * 0.6 && denim.All(e => e.Waveform == Waveform.Hover),
            $"{smoke.Summary(mark)} for {lines} twill lines");
        smoke.Check("denim.slubs", denim.Any(e => e.Requested >= 0.6) && denim.Any(e => e.Requested < 0.5),
            $"{denim.Count(e => e.Requested >= 0.6)} firmer slub yarns among {denim.Count}");
        double twill = FabricModel.TwillDegrees * Math.PI / 180;
        mark = await Glide(160, 400, 160 + 300 * Math.Cos(twill), 400 - 300 * Math.Sin(twill));
        smoke.Check("denim.along", smoke.Sent(mark).Count == 0, $"along the twill for 300 DIP: {smoke.Summary(mark)}");

        // Cable knit: down a cable, a Collide at every twist; down the purl channel beside it, only the faint purl rows.
        await Pick(FabricKind.CableKnit);
        double cable = FabricModel.CableStart + 3 * FabricModel.CableColumn + FabricModel.CableWidth / 2;
        double offset = FabricModel.CableOffset(3);
        mark = await Glide(cable, 30, cable, 330);
        int twists = Bands(30 + offset, 330 + offset, FabricModel.CableTwist);
        int collides = smoke.Count(mark, Waveform.Collide, "fabric.cableknit");
        smoke.Check("cable.twists", collides >= twists - 1 && collides <= twists && smoke.Count(mark, Waveform.Hover) == 0, $"{smoke.Summary(mark)} for {twists} twists");
        double purl = FabricModel.CableStart + 3 * FabricModel.CableColumn + FabricModel.CableWidth + 8;
        mark = await Glide(purl, 30, purl, 330);
        int rows = Bands(30, 330, FabricModel.PurlRow);
        smoke.Check("cable.purl", smoke.Count(mark, Waveform.Hover, "fabric.cableknit") >= rows * 0.7 && smoke.Count(mark, Waveform.Collide) == 0,
            $"{smoke.Summary(mark)} for {rows} purl rows");

        // Leather: an irregular grain, a Hover on the creases between pebbles.
        await Pick(FabricKind.Leather);
        crossed = _model.Crossings;
        mark = await Glide(40, 60, 280, 300);
        smoke.Check("leather.grain", _model.Crossings - crossed >= 15 && smoke.Count(mark, Waveform.Hover, "fabric.leather") >= 10,
            $"{smoke.Summary(mark)} for {_model.Crossings - crossed} creases");

        // Silk: almost nothing. A whisper at each faint band.
        await Pick(FabricKind.Silk);
        mark = await Glide(40, 40, 340, 340);
        var silk = smoke.Sent(mark);
        int bands = Bands(80, 680, FabricModel.SilkBand);
        smoke.Check("silk.whisper", silk.Count == bands && silk.All(e => e.Waveform == Waveform.Hover && e.Requested <= 0.2),
            $"{silk.Count} pulses over 424 DIP (expected {bands}), the firmest {(silk.Count > 0 ? silk.Max(e => e.Requested) : 0):0.00}");

        // Velvet: smooth with the nap and plush against it, and the pile keeps the trail.
        await Pick(FabricKind.Velvet);
        SmoothPile();
        int flatA = Green(320, 220), flatB = Green(200, 220);
        mark = await Glide(320, 60, 320, 380);
        FlushNap();
        smoke.Check("velvet.with-nap", smoke.Sent(mark).Count == 0 && _nap.At(320, 220) > 0.3 && Green(320, 220) > flatA + 4,
            $"stroking down: {smoke.Summary(mark)}; pile {_nap.At(320, 220):+0.00;-0.00}, green {flatA} → {Green(320, 220)}");
        mark = await Glide(200, 380, 200, 60);
        FlushNap();
        smoke.Check("velvet.against", smoke.Count(mark, Waveform.Hover, "fabric.velvet") >= 20 && _nap.At(200, 220) < -0.3 && Green(200, 220) < flatB - 4,
            $"stroking up: {smoke.Summary(mark)}; pile {_nap.At(200, 220):+0.00;-0.00}, green {flatB} → {Green(200, 220)}");

        var trail = Smoke.Timings(_napRenders);
        var full = Smoke.Timings(_renders.Skip(1));
        smoke.Check("render.fast", full.Count > 0 && full.Max <= 150 && trail.Count > 0 && trail.P95 <= 8,
            $"whole swatch ({_widthPx}×{_heightPx} px) in {full.Mean:0} ms on average, {full.Max:0} ms at most over {full.Count} redraws (budget 150); " +
            $"velvet's trail in {trail.Mean:0.0} ms a frame, 95% within {trail.P95:0.0} ms (budget 8), {trail.Max:0.0} ms at most over {trail.Count}");

        // Brush in a few more strokes for the screenshot (straight onto the pile, so nothing is felt): a velvet sleeve's trail.
        foreach (var (x0, y0, x1, y1) in new[] { (110.0, 400.0, 150.0, 40.0), (430.0, 40.0, 470.0, 400.0), (540.0, 400.0, 560.0, 40.0) })
        {
            for (int i = 0; i < 90; i++)
            {
                if (_nap.Brush(x0 + (x1 - x0) * i / 90, y0 + (y1 - y0) * i / 90, x0 + (x1 - x0) * (i + 1) / 90, y0 + (y1 - y0) * (i + 1) / 90) is { } changed) Dirty(changed);
            }
        }
        FlushNap();
        await Smoke.Wait(350);
        await smoke.CaptureAsync(Tag);

        // Leaving the swatch ends the stroke: coming back elsewhere doesn't feel the fabric in between.
        await Pick(FabricKind.Corduroy);
        await Smoke.Wait(150);
        mark = Bus.Mark;
        crossed = _model.Crossings;
        StrokeTo(new Point(40, 200));
        Exit();
        StrokeTo(new Point(400, 200));
        Exit();
        smoke.Check("exit.lifts", smoke.Sent(mark).Count == 0 && _model.Crossings == crossed, "re-entering 360 DIP away crosses nothing");

        // Add to bag: Success, and the bag counts it.
        mark = Bus.Mark;
        bool added = Smoke.Invoke(_addButton!);
        await Smoke.Wait(60);
        smoke.Check("bag.add", added && smoke.Count(mark, Waveform.Success, "fabric.bag") == 1 && _bag.Count == 1 && StatValue(_bagStat).Text == "1",
            _status.Text);
    }
}
