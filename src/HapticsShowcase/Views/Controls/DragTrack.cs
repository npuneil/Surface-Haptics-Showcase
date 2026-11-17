using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Controls;

/// <summary>
/// A horizontal fader you can feel: press and drag, two-finger scroll (or mouse wheel), or arrow keys. It doesn't own its value:
/// it raises <see cref="Dragged"/> with the value asked for, the page's model decides (and may pin it at a limit), and the page
/// shows the result with <see cref="SetValue"/>. That's what lets a hard limit hold the thumb while the hand keeps pushing.
/// </summary>
internal sealed class DragTrack : UserControl
{
    private const double TrackHeight = 6, ThumbWidth = 16, ThumbHeight = 30, Inset = ThumbWidth / 2 + 2;

    private readonly Canvas _canvas = new() { Height = 52, Background = Transparent };
    private readonly Rectangle _track = new() { Height = TrackHeight, RadiusX = 3, RadiusY = 3, Fill = Line };
    private readonly Rectangle _fill = new() { Height = TrackHeight, RadiusX = 3, RadiusY = 3, Fill = Accent };
    private readonly Border _thumb = new()
    {
        Width = ThumbWidth,
        Height = ThumbHeight,
        CornerRadius = new CornerRadius(5),
        Background = Ink,
        BorderBrush = White,
        BorderThickness = new Thickness(2),
        Child = new Rectangle { Width = 8, Height = 2, Fill = White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };
    private readonly List<(double From, double To, Brush Brush, Rectangle Shape)> _zones = [];
    private readonly List<(double Value, Brush Brush, Rectangle Tick, TextBlock? Label)> _markers = [];
    private double _wheelCarry;
    private bool _dragging;

    internal DragTrack(double minimum, double maximum, double value, double step, string id, string name)
    {
        Minimum = minimum;
        Maximum = maximum;
        Step = step;
        Value = Math.Clamp(value, minimum, maximum);
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        Content = _canvas;
        _canvas.Children.Add(_track);
        _canvas.Children.Add(_fill);
        _canvas.Children.Add(_thumb);
        Named(this, id, name);
        _canvas.SizeChanged += (_, _) => Layout();
        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += (_, e) => EndDrag(e.Pointer);
        PointerCaptureLost += (_, e) => EndDrag(e.Pointer);
        PointerWheelChanged += OnWheel;
        PointerEntered += (_, _) => Entered?.Invoke();
        KeyDown += OnKey;
    }

    internal double Minimum { get; }

    internal double Maximum { get; }

    /// <summary>One arrow-key press, or one mouse-wheel notch.</summary>
    internal double Step { get; }

    internal double Value { get; private set; }

    /// <summary>Where the fill starts (the fader's zero); defaults to the minimum.</summary>
    internal double Origin { get; set; } = double.NaN;

    internal Brush FillBrush { get => _fill.Fill; set => _fill.Fill = value; }

    internal bool IsDragging => _dragging;

    /// <summary>The value the hand asked for. The handler should update its model, then call <see cref="SetValue"/>.</summary>
    internal event Action<double>? Dragged;

    internal event Action? Released;

    internal event Action? Entered;

    /// <summary>Asks for a value exactly as a drag to it would (the smoke test drives the page this way).</summary>
    internal void Request(double value) => Dragged?.Invoke(Math.Clamp(value, Minimum, Maximum));

    internal void SetValue(double value)
    {
        Value = Math.Clamp(value, Minimum, Maximum);
        Layout();
    }

    internal DragTrack AddZone(double from, double to, Brush brush)
    {
        var shape = new Rectangle { Height = TrackHeight + 6, Fill = brush, RadiusX = 2, RadiusY = 2 };
        _canvas.Children.Insert(0, shape);
        _zones.Add((from, to, brush, shape));
        Layout();
        return this;
    }

    internal DragTrack AddMarker(double value, string? label, Brush brush)
    {
        var tick = new Rectangle { Width = 2, Height = 14, Fill = brush };
        _canvas.Children.Insert(0, tick);
        TextBlock? text = null;
        if (label is not null)
        {
            text = Text(label, 11, brush);
            text.TextWrapping = TextWrapping.NoWrap;
            _canvas.Children.Add(text);
        }
        _markers.Add((value, brush, tick, text));
        Layout();
        return this;
    }

    private double X(double value)
    {
        double width = Math.Max(1, _canvas.ActualWidth - 2 * Inset);
        return Inset + width * (value - Minimum) / (Maximum - Minimum);
    }

    private double ValueAt(double x)
    {
        double width = Math.Max(1, _canvas.ActualWidth - 2 * Inset);
        return Math.Clamp(Minimum + (x - Inset) / width * (Maximum - Minimum), Minimum, Maximum);
    }

    private void Layout()
    {
        double width = _canvas.ActualWidth;
        if (width <= 0) return;
        double mid = 18;
        _track.Width = Math.Max(0, width - 2 * Inset);
        Canvas.SetLeft(_track, Inset);
        Canvas.SetTop(_track, mid - TrackHeight / 2);
        double origin = double.IsNaN(Origin) ? Minimum : Origin;
        double a = X(origin), b = X(Value);
        _fill.Width = Math.Abs(b - a);
        Canvas.SetLeft(_fill, Math.Min(a, b));
        Canvas.SetTop(_fill, mid - TrackHeight / 2);
        foreach (var (from, to, _, shape) in _zones)
        {
            double x0 = X(from), x1 = X(to);
            shape.Width = Math.Max(0, x1 - x0);
            Canvas.SetLeft(shape, x0);
            Canvas.SetTop(shape, mid - (TrackHeight + 6) / 2);
        }
        foreach (var (value, _, tick, label) in _markers)
        {
            double x = X(value);
            Canvas.SetLeft(tick, x - 1);
            Canvas.SetTop(tick, mid - 7);
            if (label is null) continue;
            label.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, Math.Clamp(x - label.DesiredSize.Width / 2, 0, Math.Max(0, width - label.DesiredSize.Width)));
            Canvas.SetTop(label, mid + 14);
        }
        Canvas.SetLeft(_thumb, b - ThumbWidth / 2);
        Canvas.SetTop(_thumb, mid - ThumbHeight / 2);
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        Focus(FocusState.Pointer);
        _dragging = CapturePointer(e.Pointer);
        Dragged?.Invoke(ValueAt(e.GetCurrentPoint(_canvas).Position.X));
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        Dragged?.Invoke(ValueAt(e.GetCurrentPoint(_canvas).Position.X));
        e.Handled = true;
    }

