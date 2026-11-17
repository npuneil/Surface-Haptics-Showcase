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
/// Every sound in the showcase, synthesized here at 48 kHz: no samples are shipped. The scratch record carries a sung "ahh", a
/// horn stab, a kick and a snare, the classic material DJs scratch; the beat is a boom-bap loop to scratch over.
/// </summary>
public static class Synth
{
    public const int Rate = 48000;

    /// <summary>A sung "ahh": a gliding voice through the formants of the vowel /a/ (F1 730, F2 1090, F3 2440 Hz).</summary>
    public static float[] Vowel(double seconds = 0.46, double startHz = 212, double endHz = 176)
    {
        int n = (int)(seconds * Rate);
        var buffer = new float[n];
        (double Hz, double Width, double Gain)[] formants = [(730, 90, 1.0), (1090, 110, 0.55), (2440, 170, 0.28), (3400, 250, 0.12)];
        var rng = new Rng(7);
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double f0 = startHz + (endHz - startHz) * (t / seconds);
            f0 *= 1 + 0.012 * Math.Sin(2 * Math.PI * 5.5 * t) * Math.Min(1, t / 0.12);
            phase += f0 / Rate;
            double s = 0;
            int harmonics = (int)(4800 / f0);
            for (int k = 1; k <= harmonics; k++)
            {
                double hz = k * f0, amp = 0;
                foreach (var (fHz, width, gain) in formants)
                {
                    double x = (hz - fHz) / width;
                    amp += gain / (1 + x * x);
                }
                s += amp / Math.Sqrt(k) * Math.Sin(2 * Math.PI * k * phase);
            }
            s += 0.015 * rng.Signed();
            buffer[i] = (float)(s * Envelope(t, seconds, 0.018, 0.12));
        }
        return Normalize(buffer, 0.9f);
    }

    /// <summary>A brass stab: a B-flat chord whose brightness opens on the attack.</summary>
    public static float[] Horn(double seconds = 0.36)
    {
        int n = (int)(seconds * Rate);
        var buffer = new float[n];
        double[] notes = [233.08, 293.66, 349.23, 466.16];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double bright = 2.5 + 9 * Math.Min(1, t / 0.03) * Math.Exp(-t / 0.25);
            double s = 0;
            for (int note = 0; note < notes.Length; note++)
            {
                double f = notes[note] * (1 + 0.0015 * (note - 1.5));
                for (int k = 1; k <= 14; k++) s += Math.Pow(k, -0.7) * Math.Exp(-(k - 1) / bright) * Math.Sin(2 * Math.PI * k * f * t);
            }
            double body = t < 0.01 ? 1 : 0.62 + 0.38 * Math.Exp(-(t - 0.01) / 0.08);
            buffer[i] = (float)(s * body * Envelope(t, seconds, 0.008, 0.07));
        }
        return Normalize(buffer, 0.85f);
    }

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

    /// <summary>A two-bar boom-bap loop (kick, snare, swung hats), <paramref name="seconds"/> long.</summary>
    public static float[] BreakLoop(double bpm, out double seconds)
    {
        double sixteenth = 60.0 / bpm / 4;
        seconds = 32 * sixteenth;
        var buffer = new float[(int)Math.Round(seconds * Rate)];
        float[] kick = Kick(), snare = Snare(), hat = Hat(), open = Hat(0.18, 29);
        int[] kicks = [0, 10, 16, 23, 26];
        int[] snares = [4, 12, 20, 28];
        for (int step = 0; step < 32; step++)
        {
            double at = step * sixteenth + (step % 2 == 1 ? 0.18 * sixteenth : 0);
            if (kicks.Contains(step)) Mix(buffer, kick, at, 0.95f);
            if (snares.Contains(step)) Mix(buffer, snare, at, 0.75f);
            if (step is 15 or 31) Mix(buffer, snare, at, 0.22f);
            if (step % 2 == 0) Mix(buffer, step == 14 || step == 30 ? open : hat, at, step % 4 == 0 ? 0.42f : 0.28f);
        }
        for (int i = 0; i < buffer.Length; i++) buffer[i] = (float)Math.Tanh(buffer[i] * 1.1);
        return buffer;
    }

    public static void Mix(float[] into, float[] sound, double atSeconds, float gain)
    {
        int start = (int)Math.Round(atSeconds * Rate);
        for (int i = 0; i < sound.Length && start + i < into.Length; i++)
            if (start + i >= 0) into[start + i] += sound[i] * gain;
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
