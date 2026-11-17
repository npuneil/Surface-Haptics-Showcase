using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Draw;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// Commercial prototype 3, Precision Layout: arrange machines on a factory floor plan by feel. Picking a machine up swells (Grow);
/// smart guides click as it lines up (Align: only a new guide, and only while placing slowly); walls, columns and machines stop it
/// with a Collide and it slides along them, with a softer Collide as a service clearance is breached, its own or another machine's; a bay announces
/// itself (Hover); turns click every 15° (Step) and land on the cardinal angles (Align); and a drop is confirmed (Success) or
/// refused (Error), springing back to where it came from with the reason.
/// </summary>
internal sealed class LayoutPage : ShowcasePage
{
    // 18 DIP a metre draws the hall at about its natural size in the default window, so the plan's text isn't scaled down.
    private const double PxPerM = 18, OffX = 24, OffY = 24;
    private const double HallW = LayoutModel.HallWidth * PxPerM, HallH = LayoutModel.HallDepth * PxPerM;
    private const double CanvasW = OffX + HallW + 10, CanvasH = OffY + HallH + 10;
    private const double LabelWidth = 110, LabelSize = 12, LabelTop = LabelSize * 0.68 + 1;

    /// <summary>Touchpad scroll units per 15° turn. A mouse wheel notch (120 units) is always one turn.</summary>
    private const double UnitsPerDetent = 40;
    private const double FlashMs = 260, SpringMs = 240;

    /// <summary>Below this width the HUD's pill drops under the numbers rather than squeezing them.</summary>
    private const double NarrowHud = 720;
    private const int GuidePool = 8;
    private const string IdlePill = "Drag a machine to feel it";

    private static readonly SolidColorBrush FloorFill = Hex("#F6F7F9");
    private static readonly SolidColorBrush WallBrush = Hex("#2B3036");
    private static readonly SolidColorBrush FineGrid = Hex("#2B3036", 0x0D);
    private static readonly SolidColorBrush ColumnGrid = Hex("#2B3036", 0x26);
    private static readonly SolidColorBrush AisleEdge = Hex("#E8A317");
    private static readonly SolidColorBrush BayEdge = Hex("#8C96A3");
    private static readonly SolidColorBrush ColumnFill = Hex("#3A3F47");
    private static readonly SolidColorBrush FixedFill = Hex("#5B6770", 0x2E);
    private static readonly SolidColorBrush FixedEdge = Hex("#5B6770");
    private static readonly SolidColorBrush ContactFill = Hex("#A4262C", 0x38);
    private static readonly SolidColorBrush AlarmEdge = Hex("#D9434B", 0xCC);
    private static readonly SolidColorBrush AlarmFill = Hex("#D9434B", 0x1A);
    private static readonly SolidColorBrush GhostEdge = Hex("#5C5F6B", 0xB0);
    private static readonly SolidColorBrush GhostFill = Hex("#5C5F6B", 0x0F);
    private static readonly SolidColorBrush TagFill = Hex("#FFFFFF", 0xA6);

    private readonly LayoutModel _model;
    private readonly Dictionary<string, (Vec Center, double Angle)> _home;
    private readonly Canvas _surface = new() { Width = CanvasW, Height = CanvasH, Background = Transparent };
    private readonly Canvas _ink = new() { Width = CanvasW, Height = CanvasH, IsHitTestVisible = false };
    private readonly Canvas _machineLayer = new();
    private readonly Canvas _labelLayer = new();
    private readonly Canvas _ghost = new() { Visibility = Visibility.Collapsed };
    private readonly RotateTransform _ghostTurn = new();
    private readonly Shapes.Rectangle _ghostBox = new()
    {
        Fill = GhostFill,
        Stroke = GhostEdge,
        StrokeThickness = 1.5,
        StrokeDashArray = new DoubleCollection { 4, 3 },
        RadiusX = 3,
        RadiusY = 3,
    };
    private readonly Shapes.Line[] _guides = new Shapes.Line[GuidePool];
    private readonly (bool Vertical, double Value)[] _guideKeys = new (bool, double)[GuidePool];
    private readonly Dictionary<string, (Shapes.Rectangle Box, TextBlock Label)> _bays = [];
    private readonly Dictionary<string, MachineView> _views = [];
    private readonly StackPanel _selectedStat = HudStat("None", "selected", "layout-selected", 130);
    private readonly StackPanel _positionStat = HudStat("–", "position (m)", "layout-position", 120);
    private readonly StackPanel _angleStat = HudStat("–", "angle", "layout-angle", 64);
    private readonly StackPanel _placedStat = HudStat("0", "placed", "layout-placed", 64);
    private readonly Border _pill = Id(Set(Pill(IdlePill, Faint, Muted), p =>
    {
        if (p.Child is not TextBlock t) return;
        t.MaxWidth = 260;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
    }), "layout-felt");
    private readonly TextBlock _message = Id(Set(Small(""), t => { t.MaxLines = 2; t.Height = 34; t.TextTrimming = TextTrimming.CharacterEllipsis; }), "layout-message");
    private readonly Button _turnLeft = Compact(Named(Secondary("↺  15°"), "layout-rotate-left", "Turn the selected machine 15 degrees anticlockwise"));
    private readonly Button _turnRight = Compact(Named(Secondary("↻  15°"), "layout-rotate-right", "Turn the selected machine 15 degrees clockwise"));
    private readonly Button _reset = Compact(Named(Secondary("Reset"), "layout-reset", "Reset the floor plan"));
    private ContentControl? _host;
    private uint? _pointerId;
    private (Vec Center, double Angle) _dragStart;
    private (MachineView View, Vec From, double FromAngle, double StartMs)? _spring;
    private IReadOnlyList<Guide> _guidesBefore = [];
    private double _flashMs = double.NegativeInfinity;
    private Waveform _flashWave = Waveform.None;
    private string? _note;
    private bool _lastGood = true;
    private int _placed;
    private int _shapes;
    private double _drawMs;
    private string? _litBay;
    private string? _shownSelection = "";

    /// <summary>One movable machine on the plan: a group centered on the machine and turned with it, and its label (never turned).</summary>
    private sealed class MachineView
    {
        internal required Machine Machine { get; init; }

        internal required Canvas Group { get; init; }

        internal required RotateTransform Turn { get; init; }

        internal required Shapes.Rectangle Clearance { get; init; }

        internal required Shapes.Rectangle Selection { get; init; }

        internal required Shapes.Rectangle Body { get; init; }

        internal required FrameworkElement Label { get; init; }

        internal required SolidColorBrush Color { get; init; }

        internal required SolidColorBrush Tint { get; init; }

        internal required SolidColorBrush ClearanceEdge { get; init; }