    private void EndDrag(Pointer pointer)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleasePointerCapture(pointer);
        Released?.Invoke();
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_canvas);
        double units = Services.WheelUnits(point);
        e.Handled = true;
        if (Services.IsNotch(point))
        {
            Dragged?.Invoke(Math.Clamp(Value + Math.Sign(units) * Step * Math.Max(1, Math.Abs(units) / 120), Minimum, Maximum));
            return;
        }
        // A precision touchpad: move the fader like a drag, about one track width for a long two-finger swipe.
        _wheelCarry += units / 1200 * (Maximum - Minimum);
        if (Math.Abs(_wheelCarry) < Step / 4) return;
        double next = Math.Clamp(Value + _wheelCarry, Minimum, Maximum);
        _wheelCarry = 0;
        Dragged?.Invoke(next);
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        double? next = e.Key switch
        {
            VirtualKey.Left or VirtualKey.Down => Value - Step,
            VirtualKey.Right or VirtualKey.Up => Value + Step,
            VirtualKey.PageDown => Value - Step * 5,
            VirtualKey.PageUp => Value + Step * 5,
            VirtualKey.Home => Minimum,
            VirtualKey.End => Maximum,
            _ => null,
        };
        if (next is not { } value) return;
        e.Handled = true;
        Dragged?.Invoke(Math.Clamp(value, Minimum, Maximum));
        Released?.Invoke();
    }
}
