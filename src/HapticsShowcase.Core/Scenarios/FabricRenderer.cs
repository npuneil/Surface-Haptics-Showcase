using HapticsShowcase.Haptics;

namespace HapticsShowcase.Scenarios;

/// <summary>
/// Where velvet's pile has been brushed: toward +1 where it was smoothed down with the nap (a lighter sheen), toward -1 where it
/// was pushed up against it (deeper color), the way a real velvet sleeve keeps a finger's trail.
/// </summary>
public sealed class VelvetNap
{
    public const double Cell = 4;
    public const double Radius = 14;

    private readonly float[] _state;
    private readonly int _columns, _rows;

    public VelvetNap(double width, double height)
    {
        Width = width;
        Height = height;
        _columns = Math.Max(1, (int)Math.Ceiling(width / Cell) + 1);
        _rows = Math.Max(1, (int)Math.Ceiling(height / Cell) + 1);
        _state = new float[_columns * _rows];
    }

    public double Width { get; }

    public double Height { get; }

    public double At(double x, double y)
    {
        int c = Math.Clamp((int)(x / Cell), 0, _columns - 1), r = Math.Clamp((int)(y / Cell), 0, _rows - 1);
        return _state[r * _columns + c];
    }

    /// <summary>Brushes the pile along a stroke; returns the DIP rectangle that changed, or null.</summary>
    public (double X, double Y, double Width, double Height)? Brush(double x0, double y0, double x1, double y1)
    {
        double dx = x1 - x0, dy = y1 - y0, length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.5) return null;
        float target = dy > 0 ? 1f : -1f;
        double weight = Math.Abs(dy) / length;
        if (weight < 0.15) return null;
        double left = Math.Min(x0, x1) - Radius, right = Math.Max(x0, x1) + Radius, top = Math.Min(y0, y1) - Radius, bottom = Math.Max(y0, y1) + Radius;
        int c0 = Math.Max(0, (int)(left / Cell)), c1 = Math.Min(_columns - 1, (int)(right / Cell) + 1);
        int r0 = Math.Max(0, (int)(top / Cell)), r1 = Math.Min(_rows - 1, (int)(bottom / Cell) + 1);
        for (int r = r0; r <= r1; r++)
        {
            for (int c = c0; c <= c1; c++)
            {
                double px = (c + 0.5) * Cell, py = (r + 0.5) * Cell;
                double t = Math.Clamp(((px - x0) * dx + (py - y0) * dy) / (length * length), 0, 1);
                double ex = x0 + dx * t - px, ey = y0 + dy * t - py, d = Math.Sqrt(ex * ex + ey * ey);
                if (d >= Radius) continue;
                double falloff = 1 - d / Radius;
                ref float s = ref _state[r * _columns + c];
                s += (float)((target - s) * 0.55 * weight * falloff);
            }
        }
        return (c0 * Cell, r0 * Cell, (c1 - c0 + 1) * Cell, (r1 - r0 + 1) * Cell);
    }

    public void Reset() => Array.Clear(_state);
}

/// <summary>Draws a fabric swatch from the same geometry <see cref="FabricModel"/> feels, into a BGRA buffer.</summary>
public static class FabricRenderer
{
    /// <summary>
    /// Renders pixels [x0, x1) × [y0, y1) of a <paramref name="widthPx"/> × <paramref name="heightPx"/> BGRA buffer drawn at
    /// <paramref name="scale"/> pixels per DIP. Opaque, so premultiplied and straight alpha agree.
    /// </summary>
    public static void Render(FabricKind kind, byte[] bgra, int widthPx, int heightPx, double scale, VelvetNap? nap = null,
        int x0 = 0, int y0 = 0, int x1 = int.MaxValue, int y1 = int.MaxValue)
    {
        if (bgra.Length < widthPx * heightPx * 4) throw new ArgumentException("The buffer is smaller than the image.", nameof(bgra));
        x0 = Math.Max(0, x0);
        y0 = Math.Max(0, y0);
        x1 = Math.Min(widthPx, x1);
        y1 = Math.Min(heightPx, y1);
        if (x1 <= x0 || y1 <= y0) return;
        var (br, bg, bb) = ParseColor(Fabrics.Info(kind).Color);
        Parallel.For(y0, y1, py =>
        {
            int row = py * widthPx * 4;
            for (int px = x0; px < x1; px++)
            {
                double x = (px + 0.5) / scale, y = (py + 0.5) / scale;
                var (r, g, b) = Shade(kind, x, y, nap, br, bg, bb);
                int i = row + px * 4;
                bgra[i] = ToByte(b);
                bgra[i + 1] = ToByte(g);
                bgra[i + 2] = ToByte(r);
                bgra[i + 3] = 255;
            }
        });
    }

