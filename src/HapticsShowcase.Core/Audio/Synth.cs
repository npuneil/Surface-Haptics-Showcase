namespace HapticsShowcase.Audio;

/// <summary>A small deterministic random source (xorshift), so every build sounds and looks the same.</summary>
public sealed class Rng(uint seed)
{
    private uint _state = seed == 0 ? 0x2545F491u : seed;

    public uint Next()
    {
        uint x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return _state = x;
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double Unit() => (Next() >> 8) / 16777216.0;

    /// <summary>Uniform in [-1, 1).</summary>
    public double Signed() => 2 * Unit() - 1;

    /// <summary>Roughly normal, mean 0 and deviation 1 (sum of four uniforms).</summary>
    public double Gaussian() => (Unit() + Unit() + Unit() + Unit() - 2) * 1.7320508;

    public int Range(int min, int maxExclusive) => min + (int)(Unit() * (maxExclusive - min));
}

/// <summary>
/// Every sound in the showcase, synthesized here at 48 kHz: no samples are shipped. This holds the drums and the safe dial's
/// sounds; the two DJ records are scored from these and more instruments in <see cref="Tracks"/>.
/// </summary>
public static class Synth
{
    public const int Rate = 48000;

    public static float[] Kick(double seconds = 0.30)
    {
        int n = (int)(seconds * Rate);
        var buffer = new float[n];
        var rng = new Rng(3);
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            phase += (45 + 90 * Math.Exp(-t / 0.035)) / Rate;
            double s = Math.Sin(2 * Math.PI * phase) * Math.Exp(-t / 0.17);
            if (t < 0.003) s += 0.5 * rng.Signed() * (1 - t / 0.003);
            buffer[i] = (float)(s * Envelope(t, seconds, 0.001, 0.03));
        }
        return Normalize(buffer, 0.95f);
    }

    public static float[] Snare(double seconds = 0.22)
    {
        int n = (int)(seconds * Rate);
        var buffer = new float[n];
        var rng = new Rng(11);
        double last = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double white = rng.Signed();
            double bright = white - 0.6 * last;
            last = white;
            double s = 0.55 * Math.Sin(2 * Math.PI * 185 * t) * Math.Exp(-t / 0.045) + 0.75 * bright * Math.Exp(-t / 0.075);
            buffer[i] = (float)(s * Envelope(t, seconds, 0.001, 0.03));
        }
        return Normalize(buffer, 0.8f);
    }

    public static float[] Hat(double seconds = 0.05, uint seed = 13)
    {
        int n = (int)(seconds * Rate);
        var buffer = new float[n];
        var rng = new Rng(seed);
        double last = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double white = rng.Signed();
            double s = (white - last) * Math.Exp(-t / (seconds * 0.25));
            last = white;
            buffer[i] = (float)s;
        }
        return Normalize(buffer, 0.45f);
    }

    /// <summary>The safe dial's light detent tick.</summary>
    public static float[] Tick()
    {
        int n = (int)(0.012 * Rate);
        var buffer = new float[n];
        var rng = new Rng(17);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            buffer[i] = (float)((0.6 * Math.Sin(2 * Math.PI * 3100 * t) + 0.4 * rng.Signed()) * Math.Exp(-t / 0.0018));
        }
        return Normalize(buffer, 0.35f);
    }

    /// <summary>A tumbler dropping into its gate: a low thud with a metallic ring.</summary>
    public static float[] Clunk()
    {
        int n = (int)(0.16 * Rate);
        var buffer = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double s = Math.Sin(2 * Math.PI * 120 * t) * Math.Exp(-t / 0.03) + 0.35 * Math.Sin(2 * Math.PI * 1870 * t) * Math.Exp(-t / 0.05)
                + 0.2 * Math.Sin(2 * Math.PI * 2650 * t) * Math.Exp(-t / 0.04);
            buffer[i] = (float)(s * Envelope(t, 0.16, 0.0008, 0.02));
        }
        return Normalize(buffer, 0.8f);
    }

    public static float[] Normalize(float[] buffer, float peak)
    {
        float max = 0;
        foreach (float v in buffer) max = Math.Max(max, Math.Abs(v));
        if (max > 1e-6f)
        {
            float k = peak / max;
            for (int i = 0; i < buffer.Length; i++) buffer[i] *= k;
        }
        return buffer;
    }

    private static double Envelope(double t, double length, double attack, double release) =>
        Math.Clamp(Math.Min(t / attack, (length - t) / release), 0, 1);
}