        internal required SolidColorBrush ClearanceFill { get; init; }

        internal Button? Button { get; set; }

        internal TextBlock? Detail { get; set; }

        internal string? ShownBay { get; set; }
    }

    internal LayoutPage(Services services) : base(services)
    {
        _model = new LayoutModel(Bus);
        _home = _model.Machines.ToDictionary(m => m.Id, m => (m.Center, m.Angle));
        for (int i = 0; i < GuidePool; i++)
        {
            _guides[i] = new Shapes.Line
            {
                Stroke = Wave(Waveform.Align),
                StrokeThickness = 1.4,
                StrokeDashArray = new DoubleCollection { 6, 4 },
                Visibility = Visibility.Collapsed,
            };
        }
        _ghost.RenderTransform = _ghostTurn;
        _ghost.Children.Add(_ghostBox);
        foreach (var m in _model.Machines.Where(m => m.Movable)) AddMachine(m);
        _turnLeft.Click += (_, _) => Turn(-LayoutModel.RotationDetent);
        _turnRight.Click += (_, _) => Turn(LayoutModel.RotationDetent);
        _reset.Click += (_, _) => ResetFloor();
        Bus.Pulsed += OnPulsed;
    }

    internal override string Tag => "layout";

    internal override bool WantsFrames => _spring is not null || Bus.Now - _flashMs < FlashMs + 60;

    protected override FrameworkElement Build()
    {
        var body = Columns(20, [-1, 300], BuildFloor(), BuildSide());
        var stage = Stage("Commercial · prototype 3", "Precision Layout",
            "Arrange a factory floor by feel. Smart guides click as a machine lines up; walls, columns and other machines stop it, and " +
            "service clearances push back softly; bays announce themselves; turns click every 15°; and a drop that breaks a rule " +
            "springs back with the reason.",
            body);
        // Turning keys work wherever focus is on the page (the floor, or a machine in the list just clicked).
        stage.KeyDown += (_, e) => e.Handled = Key(e.Key, ShiftDown());
        Refresh();
        return stage;
    }

    private static bool ShiftDown() =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private static StackPanel HudStat(string value, string label, string id, double width)
    {
        var stat = Stat(value, label, id);
        stat.Width = width;
        var number = StatValue(stat);
        number.FontSize = 22;
        number.TextTrimming = TextTrimming.CharacterEllipsis;
        return stat;
    }

    private static Button Compact(Button button)
    {
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.Padding = new Thickness(8, 6, 8, 7);
        return button;
    }

    private static TextBlock Tiny(string text, double size, Brush color, Windows.UI.Text.FontWeight? weight = null) =>
        Set(Text(text, size, color, weight), t => { t.TextWrapping = TextWrapping.NoWrap; t.IsHitTestVisible = false; });

    private static TextBlock Spaced(TextBlock text)
    {
        text.CharacterSpacing = 60;
        return text;
    }

    private static Shapes.Line Dashed(double x1, double y1, double x2, double y2, Brush color) =>
        Set(Segment(x1, y1, x2, y2, color, 1.3, false), l => l.StrokeDashArray = new DoubleCollection { 6, 4 });

    private static double Cx(double x) => OffX + x * PxPerM;

    private static double Cy(double y) => OffY + y * PxPerM;

    private static Point C(Vec v) => new(Cx(v.X), Cy(v.Y));

    private static Vec ToHall(Point p) => new((p.X - OffX) / PxPerM, (p.Y - OffY) / PxPerM);

    private FrameworkElement BuildFloor()
    {
        DrawFloor();
        _surface.Children.Add(_ink);
        var host = Named(new ContentControl
        {
            Content = new Viewbox { Child = _surface, Stretch = Stretch.Uniform },
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        }, "layout-floor", "Factory floor plan: drag a machine to move it. R or ] turns the selected machine clockwise, Shift+R or [ anticlockwise; a two-finger scroll turns it too; Esc cancels a drag");
        _host = host;
        _surface.PointerEntered += (_, _) => Services.WarmUp();
        _surface.PointerPressed += OnPressed;
        _surface.PointerMoved += OnMoved;
        _surface.PointerReleased += (_, e) => EndDrag(e.Pointer, cancel: false);
        _surface.PointerCanceled += (_, e) => EndDrag(e.Pointer, cancel: true);
        _surface.PointerCaptureLost += (_, e) => EndDrag(e.Pointer, cancel: false);
        _surface.PointerWheelChanged += (_, e) =>
        {
            e.Handled = true;
            var point = e.GetCurrentPoint(_surface);
            WheelBy(Services.WheelUnits(point), Services.IsNotch(point));
        };

        var hud = new Grid { ColumnSpacing = 16, RowSpacing = 8 };
        hud.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hud.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hud.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        hud.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        hud.Children.Add(Row(14, _selectedStat, _positionStat, _angleStat, _placedStat));
        hud.Children.Add(_pill);
        hud.SizeChanged += (_, e) => PlacePill(e.NewSize.Width);
        PlacePill(double.PositiveInfinity);
        return CardBorder(Rows(12, [0, -1, 0], hud, host, _message), 18);
    }

    private void PlacePill(double width)
    {
        bool narrow = width < NarrowHud;
        int row = narrow ? 1 : 0, column = narrow ? 0 : 1;
        if (Grid.GetRow(_pill) != row) Grid.SetRow(_pill, row);
        if (Grid.GetColumn(_pill) != column) Grid.SetColumn(_pill, column);
    }