    public static (double R, double G, double B) Shade(FabricKind kind, double x, double y, VelvetNap? nap, double br, double bg, double bb)
    {
        switch (kind)
        {
            case FabricKind.Corduroy:
            {
                // A wale is a rounded cord between grooves; the grooves sit where the Clicks are (every 12 DIP).
                double cx = HapticMath.Mod(x, FabricModel.CordWale) / FabricModel.CordWale;
                double cord = Math.Sin(Math.PI * cx);
                double fibers = Noise.Unit((int)Math.Floor(x * 1.5), (int)Math.Floor(y / 5), 0xC0D) * 0.1 - 0.05;
                double light = 0.42 + 0.6 * Math.Pow(cord, 0.6) + 0.1 * Math.Cos(Math.PI * cx) * cord + fibers;
                return (br * light, bg * light, bb * light);
            }
            case FabricKind.Denim:
            {
                double u = FabricModel.TwillU(x, y);
                long nearest = (long)Math.Round(u / FabricModel.TwillSpacing);
                double t = u / FabricModel.TwillSpacing - nearest;
                double ridge = Math.Pow(Math.Cos(Math.PI * t), 2);
                bool slub = FabricModel.IsSlub(nearest);
                double weft = Noise.Unit((int)Math.Floor(x * 1.3), (int)Math.Floor(y * 1.3), 0xDE) > 0.84 ? 1 : 0;
                double mix = Math.Clamp(0.12 + 0.42 * ridge * (slub ? 1.45 : 1) + 0.16 * weft, 0, 1);
                return (Lerp(br * 0.85, 140, mix), Lerp(bg * 0.85, 158, mix), Lerp(bb * 0.85, 196, mix));
            }
            case FabricKind.CableKnit:
            {
                var (column, inCable) = FabricModel.CableAt(x);
                double r = x - FabricModel.CableStart - column * FabricModel.CableColumn;
                double fuzz = Noise.Unit((int)Math.Floor(x * 1.2), (int)Math.Floor(y * 1.2), 0xCAB) * 0.08 - 0.04;
                double light;
                if (inCable)
                {
                    double lx = r / FabricModel.CableWidth;
                    double ry = HapticMath.Mod(y + FabricModel.CableOffset(column), FabricModel.CableTwist) / FabricModel.CableTwist;
                    double dome = Math.Sin(Math.PI * lx);
                    double strand = 0.5 + 0.5 * Math.Cos(2 * Math.PI * (ry * 2 + (lx - 0.5) * (ry < 0.5 ? 1.2 : -1.2)));
                    double twist = SmoothStep(0, 0.1, ry) * SmoothStep(0, 0.1, 1 - ry);
                    double edge = SmoothStep(0, 0.08, Math.Min(lx, 1 - lx));
                    light = (0.55 + 0.33 * dome + 0.12 * strand) * (0.72 + 0.28 * twist) * (0.68 + 0.32 * edge);
                }
                else
                {
                    double gy = HapticMath.Mod(y, FabricModel.PurlRow) / FabricModel.PurlRow;
                    double bump = Math.Sin(Math.PI * gy) * (0.6 + 0.4 * Math.Sin(Math.PI * HapticMath.Mod(x, 6) / 6));
                    light = (0.5 + 0.24 * bump) * 0.86;
                }
                light += fuzz;
                return (br * light, bg * light, bb * light);
            }
            case FabricKind.Leather:
            {
                var (_, d1, d2) = Pebbles.Nearest(x, y);
                double dome = Math.Clamp(1 - d1 / 11, 0, 1);
                double crease = SmoothStep(0, 1.8, d2 - d1);
                double pore = Noise.Unit((int)Math.Floor(x * 2), (int)Math.Floor(y * 2), 0x1EA) > 0.93 ? -0.08 : 0;
                double light = (0.55 + 0.42 * dome * dome) * (0.42 + 0.58 * crease) + pore;
                return (br * light, bg * light, bb * light);
            }
            case FabricKind.Velvet:
            {
                double crush = Noise.Smooth(x / 38, y / 38, 0x7E1);
                double brushed = nap?.At(x, y) ?? 0;
                double light = 0.6 + 0.4 * crush + 0.32 * brushed;
                return (br * light, bg * light, bb * light);
            }
            case FabricKind.Silk:
            {
                double s = 0.5 + 0.5 * Math.Cos(2 * Math.PI * (x + y) / FabricModel.SilkBand);
                double light = 0.8 + 0.24 * s;
                return (Math.Min(255, br * light), Math.Min(255, bg * light), Math.Min(255, bb * light));
            }
            default:
                return (br, bg, bb);
        }
    }

    public static (double R, double G, double B) ParseColor(string hex)
    {
        hex = hex.TrimStart('#');
        return (Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..6], 16));
    }

    private static byte ToByte(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
