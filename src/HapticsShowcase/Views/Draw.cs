using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Shapes = Microsoft.UI.Xaml.Shapes;

namespace HapticsShowcase.App.Views;

/// <summary>Helpers for the pages that draw on a Canvas. Angles are radians, clockwise from three o'clock (screen y points down).</summary>
internal static class Draw
{
    internal static T Place<T>(T element, double left, double top) where T : UIElement
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        return element;
    }

    internal static Shapes.Ellipse Circle(double cx, double cy, double radius, Brush? fill, Brush? stroke = null, double thickness = 0) =>
        Place(new Shapes.Ellipse { Width = 2 * radius, Height = 2 * radius, Fill = fill, Stroke = stroke, StrokeThickness = thickness }, cx - radius, cy - radius);

    internal static Point Polar(double cx, double cy, double angle, double radius) => new(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle));

    /// <summary>A radial line at <paramref name="angle"/> from radius <paramref name="from"/> out to <paramref name="to"/>.</summary>
    internal static Shapes.Line Spoke(double cx, double cy, double angle, double from, double to, double thickness, Brush color)
    {
        var a = Polar(cx, cy, angle, from);
        var b = Polar(cx, cy, angle, to);
        return Segment(a.X, a.Y, b.X, b.Y, color, thickness);
    }

    internal static Shapes.Line Segment(double x1, double y1, double x2, double y2, Brush color, double thickness, bool round = true) => new()
    {
        X1 = x1,
        Y1 = y1,
        X2 = x2,
        Y2 = y2,
        Stroke = color,
        StrokeThickness = thickness,
        StrokeStartLineCap = round ? PenLineCap.Round : PenLineCap.Flat,
        StrokeEndLineCap = round ? PenLineCap.Round : PenLineCap.Flat,
    };

    internal static Shapes.Rectangle Box(double left, double top, double width, double height, Brush? fill, double radius = 0, Brush? stroke = null, double thickness = 0) =>
        Place(new Shapes.Rectangle { Width = width, Height = height, Fill = fill, RadiusX = radius, RadiusY = radius, Stroke = stroke, StrokeThickness = thickness }, left, top);

    /// <summary>A two-stop gradient from <paramref name="from"/> to <paramref name="to"/> (hex colors), top-left to bottom-right or top to bottom.</summary>
    internal static LinearGradientBrush Gradient(string from, string to, bool diagonal = true)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(diagonal ? 0 : 0.5, 0), EndPoint = new Point(diagonal ? 1 : 0.5, 1) };
        brush.GradientStops.Add(new GradientStop { Color = Ui.ColorOf(from), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Ui.ColorOf(to), Offset = 1 });
        return brush;
    }

    /// <summary>Text centered on (<paramref name="cx"/>, <paramref name="cy"/>) in a box <paramref name="width"/> wide.</summary>
    internal static TextBlock Label(string text, double cx, double cy, double size, Brush color, double width = 120, Windows.UI.Text.FontWeight? weight = null)
    {
        var block = Ui.Text(text, size, color, weight);
        block.Width = width;
        block.TextAlignment = TextAlignment.Center;
        block.TextWrapping = TextWrapping.NoWrap;
        block.IsHitTestVisible = false;
        return Place(block, cx - width / 2, cy - size * 0.68);
    }
}