    private FrameworkElement BuildSide()
    {
        var list = new List<UIElement> { Trail(8, H3("Machines"), Small("click one to select it")) };
        foreach (var view in _views.Values)
        {
            var m = view.Machine;
            var name = Set(Tiny(m.Name, 13, Ink, FontWeights.SemiBold), t => t.TextTrimming = TextTrimming.CharacterEllipsis);
            var detail = Set(Tiny("", 11.5, Muted), t => t.TextTrimming = TextTrimming.CharacterEllipsis);
            var swatch = new Border
            {
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 2, 0, 0),
                CornerRadius = new CornerRadius(3),
                Background = view.Tint,
                BorderBrush = view.Color,
                BorderThickness = new Thickness(1.5),
            };
            var button = Named(new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 6, 10, 7),
                CornerRadius = new CornerRadius(8),
                Content = Lead(10, swatch, Stack(0, name, detail)),
            }, $"layout-machine-{m.Id}", $"Select the {LayoutModel.Noun(m.Name)}");
            string id = m.Id;
            button.Click += (_, _) => SelectMachine(id);
            view.Button = button;
            view.Detail = detail;
            list.Add(button);
        }
        list.Add(Columns(8, [-1, -1, -1.1], _turnLeft, _turnRight, _reset));
        var machines = CardBorder(Stack(8, list.ToArray()), 16);

        var feel = FeelLegend("layout");

        var why = Stack(6,
            Bullet("Layout and CAD work is precision work with the eyes busy: feel the snap, the contact and the clearance instead of zooming in to check."),
            Bullet($"Guides click only while you're placing, not sweeping: faster than {LayoutModel.GuideFastSpeed:0} m/s they still snap but stay quiet, and never more than one per {LayoutModel.GuideDebounceMs:0} ms."),
            Bullet("The rules are felt, not just flagged: aisles stay clear, service clearances are kept both ways, and a bad drop springs back with the reason."));

        var tips = Stack(6,
            Bullet("Drag the CNC mill right into the robot cell, then keep pushing down: it stops flush and slides along."),
            Bullet("Drag slowly past the other machines to feel each guide; sweep fast and it stays quiet."),
            Bullet("Turn the selected machine with the buttons, R and Shift+R, [ and ], or a two-finger scroll. The robot cell can't turn where it stands: try it."),
            Bullet("Esc cancels a drag. A fictional hall: the sizes and clearances are illustrative."));

        // Only text scrolls here: the floor plan and the controls stay outside any ScrollViewer.
        var scroller = new ScrollViewer
        {
            Content = Stack(12,
                CardBorder(Stack(10, H3("What you feel"), feel), 16),
                CardBorder(Stack(6, H3("Why it matters"), why), 16),
                CardBorder(Stack(6, H3("Try it"), tips), 16)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        return Rows(12, [0, -1], machines, scroller);
    }

    private void DrawFloor()
    {
        var watch = Stopwatch.StartNew();
        var ink = _ink.Children;
        ink.Add(Box(OffX, OffY, HallW, HallH, FloorFill));
        for (int x = 1; x < LayoutModel.HallWidth; x++)
            ink.Add(Segment(Cx(x), OffY, Cx(x), OffY + HallH, x % 8 == 0 ? ColumnGrid : FineGrid, 1, false));
        for (int y = 1; y < LayoutModel.HallDepth; y++)
            ink.Add(Segment(OffX, Cy(y), OffX + HallW, Cy(y), y % 8 == 0 ? ColumnGrid : FineGrid, 1, false));

        // Aisles: an opaque amber band each, with dashed edges that stop where the two cross.
        foreach (var a in _model.Aisles) ink.Add(Box(Cx(a.X), Cy(a.Y), a.Width * PxPerM, a.Height * PxPerM, AmberTint));
        var main = _model.Aisles[0];
        var cross = _model.Aisles[1];
        foreach (double y in new[] { main.Y, main.Y + main.Height })
        {
            ink.Add(Dashed(Cx(0), Cy(y), Cx(cross.X), Cy(y), AisleEdge));
            ink.Add(Dashed(Cx(cross.X + cross.Width), Cy(y), Cx(LayoutModel.HallWidth), Cy(y), AisleEdge));
        }
        foreach (double x in new[] { cross.X, cross.X + cross.Width })
        {
            ink.Add(Dashed(Cx(x), Cy(0), Cx(x), Cy(main.Y), AisleEdge));
            ink.Add(Dashed(Cx(x), Cy(main.Y + main.Height), Cx(x), Cy(LayoutModel.HallDepth), AisleEdge));
        }
        double aisleY = main.Y + main.Height / 2;
        foreach (double x in new[] { cross.X / 2, (cross.X + cross.Width + LayoutModel.HallWidth) / 2 })
            ink.Add(Spaced(Label("MAIN AISLE · KEEP CLEAR", Cx(x), Cy(aisleY), 10, AmberInk, 220, FontWeights.SemiBold)));
        double crossX = cross.X + cross.Width / 2;
        foreach (double y in new[] { main.Y / 2, (main.Y + main.Height + LayoutModel.HallDepth) / 2 })
        {
            var label = Spaced(Label("CROSS AISLE", Cx(crossX), Cy(y), 10, AmberInk, 120, FontWeights.SemiBold));
            label.RenderTransformOrigin = new Point(0.5, 0.5);
            label.RenderTransform = new RotateTransform { Angle = -90 };
            ink.Add(label);
        }

        foreach (var bay in _model.Bays)
        {
            var box = Set(Box(Cx(bay.X), Cy(bay.Y), bay.Width * PxPerM, bay.Height * PxPerM, null, 6, BayEdge, 1.5),
                b => b.StrokeDashArray = new DoubleCollection { 5, 3 });
            var caption = Place(Spaced(Tiny(bay.Name.ToUpperInvariant(), 10.5, Muted, FontWeights.SemiBold)), Cx(bay.X) + 7, Cy(bay.Y) + 4);
            ink.Add(box);
            ink.Add(caption);
            _bays[bay.Name] = (box, caption);
        }
        foreach (var c in _model.Columns) ink.Add(Box(Cx(c.X), Cy(c.Y), c.Width * PxPerM, c.Height * PxPerM, ColumnFill, 1.5));
        foreach (var m in _model.Machines.Where(m => !m.Movable))
        {
            var (x0, y0, x1, y1) = m.Footprint.Bounds();
            ink.Add(Box(Cx(x0), Cy(y0), (x1 - x0) * PxPerM, (y1 - y0) * PxPerM, FixedFill, 4, FixedEdge, 1.5));
            var p = C(m.Center);
            ink.Add(Label(m.Name, p.X, p.Y - 7, 12, FixedEdge, 160, FontWeights.SemiBold));
            ink.Add(Label("fixed", p.X, p.Y + 9, 10, FixedEdge, 60));
        }

        // Column-line bubbles, the way a drawing labels its structural grid: 1 to 4 across, A and B down.
        for (int i = 1; i <= 4; i++)
        {
            ink.Add(Circle(Cx(8 * i), OffY - 12, 8, Card, BayEdge, 1));
            ink.Add(Label(i.ToString(CultureInfo.InvariantCulture), Cx(8 * i), OffY - 12, 10, Muted, 16, FontWeights.SemiBold));
        }
        for (int j = 1; j <= 2; j++)
        {
            ink.Add(Circle(OffX - 12, Cy(8 * j), 8, Card, BayEdge, 1));
            ink.Add(Label(((char)('A' + j - 1)).ToString(), OffX - 12, Cy(8 * j), 10, Muted, 16, FontWeights.SemiBold));
        }

        // A 5 m scale bar in the bottom-left corner.
        double barY = Cy(23.35);
        ink.Add(Segment(Cx(1), barY, Cx(6), barY, Muted, 1.5, false));
        ink.Add(Segment(Cx(1), barY - 4, Cx(1), barY + 4, Muted, 1.5, false));
        ink.Add(Segment(Cx(6), barY - 4, Cx(6), barY + 4, Muted, 1.5, false));
        ink.Add(Label("5 m", Cx(3.5), barY - 8, 10, Muted, 40, FontWeights.SemiBold));

        ink.Add(_ghost);
        ink.Add(_machineLayer);
        foreach (var guide in _guides) ink.Add(guide);
        ink.Add(_labelLayer);
        ink.Add(Box(OffX - 3, OffY - 3, HallW + 6, HallH + 6, null, 2, WallBrush, 3));
        _drawMs = watch.Elapsed.TotalMilliseconds;
        _shapes = CountShapes(_ink);
    }

    private static int CountShapes(Panel panel)
    {
        int count = 0;
        foreach (var child in panel.Children) count += child is Panel inner ? CountShapes(inner) : 1;
        return count;
    }

    /// <summary>A movable machine: its service clearance, a selection ring, the body and a bar along its front (so a turn shows).</summary>
    private void AddMachine(Machine m)
    {
        double w = m.Spec.Width * PxPerM, d = m.Spec.Depth * PxPerM, c = m.Spec.Clearance * PxPerM;
        var color = Hex(m.Spec.Color);
        var tint = Hex(m.Spec.Color, 0x2E);
        var edge = Hex(m.Spec.Color, 0x99);
        var fill = Hex(m.Spec.Color, 0x10);
        var clearance = Set(Box(-w / 2 - c, -d / 2 - c, w + 2 * c, d + 2 * c, fill, 6, edge, 1.2), b => b.StrokeDashArray = new DoubleCollection { 3, 3 });
        var selection = Set(Box(-w / 2 - 5, -d / 2 - 5, w + 10, d + 10, null, 6, Accent, 2), b => b.Visibility = Visibility.Collapsed);
        var body = Box(-w / 2, -d / 2, w, d, tint, 4, color, 2);
        var front = Box(-w / 2, d / 2 - 3.5, w, 3.5, color, 1.5);
        var turn = new RotateTransform();
        var group = new Canvas { RenderTransform = turn };
        group.Children.Add(clearance);
        group.Children.Add(selection);
        group.Children.Add(body);
        group.Children.Add(front);
        var label = NameTag(m.Name);
        _machineLayer.Children.Add(group);
        _labelLayer.Children.Add(label);
        var view = new MachineView
        {
            Machine = m,
            Group = group,
            Turn = turn,
            Clearance = clearance,
            Selection = selection,
            Body = body,
            Label = label,
            Color = color,
            Tint = tint,
            ClearanceEdge = edge,
            ClearanceFill = fill,
        };
        _views[m.Id] = view;
        Position(view, m.Center, m.Angle);
    }

    private static void Position(MachineView view, Vec center, double angle)
    {
        var p = C(center);
        MoveTo(view.Group, p.X, p.Y);
        MoveTo(view.Label, p.X - LabelWidth / 2, p.Y - LabelTop);
        if (view.Turn.Angle != angle) view.Turn.Angle = angle;
    }

    /// <summary>A machine's name on a translucent chip (legible over guides and edges), centered in a box <see cref="LabelWidth"/> wide.</summary>
    private static Grid NameTag(string name)
    {
        var chip = new Border
        {
            Child = Set(Tiny(name, LabelSize, Ink, FontWeights.SemiBold), t => t.TextTrimming = TextTrimming.CharacterEllipsis),
            Background = TagFill,
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(4, 1, 4, 1),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var tag = new Grid { Width = LabelWidth, IsHitTestVisible = false };
        tag.Children.Add(chip);
        return tag;
    }

    private static void MoveTo(UIElement element, double left, double top)
    {
        if (Canvas.GetLeft(element) != left) Canvas.SetLeft(element, left);
        if (Canvas.GetTop(element) != top) Canvas.SetTop(element, top);
    }

    private static void BringToFront(UIElementCollection layer, UIElement element)
    {
        int index = layer.IndexOf(element);
        if (index < 0 || index == layer.Count - 1) return;
        layer.RemoveAt(index);
        layer.Add(element);
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        _host?.Focus(FocusState.Pointer);
        var point = e.GetCurrentPoint(_surface);
        if (!point.Properties.IsLeftButtonPressed || _pointerId is not null || _model.Dragging is not null) return;
        var at = ToHall(point.Position);
        if (_model.HitTest(at) is null || !_surface.CapturePointer(e.Pointer)) return;
        _pointerId = e.Pointer.PointerId;
        Services.WarmUp();
        Press(at);
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_pointerId != e.Pointer.PointerId || _model.Dragging is null) return;
        Move(ToHall(e.GetCurrentPoint(_surface).Position));
        e.Handled = true;
    }

    private void EndDrag(Pointer pointer, bool cancel)
    {
        if (_pointerId != pointer.PointerId) return;
        _pointerId = null;
        _surface.ReleasePointerCapture(pointer);
        if (cancel) CancelDrag();
        else Release();
    }

    /// <summary>Lets go of the pointer without dropping (the drag is being canceled or reset).</summary>
    private void LetGo()
    {
        if (_pointerId is null) return;
        _pointerId = null;
        _surface.ReleasePointerCaptures();
    }

    /// <summary>A two-finger scroll in wheel units (positive is forward: clockwise). A mouse wheel notch is one 15° turn.</summary>
    internal void WheelBy(double units, bool notch) => Turn((notch ? units / 120 : units / UnitsPerDetent) * LayoutModel.RotationDetent);

    internal bool Key(VirtualKey key, bool shift)
    {
        switch (key)
        {
            case VirtualKey.R:
                Turn(shift ? -LayoutModel.RotationDetent : LayoutModel.RotationDetent);
                return true;
            case (VirtualKey)221: // ]
                Turn(LayoutModel.RotationDetent);
                return true;
            case (VirtualKey)219: // [
                Turn(-LayoutModel.RotationDetent);
                return true;
            case VirtualKey.Escape:
                return CancelDrag();
            default:
                return false;
        }
    }

    /// <summary>Picks up the machine under a point (in metres), if there is one.</summary>
    internal bool Press(Vec at)
    {
        if (_model.Dragging is not null || _model.HitTest(at) is not { } m) return false;
        _spring = null;
        _note = null;
        if (!_model.BeginDrag(m.Id, at, Bus.Now)) return false;
        _dragStart = (m.Center, m.Angle);
        var view = _views[m.Id];
        BringToFront(_machineLayer.Children, view.Group);
        BringToFront(_labelLayer.Children, view.Label);
        // The ghost marks where the machine came from, and where it goes back to if the drop is refused.
        double w = m.Spec.Width * PxPerM, d = m.Spec.Depth * PxPerM;
        _ghostBox.Width = w;
        _ghostBox.Height = d;
        MoveTo(_ghostBox, -w / 2, -d / 2);
        var p = C(m.Center);
        MoveTo(_ghost, p.X, p.Y);
        _ghostTurn.Angle = m.Angle;
        Refresh();
        Services.WantFrames();
        return true;
    }

    internal void Move(Vec to)
    {
        if (_model.Dragging is null) return;
        _guidesBefore = _model.ActiveGuides;
        _model.DragTo(to, Bus.Now);
        Refresh();
    }

    internal DropOutcome? Release()
    {
        if (_model.Dragging is not { } m) return null;
        var (from, fromAngle) = (m.Center, m.Angle);
        var outcome = _model.Drop(Bus.Now);
        switch (outcome)
        {
            case DropOutcome.Placed:
                _placed++;
                _lastGood = true;
                break;
            case DropOutcome.Reverted:
                _spring = (_views[m.Id], from, fromAngle, Bus.Now);
                _lastGood = false;
                Services.WantFrames();
                break;
            default:
                _note = $"{m.Name} selected: drag it to move it, or turn it with R and Shift+R, [ and ], or a two-finger scroll.";
                break;
        }
        Refresh();
        return outcome;
    }

    /// <summary>Esc, a canceled pointer or leaving the page: the machine goes back where it was, and nothing is felt.</summary>
    internal bool CancelDrag()
    {
        LetGo();
        var m = _model.Dragging;
        if (m is null || !_model.Cancel()) return false;
        _note = $"Drag canceled: the {LayoutModel.Noun(m.Name)} is back where it was.";
        Refresh();
        return true;
    }

    internal void Turn(double degrees)
    {
        if ((_model.Dragging ?? _model.Selected) is not { } m)
        {
            _note = "Select a machine to turn it: click it on the floor or in the list.";
            Refresh();
            return;
        }
        double before = m.Angle;
        if (!_model.Rotate(degrees, Bus.Now))
        {
            _note = null;
            _lastGood = false;
        }
        else if (m.Angle != before)
        {
            _note = $"{m.Name} turned to {m.Angle:0}°.";
        }
        Refresh();
    }

    internal void SelectMachine(string id)
    {
        if (!_model.Select(id)) return;
        _note = $"{_model.Get(id).Name} selected: turn it with the buttons, R and Shift+R, [ and ], or a two-finger scroll; drag it on the floor to move it.";
        Refresh();
    }

    internal void ResetFloor()
    {
        LetGo();
        _model.Reset();
        _spring = null;
        _note = null;
        _lastGood = true;
        _placed = 0;
        _flashMs = double.NegativeInfinity;
        SetPill(_pill, IdlePill, Faint, Muted);
        Refresh();
    }

    private (string Text, Brush Color) MessageText()
    {
        if (_model.Dragging is { } m)
        {
            if (m.Center == _dragStart.Center && m.Angle == _dragStart.Angle) return ($"{m.Name} picked up: drag it somewhere and let go.", Muted);
            if (_model.Problem(m) is { } problem) return ($"Let go here and it springs back: {problem}", RedInk);
            return ($"{m.Name} fits here{(_model.CurrentBay is { } bay ? " in " + bay.Name : "")}: let go to place it.", GreenInk);
        }
        if (_note is not null) return (_note, Muted);
        if (_model.Message is { } message) return (message, _lastGood ? GreenInk : RedInk);
        return ("Drag a machine by its body. The dashed outline is its service clearance; the amber aisles must stay clear.", Muted);
    }

    private void Refresh()
    {
        double now = Bus.Now;
        foreach (var view in _views.Values) UpdateView(view, now);
        SetVisible(_ghost, _model.Dragging is not null);
        UpdateGuides();
        UpdateBays();
        UpdateHud();
        UpdateList();
        var (text, color) = MessageText();
        SetText(_message, text);
        if (!ReferenceEquals(_message.Foreground, color)) _message.Foreground = color;
    }

    private void UpdateView(MachineView view, double now)
    {
        var m = view.Machine;
        Vec center = m.Center;
        double angle = m.Angle;
        // A refused drop springs back from where it was let go (ease-out cubic), turning the short way round.
        if (_spring is { } s && ReferenceEquals(s.View, view))
        {
            double t = Math.Clamp((now - s.StartMs) / SpringMs, 0, 1);
            double k = 1 - Math.Pow(1 - t, 3);
            center = s.From + (m.Center - s.From) * k;
            double turn = ((m.Angle - s.FromAngle) % 360 + 540) % 360 - 180;
            angle = s.FromAngle + turn * k;
        }
        Position(view, center, angle);
        bool dragging = ReferenceEquals(_model.Dragging, m);
        bool contact = dragging && _model.InContact, alarm = dragging && _model.InClearance;
        SetFill(view.Body, contact ? ContactFill : view.Tint);
        SetStroke(view.Body, contact ? RedInk : view.Color);
        SetFill(view.Clearance, alarm ? AlarmFill : view.ClearanceFill);
        SetStroke(view.Clearance, alarm ? AlarmEdge : view.ClearanceEdge);
        bool selected = ReferenceEquals(_model.Selected, m);
        SetVisible(view.Selection, selected);
        if (!selected) return;
        bool flash = now - _flashMs < FlashMs;
        SetStroke(view.Selection, flash ? Wave(_flashWave) : Accent);
        double thickness = flash ? 3 : 2;
        if (view.Selection.StrokeThickness != thickness) view.Selection.StrokeThickness = thickness;
    }

    private void UpdateGuides()
    {
        int n = 0;
        if (_model.Dragging is not null)
        {
            foreach (var g in _model.ActiveGuides)
            {
                if (n == GuidePool) break;
                var key = (g.Vertical, Math.Round(g.Value, 4));
                bool seen = false;
                for (int i = 0; i < n && !seen; i++) seen = _guideKeys[i] == key;
                if (seen) continue;
                _guideKeys[n] = key;
                var line = _guides[n++];
                double x1 = g.Vertical ? Cx(g.Value) : OffX, x2 = g.Vertical ? Cx(g.Value) : OffX + HallW;
                double y1 = g.Vertical ? OffY : Cy(g.Value), y2 = g.Vertical ? OffY + HallH : Cy(g.Value);
                if (line.X1 != x1) line.X1 = x1;
                if (line.X2 != x2) line.X2 = x2;
                if (line.Y1 != y1) line.Y1 = y1;
                if (line.Y2 != y2) line.Y2 = y2;
                SetVisible(line, true);
            }
        }
        for (int i = n; i < GuidePool; i++) SetVisible(_guides[i], false);
    }

    private static readonly SolidColorBrush BayLit = Hex(Waveforms.Info(Waveform.Hover).Color, 0x18);

    private void UpdateBays()
    {
        string? lit = _model.Dragging is not null ? _model.CurrentBay?.Name : null;
        if (lit == _litBay) return;
        if (_litBay is not null && _bays.TryGetValue(_litBay, out var was))
        {
            was.Box.Fill = null;
            was.Box.Stroke = BayEdge;
            was.Label.Foreground = Muted;
        }
        if (lit is not null && _bays.TryGetValue(lit, out var now))
        {
            now.Box.Fill = BayLit;
            now.Box.Stroke = Wave(Waveform.Hover);
            now.Label.Foreground = Ink;
        }
        _litBay = lit;
    }

    private void UpdateHud()
    {
        var m = _model.Dragging ?? _model.Selected;
        SetText(StatValue(_selectedStat), m?.Name ?? "None");
        SetText(StatValue(_positionStat), m is null ? "–" : string.Create(CultureInfo.InvariantCulture, $"{m.Center.X:0.0}, {m.Center.Y:0.0}"));
        SetText(StatValue(_angleStat), m is null ? "–" : string.Create(CultureInfo.InvariantCulture, $"{m.Angle:0}°"));
        SetText(StatValue(_placedStat), _placed.ToString(CultureInfo.InvariantCulture));
    }

    private void UpdateList()
    {
        foreach (var view in _views.Values)
        {
            if (view.Detail is not { } detail) continue;
            var m = view.Machine;
            string? bay = _model.Bays.FirstOrDefault(b => b.Contains(m.Center))?.Name;
            if (detail.Text.Length > 0 && bay == view.ShownBay) continue;
            view.ShownBay = bay;
            SetText(detail, string.Create(CultureInfo.InvariantCulture,
                $"{bay ?? "Open floor"} · {m.Spec.Width:0.#} × {m.Spec.Depth:0.#} m, {m.Spec.Clearance:0.#} m clearance"));
        }
        string? selected = _model.Selected?.Id;
        if (selected == _shownSelection) return;
        _shownSelection = selected;
        foreach (var view in _views.Values)
        {
            if (view.Button is not { } button) continue;
            if (view.Machine.Id == selected)
            {
                button.Background = AccentTint;
                button.BorderBrush = Accent;
            }
            else
            {
                button.ClearValue(Control.BackgroundProperty);
                button.ClearValue(Control.BorderBrushProperty);
            }
        }
    }

    private void OnPulsed(HapticEvent e)
    {
        if (!(e.Sent || e.Outcome == PulseOutcome.Muted) || !e.Source.StartsWith("layout.", StringComparison.Ordinal)) return;
        var m = _model.Dragging ?? _model.Selected;
        string what = (e.Source, e.Waveform) switch
        {
            ("layout.pickup", _) => $"{m?.Name} picked up",
            ("layout.drag", Waveform.Collide) => e.Requested >= 0.9 ? "contact" : "service clearance",
            ("layout.drag", Waveform.Align) => GuideName(NewGuide()),
            ("layout.drag", Waveform.Hover) => $"entered {_model.CurrentBay?.Name ?? "a bay"}",
            ("layout.rotate", Waveform.Collide) => "can't turn",
            ("layout.rotate", _) => $"{m?.Angle:0}°",
            ("layout.drop", Waveform.Success) => "placed",
            ("layout.drop", _) => "moved back",
            _ => e.Source,
        };
        SetPill(_pill, $"{Waveforms.Info(e.Waveform).Name}: {what}", WaveTint(e.Waveform), Ink);
        _flashMs = e.TimeMs;
        _flashWave = e.Waveform;
        Services.WantFrames();
    }

    /// <summary>The guide that just engaged: one not engaged before this move, else the first.</summary>
    private Guide? NewGuide()
    {
        foreach (var g in _model.ActiveGuides)
            if (!_guidesBefore.Any(b => b.Id == g.Id)) return g;
        return _model.ActiveGuides.Count > 0 ? _model.ActiveGuides[0] : null;
    }

    private string GuideName(Guide? g)
    {
        if (g is null) return "a guide";
        if (g.Id.StartsWith("grid.", StringComparison.Ordinal) && int.TryParse(g.Id.AsSpan(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out int at))
            return g.Vertical ? $"column line {at / 8}" : $"column line {(char)('A' + at / 8 - 1)}";
        int dot = g.Id.LastIndexOf('.');
        string owner = dot < 0 ? g.Id : g.Id[..dot], edge = dot < 0 ? "" : g.Id[(dot + 1)..];
        if (_model.Aisles.FirstOrDefault(a => a.Name == owner) is { } aisle) return $"the {aisle.Name}'s edge";
        if (_model.Machines.FirstOrDefault(x => x.Id == owner) is { } other)
            return (edge.StartsWith("center", StringComparison.Ordinal) ? "centered on the " : "in line with the ") + LayoutModel.Noun(other.Name);
        return "a guide";
    }

    internal override void Tick(double nowMs)
    {
        bool springing = _spring is not null;
        if (_spring is { } s && nowMs - s.StartMs >= SpringMs) _spring = null;
        if (springing || nowMs - _flashMs < FlashMs + 60)
            foreach (var view in _views.Values) UpdateView(view, nowMs);
    }

    protected override void OnShown() => Refresh();

    protected override void OnHidden()
    {
        CancelDrag();
        _spring = null;
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    private static void SetFill(Shapes.Shape shape, Brush? brush)
    {
        if (!ReferenceEquals(shape.Fill, brush)) shape.Fill = brush;
    }

    private static void SetStroke(Shapes.Shape shape, Brush brush)
    {
        if (!ReferenceEquals(shape.Stroke, brush)) shape.Stroke = brush;
    }

    private static void SetVisible(UIElement element, bool visible)
    {
        var state = visible ? Visibility.Visible : Visibility.Collapsed;
        if (element.Visibility != state) element.Visibility = state;
    }

    private static string PillText(Border pill) => (pill.Child as TextBlock)?.Text ?? "";

    /// <summary>Moves the held machine's pointer from one point to another in small steps, about a frame apart.</summary>
    private async Task DragPath(Vec from, Vec to, double stepM = 0.1)
    {
        int steps = Math.Max(1, (int)Math.Ceiling((to - from).Length / stepM - 1e-9));
        for (int i = 1; i <= steps; i++)
        {
            await Smoke.Wait(16);
            Move(from + (to - from) * (i / (double)steps));
        }
    }

    private bool At(string id, Vec where) => (_model.Get(id).Center - where).Length < 1e-9;

    /// <summary>Whether a machine is drawn where the model has it: at <paramref name="where"/>, at its angle.</summary>
    private bool ShownAt(string id, Vec where)
    {
        var view = _views[id];
        var p = C(where);
        return Math.Abs(Canvas.GetLeft(view.Group) - p.X) < 0.01 && Math.Abs(Canvas.GetTop(view.Group) - p.Y) < 0.01
            && Math.Abs(view.Turn.Angle - view.Machine.Angle) < 1e-9 && Math.Abs(Canvas.GetLeft(view.Label) - (p.X - LabelWidth / 2)) < 0.01;
    }

    private string Turns(long mark, Smoke smoke) =>
        string.Join(",", smoke.Sent(mark).Where(e => e.Source == "layout.rotate").Select(e => e.Waveform.ToString()));

    internal override async Task SmokeAsync(Smoke smoke)
    {
        var root = Root;
        var cnc = _model.Get("cnc");
        var conveyor = _model.Get("conveyor");
        var robot = _model.Get("robot");
        var inspection = _model.Get("inspection");
        Vec cncHome = _home["cnc"].Center;
        smoke.Visible("floor.visible", _host, root);
        foreach (var view in _views.Values) smoke.Visible($"list.{view.Machine.Id}", view.Button, root);
        smoke.Visible("rotate.visible", _turnRight, root);
        smoke.Visible("reset.visible", _reset, root);
        smoke.Visible("pill.visible", _pill, root);
        smoke.Visible("message.visible", _message, root);
        var toRoot = _surface.TransformToVisual(null);
        double scale = (toRoot.TransformPoint(new Point(CanvasW, 0)).X - toRoot.TransformPoint(new Point(0, 0)).X) / CanvasW;
        var probe = new Vec(12.34, 5.67);
        // Point is single precision underneath, so a round trip is good to a few tenths of a micrometre, not to the last bit.
        double roundTrip = (ToHall(C(probe)) - probe).Length;
        bool hit = _model.HitTest(ToHall(C(cnc.Center)))?.Id == "cnc";
        smoke.Check("floor.drawn", _shapes > 100 && roundTrip < 1e-3 && hit && scale > 0.4,
            $"{_shapes} shapes drawn in {_drawMs:0.0} ms; the 40 × 24 m hall at {scale:0.00}× ({PxPerM * scale:0.0} px a metre); " +
            $"metres ↔ canvas round trip off by {roundTrip * 1e6:0.0} µm; the CNC mill hit-tested at its own center: {hit}");

        // Push the CNC mill into the robot cell: a soft Collide as it enters the robot's clearance, then a hard one at contact.
        ResetFloor();
        await Smoke.Wait(350);
        long mark = Bus.Mark;
        Press(cncHome);
        await DragPath(cncHome, new(9.5, 4.5));
        var collides = smoke.Sent(mark).Where(e => e.Waveform == Waveform.Collide).ToList();
        int hard = collides.Count(e => e.Requested >= 0.9), soft = collides.Count(e => e.Requested < 0.5);
        smoke.Check("drag.collide", smoke.Count(mark, Waveform.Grow) == 1 && hard == 1 && soft == 1 && Math.Abs(cnc.Center.X - 8.5) < 0.01
            && _model.InContact && ReferenceEquals(_views["cnc"].Body.Stroke, RedInk) && _ghost.Visibility == Visibility.Visible,
            $"{smoke.Summary(mark)} ({soft} soft, {hard} hard Collide); stopped at x {cnc.Center.X:0.00} m, flush with the robot cell; “{PillText(_pill)}”");

        // Keep pushing, and down: it slides along the robot cell's face, with no new contact pulse.
        mark = Bus.Mark;
        await DragPath(new(9.5, 4.5), new(10, 5.5));
        smoke.Check("drag.slide", Math.Abs(cnc.Center.X - 8.5) < 0.01 && cnc.Center.Y > 5.2
            && smoke.Sent(mark).Count(e => e.Waveform == Waveform.Collide && e.Requested >= 0.9) == 0
            && _message.Text.StartsWith("Let go here and it springs back", StringComparison.Ordinal),
            $"slid to ({cnc.Center.X:0.00}, {cnc.Center.Y:0.00}); {smoke.Summary(mark)}; “{_message.Text}”");

        // Let go there: refused with an Error and the reason, and it springs back home.
        mark = Bus.Mark;
        var outcome = Release();
        bool springing = _spring is not null;
        smoke.Check("drop.clearance", outcome == DropOutcome.Reverted && smoke.Count(mark, Waveform.Error) == 1 && springing && At("cnc", cncHome)
            && _message.Text.Contains("clearance", StringComparison.Ordinal) && ReferenceEquals(_message.Foreground, RedInk),
            $"{outcome}; {smoke.Summary(mark)}; “{_message.Text}”");
        await Smoke.Wait(SpringMs + 120);
        smoke.Check("drop.springback", _spring is null && ShownAt("cnc", cncHome),
            $"drawn at ({Canvas.GetLeft(_views["cnc"].Group):0.0}, {Canvas.GetTop(_views["cnc"].Group):0.0}) after {SpringMs:0} ms; home is ({Cx(cncHome.X):0.0}, {Cy(cncHome.Y):0.0})");

        // Leave it on the main aisle: refused.
        await Smoke.Wait(350);
        mark = Bus.Mark;
        Press(cncHome);
        await DragPath(cncHome, new(5, 12), 0.15);
        outcome = Release();
        smoke.Check("drop.aisle", outcome == DropOutcome.Reverted && smoke.Count(mark, Waveform.Error) == 1 && _message.Text.Contains("aisle", StringComparison.Ordinal),
            $"{outcome}; “{_message.Text}”");

        // A slow nudge onto a guide: an Align, and the guide drawn across the hall.
        await Smoke.Wait(SpringMs + 150);
        Press(cncHome);
        await Smoke.Wait(30);
        mark = Bus.Mark;
        Move(new(5, 4.45));
        int lines = _guides.Count(g => g.Visibility == Visibility.Visible);
        smoke.Check("guide.align", smoke.Count(mark, Waveform.Align) >= 1 && lines >= 1 && PillText(_pill).StartsWith("Align", StringComparison.Ordinal),
            $"{smoke.Summary(mark)}; {lines} guide line(s) drawn; y snapped to {cnc.Center.Y:0.00} m; “{PillText(_pill)}”");

        // Into the open part of Cell A, and let go: placed.
        mark = Bus.Mark;
        await DragPath(new(5, 4.45), new(5, 7));
        outcome = Release();
        smoke.Check("drop.placed", outcome == DropOutcome.Placed && smoke.Count(mark, Waveform.Success) == 1 && _message.Text.Contains("Cell A", StringComparison.Ordinal)
            && StatValue(_placedStat).Text == "1" && ReferenceEquals(_message.Foreground, GreenInk),
            $"{outcome} at ({cnc.Center.X:0.0}, {cnc.Center.Y:0.0}); {smoke.Summary(mark)}; “{_message.Text}”");

        // A click selects without placing: no outcome pulse, nothing counted.
        await Smoke.Wait(350);
        Press(conveyor.Center);
        await Smoke.Wait(60);
        mark = Bus.Mark;
        outcome = Release();
        smoke.Check("click.select", outcome == DropOutcome.Unchanged && _model.Selected == conveyor && smoke.Sent(mark).Count == 0
            && StatValue(_placedStat).Text == "1" && _message.Text.StartsWith("Conveyor selected", StringComparison.Ordinal),
            $"{outcome}; selected {_model.Selected?.Name}; “{_message.Text}”");

        // Select it from the list and turn it with the buttons: a Step every 15°, an Align at 90°.
        var listButton = Smoke.Find<Button>(root, "layout-machine-conveyor");
        bool invoked = listButton is not null && Smoke.Invoke(listButton);
        await Smoke.Wait(50);
        bool highlighted = ReferenceEquals(listButton?.Background, AccentTint);
        mark = Bus.Mark;
        for (int i = 0; i < 6; i++)
        {
            Smoke.Invoke(_turnRight);
            await Smoke.Wait(100);
        }
        string turns = Turns(mark, smoke);
        smoke.Check("rotate.buttons", invoked && highlighted && _model.Selected == conveyor && turns == "Step,Step,Step,Step,Step,Align"
            && conveyor.Angle == 90 && StatValue(_angleStat).Text == "90°" && ShownAt("conveyor", conveyor.Center),
            $"list button invoked: {invoked}, highlighted: {highlighted}; {turns} to {conveyor.Angle:0}°");

        // And with a wheel notch, a two-finger scroll, and the bracket keys.
        mark = Bus.Mark;
        var angles = new List<double>();
        WheelBy(-120, true);
        await Smoke.Wait(100);
        angles.Add(conveyor.Angle);
        WheelBy(UnitsPerDetent, false);
        await Smoke.Wait(100);
        angles.Add(conveyor.Angle);
        bool keys = Key((VirtualKey)219, false);
        await Smoke.Wait(100);
        angles.Add(conveyor.Angle);
        keys &= Key((VirtualKey)221, false);
        await Smoke.Wait(100);
        angles.Add(conveyor.Angle);
        turns = Turns(mark, smoke);
        smoke.Check("rotate.keys", keys && string.Join(",", angles) == "75,90,75,90" && turns == "Step,Align,Step,Align",
            $"notch back, scroll forward, [ then ]: {string.Join("° → ", angles)}°; {turns}");

        // The robot cell can't turn where it stands: a Collide, and the reason.
        SelectMachine("robot");
        await Smoke.Wait(100);
        mark = Bus.Mark;
        bool handled = Key(VirtualKey.R, false);
        smoke.Check("rotate.blocked", handled && robot.Angle == 0 && smoke.Count(mark, Waveform.Collide, "layout.rotate") == 1
            && _message.Text.Contains("clearance", StringComparison.Ordinal) && ReferenceEquals(_message.Foreground, RedInk),
            $"{smoke.Summary(mark)}; still {robot.Angle:0}°; “{_message.Text}”");

        // Take the inspection station out of the QA bay and back: one Hover on the way in, after a quiet moment.
        await Smoke.Wait(150);
        Vec qa = inspection.Center;
        Press(qa);
        await DragPath(qa, new(qa.X, 13.6));
        bool left = _model.CurrentBay is null;
        mark = Bus.Mark;
        await DragPath(new(qa.X, 13.6), qa, 0.05);
        var entry = smoke.Sent(mark);
        int hover = entry.FindIndex(e => e.Waveform == Waveform.Hover);
        double gap = hover > 0 ? entry[hover].TimeMs - entry[hover - 1].TimeMs : 0;
        smoke.Check("bay.hover", left && entry.Count(e => e.Waveform == Waveform.Hover) == 1 && _model.CurrentBay?.Name == "QA bay"
            && _litBay == "QA bay" && hover > 0 && gap >= LayoutModel.BayQuietMs - 0.5,
            $"left the bay: {left}; back in: {smoke.Summary(mark)}; the Hover came {gap:0} ms after the {(hover > 0 ? entry[hover - 1].Waveform : Waveform.None)}");
        mark = Bus.Mark;
        outcome = Release();
        smoke.Check("bay.drop", outcome == DropOutcome.Placed && smoke.Count(mark, Waveform.Success) == 1 && _message.Text.Contains("QA bay", StringComparison.Ordinal) && _litBay is null,
            $"{outcome} at ({inspection.Center.X:0.00}, {inspection.Center.Y:0.00}); “{_message.Text}”");

        // Reset puts everything back.
        bool reset = Smoke.Invoke(_reset);
        await Smoke.Wait(50);
        bool home = _model.Machines.All(m => m.Center == _home[m.Id].Center && m.Angle == _home[m.Id].Angle)
            && _views.Values.All(v => ShownAt(v.Machine.Id, _home[v.Machine.Id].Center));
        smoke.Check("reset", reset && home && _model.Selected is null && StatValue(_placedStat).Text == "0" && StatValue(_selectedStat).Text == "None",
            $"every machine home: {home}; placed {StatValue(_placedStat).Text}");

        // Esc mid-drag: back where it was, and nothing felt for it.
        await Smoke.Wait(350);
        Press(cncHome);
        await DragPath(cncHome, new(5, 7));
        mark = Bus.Mark;
        bool escaped = Key(VirtualKey.Escape, false);
        smoke.Check("drag.cancel", escaped && At("cnc", cncHome) && cnc.Angle == 0 && smoke.Sent(mark).Count == 0 && _model.Dragging is null
            && _ghost.Visibility == Visibility.Collapsed && _message.Text.StartsWith("Drag canceled", StringComparison.Ordinal) && !Key(VirtualKey.Escape, false),
            $"handled: {escaped}; “{_message.Text}”");

        // The picture: pushed into the robot cell, mid-drag. Then let go, and it springs home.
        await Smoke.Wait(350);
        Press(cncHome);
        await DragPath(cncHome, new(9.4, 5.2));
        await Smoke.Wait(60);
        bool red = ReferenceEquals(_views["cnc"].Body.Stroke, RedInk) && _model.InContact;
        await smoke.CaptureAsync(Tag);
        outcome = Release();
        await Smoke.Wait(SpringMs + 120);
        smoke.Check("final.springback", red && outcome == DropOutcome.Reverted && At("cnc", cncHome) && ShownAt("cnc", cncHome),
            $"in contact and drawn red: {red}; {outcome}, and drawn home again");
        ResetFloor();
    }
}
