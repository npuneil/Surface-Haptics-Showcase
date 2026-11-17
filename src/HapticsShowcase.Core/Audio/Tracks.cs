using static System.FormattableString;

namespace HapticsShowcase.Audio;

/// <summary>
/// The two records on the DJ Scratch decks, synthesized here like every sound in the showcase: no samples are shipped. Each is
/// exactly <see cref="Revolutions"/> turns of the platter at 33⅓ RPM (twelve bars at about 94 BPM), so its cue, the hook at the top
/// of the record, always sits at the same place on the vinyl, under the sticker. The hook plays alone, comes back on the first beat
/// of bars 5 and 9, and the last beat fades to silence, so looping back to the hook never clicks. The drum hits and the hooks are
/// the onsets you feel as they pass the stylus; hats, bass and chords are not.
/// </summary>
public static class Tracks
{
    public const int Revolutions = 17;
    public const int Bars = 12;
    public const int StepsPerBar = 16;

    /// <summary>Hits closer together than this are felt as one, named after the strongest.</summary>
    public const double MergeSeconds = 0.030;

    /// <summary>
    /// How loud both records are from bar 2 to the fade (RMS, full scale 1), so the crossfader swaps tracks without a jump in level.
    /// </summary>
    public const double BodyRms = 0.14;

    private const int Rate = Synth.Rate;
    private const int SineSize = 4096;

    public static readonly int Samples = (int)Math.Round(Revolutions * 60 / TurntableDeck.Rpm * Rate);

    public static readonly double Seconds = Samples / (double)Rate;

    public static readonly double BarSeconds = Seconds / Bars;

    public static readonly double BeatSeconds = BarSeconds / 4;

    /// <summary>A 16th note: one step of the drum patterns.</summary>
    public static readonly double StepSeconds = BarSeconds / StepsPerBar;

    /// <summary>The first sample of bar 2, where the beat comes in after the hook.</summary>
    public static readonly int BodyStart = (int)Math.Round(BarSeconds * Rate);

    private static readonly float[] SineTable = MakeSine();

    public static double Bpm => 60 / BeatSeconds;

    /// <summary>The bar (1 to 12) and beat (1 to 4) at <paramref name="seconds"/> into a record.</summary>
    public static (int Bar, int Beat) BarBeat(double seconds) =>
        (Math.Clamp((int)(seconds / BarSeconds) + 1, 1, Bars), Math.Clamp((int)(seconds % BarSeconds / BeatSeconds) + 1, 1, 4));

    /// <summary>
    /// Deck A, boom bap in D minor: a brass stab hook, swung drums with ghost notes, Rhodes chords (Dm9, Gm9, B♭maj7, A7) and an
    /// upright bass walking root, fifth, root and a note leading into the next chord.
    /// </summary>
    public static Record BrassTacks()
    {
        var score = new Score(swing: 0.18);
        float[] stab = BrassStab(), kick = Synth.Kick(), snare = Synth.Snare(), hat = Synth.Hat(), openHat = Synth.Hat(0.18, 29);
        // Rootless voicings: the bass plays the roots.
        int[][] chords = [[53, 57, 60, 64], [57, 58, 62, 65], [58, 62, 65, 69], [55, 61, 64, 69]];
        int[][] bassLines = [[38, 45, 38, 41], [43, 50, 43, 36], [34, 41, 34, 40], [33, 40, 33, 37]];
        var rhodes = chords.Select(Rhodes).ToArray();
        var bass = bassLines.SelectMany(line => line).Distinct().ToDictionary(note => note, Upright);

        score.Cue(stab, 1.7f, "Stab");
        float[] roll = [0.4f, 0.5f, 0.65f, 0.8f];
        for (int k = 0; k < roll.Length; k++) score.Hit(snare, 1, 12 + k, roll[k], "Snare", roll[k]);

        for (int bar = 2; bar <= Bars; bar++)
        {
            bool second = bar % 2 == 1;
            int chord = (bar - 1) % 4, end = bar == Bars ? 12 : StepsPerBar;
            if (chord == 0) score.Hit(stab, bar, 0, 1.2f, "Stab", 0.9);
            foreach (int step in second ? new[] { 0, 7, 10 } : new[] { 0, 10 }) score.Hit(kick, bar, step, 0.95f, "Kick", 0.85);
            foreach (int step in new[] { 4, 12 }.Where(s => s < end)) score.Hit(snare, bar, step, 0.75f, "Snare", 0.7);
            if (end > 15) score.Play(snare, bar, 15, 0.22f);
            for (int step = 0; step < end; step += 2) score.Play(step == 14 ? openHat : hat, bar, step, step % 4 == 0 ? 0.42f : 0.28f);
            score.Play(rhodes[chord], bar, 0, 0.55f, steps: 10);
            score.Play(rhodes[chord], bar, 10, 0.35f, steps: 6);
            int[] walk = second ? [0, 7, 10, 14] : [0, 6, 10, 14];
            for (int k = 0; k < walk.Length && walk[k] < end; k++)
                score.Play(bass[bassLines[chord][k]], bar, walk[k], 0.8f, steps: (k + 1 < walk.Length ? walk[k + 1] : StepsPerBar) - walk[k]);
        }
        return score.Master("Brass Tacks", Invariant($"Boom bap · {Bpm:0.#} BPM · D minor"), 101);
    }

    /// <summary>
    /// Deck B, electro funk in D minor: an orchestra-stab hook, an 808 kit (kick, clap, toms, cowbell), sixteenth hats, an octave
    /// synth bass and a string pad over Dm, C, B♭ and A.
    /// </summary>
    public static Record NeonHit()
    {
        var score = new Score(swing: 0);
        float[] hit = OrchestraHit(), kick = Kick808(), clap = Clap(), hat = Synth.Hat(0.035, 61), openHat = Synth.Hat(0.22, 67), cowbell = Cowbell();
        float[][] toms = [Tom808(220), Tom808(220), Tom808(174.6), Tom808(146.8)];
        int[][] chords = [[57, 62, 65], [55, 60, 64], [53, 58, 62], [52, 57, 61]];
        int[] roots = [38, 36, 34, 33];
        var pads = chords.Select(Pad).ToArray();
        var bass = roots.SelectMany(root => new[] { root, root + 12 }).ToDictionary(note => note, SynthBass);

        score.Cue(hit, 2.5f, "Stab");
        for (int k = 0; k < toms.Length; k++) score.Hit(toms[k], 1, 12 + k, 0.8f, "Tom", 0.6);

        for (int bar = 2; bar <= Bars; bar++)
        {
            bool second = bar % 2 == 1;
            int chord = (bar - 1) % 4, end = bar == Bars ? 12 : StepsPerBar;
            if (chord == 0) score.Hit(hit, bar, 0, 1.1f, "Stab", 0.9);
            foreach (int step in second ? new[] { 0, 3, 6, 11 } : new[] { 0, 7, 10 }) score.Hit(kick, bar, step, 0.9f, "Kick", 0.85);
            foreach (int step in new[] { 4, 12 }.Where(s => s < end)) score.Hit(clap, bar, step, 0.7f, "Clap", 0.7);
            for (int step = 0; step < end; step++) score.Play(second && step == 14 ? openHat : hat, bar, step, step % 4 == 2 ? 0.35f : 0.2f);
            if (bar is >= 6 and <= 8 or 10 or 11)
                foreach (int step in new[] { 2, 10 }) score.Play(cowbell, bar, step, 0.3f);
            for (int step = 0; step < end; step++) score.Play(bass[roots[chord] + (step % 2 == 1 ? 12 : 0)], bar, step, step % 2 == 0 ? 0.85f : 0.6f);
            score.Play(pads[chord], bar, 0, 0.3f);
        }
        return score.Master("Neon Hit", Invariant($"Electro funk · {Bpm:0.#} BPM · D minor"), 103);
    }

    /// <summary>The root-mean-square level of <paramref name="buffer"/> from <paramref name="from"/> up to (not including) <paramref name="to"/>.</summary>
    public static double Rms(float[] buffer, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++) sum += buffer[i] * (double)buffer[i];
        return Math.Sqrt(sum / Math.Max(1, to - from));
    }

    /// <summary>Hits closer together than <see cref="MergeSeconds"/> become one onset: the strongest names it, and a cue stays a cue.</summary>
    public static List<Onset> Merge(IEnumerable<Onset> onsets)
    {
        var merged = new List<Onset>();
        foreach (var onset in onsets.OrderBy(o => o.Seconds))
        {
            if (merged.Count > 0 && onset.Seconds - merged[^1].Seconds < MergeSeconds)
            {
                var kept = merged[^1];
                var strongest = onset.Strength > kept.Strength ? onset : kept;
                merged[^1] = kept with { Strength = strongest.Strength, Label = strongest.Label, Cue = kept.Cue || onset.Cue };
            }
            else
            {
                merged.Add(onset);
            }
        }
        return merged;
    }

    /// <summary>Lays sounds out on the grid of a record and masters it.</summary>
    private sealed class Score(double swing)
    {
        private readonly float[] _music = new float[Samples];
        private readonly List<Onset> _onsets = [];

        /// <summary>When a step of a bar (1 to 12) falls; odd 16ths land late by <c>swing</c> of a step.</summary>
        public static double At(int bar, int step, double swing) => ((bar - 1) * StepsPerBar + step + (step % 2 == 1 ? swing : 0)) * StepSeconds;

        public void Play(float[] sound, int bar, int step, float gain, double steps = double.PositiveInfinity) =>
            Add(_music, sound, At(bar, step, swing), gain, steps * StepSeconds);

        public void Hit(float[] sound, int bar, int step, float gain, string label, double strength)
        {
            Play(sound, bar, step, gain);
            _onsets.Add(new Onset(At(bar, step, swing), strength, label, false));
        }

        public void Cue(float[] sound, float gain, string label)
        {
            Play(sound, 1, 0, gain);
            _onsets.Add(new Onset(0, 1, label, true));
        }

        /// <summary>
        /// Fades everything out over 225 ms from the last beat (a break), glues the mix with gentle saturation, sets its level so the
        /// body (bar 2 to the fade) is <see cref="BodyRms"/> loud, then presses in the vinyl: a faint hiss and about three pops a
        /// second, locked to the groove so they scratch with the music.
        /// </summary>
        public Record Master(string name, string style, uint seed)
        {
            var music = _music;
            int fadeFrom = (int)Math.Round(At(Bars, 12, 0) * Rate), fade = (int)Math.Round(0.225 * Rate);
            for (int i = fadeFrom; i < music.Length; i++) music[i] *= (float)Math.Max(0, 1 - (i - fadeFrom) / (double)fade);

            float peak = 1e-6f;
            foreach (float v in music) peak = Math.Max(peak, Math.Abs(v));
            double drive = 1.4 / peak;
            for (int i = 0; i < music.Length; i++) music[i] = (float)Math.Tanh(music[i] * drive);
            double level = BodyRms / Rms(music, BodyStart, fadeFrom);
            for (int i = 0; i < music.Length; i++) music[i] *= (float)level;

            var rng = new Rng(seed);
            double last = 0;
            for (int i = 0; i < music.Length; i++)
            {
                double white = rng.Signed();
                music[i] += (float)(0.003 * (white - 0.5 * last));
                last = white;
            }
            int pops = (int)(3 * Seconds);
            for (int p = 0; p < pops; p++)
            {
                int at = rng.Range(0, music.Length - 120);
                double size = rng.Unit() < 0.12 ? 0.07 + 0.07 * rng.Unit() : 0.015 + 0.035 * rng.Unit();
                for (int i = 0; i < 120; i++) music[at + i] += (float)(size * Math.Exp(-i / 18.0) * (i % 2 == 0 ? 1 : -0.6));
            }
            return new Record(name, music, Rate, Merge(_onsets)) { Style = style };
        }
    }

    // Instruments. Each renders one note or hit once; the scores mix copies of it.

    /// <summary>
    /// The Brass Tacks hook: a D minor brass stab (D3 D4 F4 A4 D5), each note three detuned saws scooping up into pitch, through a
    /// filter that bites open on the attack, with breath on the front and a small room behind it.
    /// </summary>
    private static float[] BrassStab()
    {
        const double length = 0.45;
        var buffer = Silence(length + 0.6);
        var rng = new Rng(41);
        var (dt, phase) = Voices([50, 62, 65, 69, 74], [Cents(-7), 1, Cents(7)], rng);
        var tone = new Svf();
        var breath = new Svf(2200, 0.9);
        int n = (int)(length * Rate);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            if ((i & 15) == 0) tone.Set(t < 0.03 ? 600 + 3400 * t / 0.03 : 1500 + 2500 * Math.Exp(-(t - 0.03) / 0.12), 1.2);
            double scoop = Cents(-30 * Math.Max(0, 1 - t / 0.04));
            double air = breath.Band(rng.Signed()) * Math.Exp(-t / 0.03);
            double amp = Ramp(t, 0.008) * (0.7 + 0.3 * Math.Exp(-t / 0.09)) * Tail(t, length, 0.09);
            buffer[i] = (float)((tone.Low(Saws(dt, phase, scoop)) + 0.25 * air) * amp);
        }
        Room(buffer, 0.15, 0.72);
        return Synth.Normalize(buffer, 0.9f);
    }

    /// <summary>
    /// The Neon Hit hook: an orchestra stab. Strings from D2 to D5 (five saws a note), a brass layer and a timpani on D2 that drops
    /// into pitch, struck together with a crack of noise, in a room.
    /// </summary>
    private static float[] OrchestraHit()
    {
        const double length = 0.6, ring = 1.0;
        var buffer = Silence(ring + 0.5);
        var rng = new Rng(43);
        var (stringDt, stringPhase) = Voices([38, 50, 57, 62, 65, 69, 74], [Cents(-12), Cents(-6), 1, Cents(6), Cents(12)], rng);
        var (brassDt, brassPhase) = Voices([62, 65, 69], [Cents(-5), Cents(5)], rng);
        double[] ratios = [1, 1.504, 1.742, 2.0, 2.245, 2.494];
        double[] drum = [1, 0.6, 0.45, 0.35, 0.25, 0.18];
        var drumPhase = new double[ratios.Length];
        var drumDecay = ratios.Select((_, k) => Decay(0.5 / (1 + 0.5 * k))).ToArray();
        var strings = new Svf();
        var brass = new Svf();
        var crack = new Svf(3000, 0.7);
        double bend = 0.06, bendDecay = Decay(0.017);
        int n = (int)(ring * Rate);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate, s = 0;
            if (t < length)
            {
                if ((i & 15) == 0)
                {
                    strings.Set(2500 + 2500 * Math.Exp(-t / 0.15), 0.8);
                    brass.Set(t < 0.02 ? 800 + 2700 * t / 0.02 : 1600 + 1900 * Math.Exp(-(t - 0.02) / 0.1), 1.1);
                }
                double shape = Tail(t, length, 0.12);
                s += 4 * strings.Low(Saws(stringDt, stringPhase)) * Ramp(t, 0.004) * Math.Exp(-t / 0.18) * shape;
                s += brass.Low(Saws(brassDt, brassPhase)) * Ramp(t, 0.006) * Math.Exp(-t / 0.15) * shape;
            }
            double timpani = 0;
            for (int k = 0; k < ratios.Length; k++)
            {
                if ((drumPhase[k] += 73.42 * ratios[k] * (1 + bend) / Rate) >= 1) drumPhase[k] -= 1;
                timpani += drum[k] * Sine(drumPhase[k]);
                drum[k] *= drumDecay[k];
            }
            bend *= bendDecay;
            s += 0.32 * timpani * Ramp(t, 0.002) * Tail(t, ring, 0.1);
            s += 0.6 * crack.Band(rng.Signed()) * Math.Exp(-t / 0.012);
            buffer[i] = (float)s;
        }
        Room(buffer, 0.25, 0.72);
        return Synth.Normalize(buffer, 0.9f);
    }

    /// <summary>An electric piano chord: per note, an FM body (ratio 1) and a tine (ratio 14) that rings only on the attack, with a slow tremolo.</summary>
    private static float[] Rhodes(int[] notes)
    {
        const double length = 1.7;
        var buffer = Silence(length);
        double bodyDecay = Decay(0.3), tineDecay = Decay(0.025), tineFade = Decay(0.2), ampDecay = Decay(1.0);
        foreach (int note in notes)
        {
            double dt = Midi(note) / Rate, phase = 0, body = 0.22, tine = 0.5, fade = 1, amp = 1;
            for (int i = 0; i < buffer.Length; i++)
            {
                double t = i / (double)Rate;
                if ((phase += dt) >= 1) phase -= 1;
                double s = Sine(phase + (0.16 + body) * Sine(phase)) + 0.35 * fade * Sine(phase + tine * Sine(14 * phase));
                buffer[i] += (float)(s * amp * Ramp(t, 0.002) * (1 + 0.07 * Sine(4.6 * t)) * Tail(t, length, 0.08));
                body *= bodyDecay;
                tine *= tineDecay;
                fade *= tineFade;
                amp *= ampDecay;
            }
        }
        return Synth.Normalize(buffer, 0.9f);
    }

    /// <summary>A plucked upright bass note: eight harmonics, the upper ones dying first, a slight sharp bend on the pluck and the finger's thump.</summary>
    private static float[] Upright(int note)
    {
        const double length = 0.95;
        const int harmonics = 8;
        var buffer = Silence(length);
        var rng = new Rng((uint)note * 7919u);
        var thump = new Svf(220, 0.8);
        double dt = Midi(note) / Rate;
        var level = new double[harmonics];
        var decay = new double[harmonics];
        var phase = new double[harmonics];
        for (int k = 0; k < harmonics; k++)
        {
            level[k] = Math.Pow(k + 1, -1.15) * (k == 1 ? 1.3 : 1);
            decay[k] = Decay(0.75 / (1 + 0.7 * k));
        }
        double bend = 0.009, bendDecay = Decay(0.025), knock = 1, knockDecay = Decay(0.012);
        for (int i = 0; i < buffer.Length; i++)
        {
            double t = i / (double)Rate, step = dt * (1 + bend), s = 0;
            for (int k = 0; k < harmonics; k++)
            {
                if ((phase[k] += (k + 1) * step) >= 1) phase[k] -= 1;
                s += level[k] * Sine(phase[k]);
                level[k] *= decay[k];
            }
            s += 4 * knock * thump.Low(rng.Signed());
            buffer[i] = (float)(s * Ramp(t, 0.003) * Tail(t, length, 0.05));
            bend *= bendDecay;
            knock *= knockDecay;
        }
        return Synth.Normalize(buffer, 0.9f);
    }

    /// <summary>An 808 kick: a sine falling from 150 to 50 Hz, long and round, lightly saturated.</summary>
    private static float[] Kick808()
    {
        const double length = 0.38;
        var buffer = Silence(length);
        var rng = new Rng(47);
        double phase = 0, sweep = 1, sweepDecay = Decay(0.025), amp = 1, ampDecay = Decay(0.16);
        for (int i = 0; i < buffer.Length; i++)
        {
            double t = i / (double)Rate;
            phase += (50 + 100 * sweep) / Rate;
            double s = Sine(phase) * amp;
            if (t < 0.002) s += 0.3 * rng.Signed() * (1 - t / 0.002);
            buffer[i] = (float)(Math.Tanh(1.6 * s) * Tail(t, length, 0.04));
            sweep *= sweepDecay;
            amp *= ampDecay;
        }
        return Synth.Normalize(buffer, 0.95f);
    }

    /// <summary>An 808 clap: three quick slaps of band-passed noise 10 ms apart, then the room's tail.</summary>
    private static float[] Clap()
    {
        const double length = 0.3;
        var buffer = Silence(length);
        var rng = new Rng(53);
        var body = new Svf(1150, 1.4);
        var air = new Svf(5000, 0.7);
        for (int i = 0; i < buffer.Length; i++)
        {
            double t = i / (double)Rate, envelope = 0;
            for (int k = 0; k < 3; k++)
                if (t >= 0.0105 * k) envelope = Math.Max(envelope, Math.Exp(-(t - 0.0105 * k) / 0.0035));
            if (t >= 0.031) envelope = Math.Max(envelope, 0.8 * Math.Exp(-(t - 0.031) / 0.07));
            double noise = rng.Signed();
            buffer[i] = (float)((body.Band(noise) + 0.3 * air.High(noise)) * envelope * Tail(t, length, 0.03));
        }
        return Synth.Normalize(buffer, 0.85f);
    }

    /// <summary>An 808 tom: a sine that drops into its pitch, with a tap on the head.</summary>
    private static float[] Tom808(double hz)
    {
        const double length = 0.34;
        var buffer = Silence(length);
        var rng = new Rng((uint)(hz * 10));
        double phase = 0, sweep = 1, sweepDecay = Decay(0.04), amp = 1, ampDecay = Decay(0.16);
        for (int i = 0; i < buffer.Length; i++)
        {
            double t = i / (double)Rate;
            phase += hz * (1 + 0.5 * sweep) / Rate;
            double s = Sine(phase) * amp;
            if (t < 0.004) s += 0.25 * rng.Signed() * (1 - t / 0.004);
            buffer[i] = (float)(s * Ramp(t, 0.001) * Tail(t, length, 0.04));
            sweep *= sweepDecay;
            amp *= ampDecay;
        }
        return Synth.Normalize(buffer, 0.9f);
    }

    /// <summary>An 808 cowbell: square waves at 540 and 800 Hz through a band-pass, with a sharp then a slower decay.</summary>
    private static float[] Cowbell()
    {
        const double length = 0.3;
        var buffer = Silence(length);
        var tone = new Svf(1200, 1.0);
        double low = 0, high = 0, lowDt = 540.0 / Rate, highDt = 800.0 / Rate, fast = 0.65, slow = 0.35, fastDecay = Decay(0.012), slowDecay = Decay(0.11);
        for (int i = 0; i < buffer.Length; i++)
        {
            double t = i / (double)Rate;
            if ((low += lowDt) >= 1) low -= 1;
            if ((high += highDt) >= 1) high -= 1;
            double s = tone.Band(Square(low, lowDt) + Square(high, highDt));
            buffer[i] = (float)(s * (fast + slow) * Ramp(t, 0.0008) * Tail(t, length, 0.03));
            fast *= fastDecay;
            slow *= slowDecay;
        }
        return Synth.Normalize(buffer, 0.7f);
    }

    /// <summary>A plucky synth bass note one 16th long: a saw and a square through a resonant low-pass that snaps shut.</summary>
    private static float[] SynthBass(int note)
    {
        double length = StepSeconds - 0.006;
        var buffer = Silence(length);
        var tone = new Svf();
        double saw = 0, square = 0.25, sawDt = Midi(note) / Rate, squareDt = sawDt * Cents(5);
        double sweep = 1, sweepDecay = Decay(0.035), amp = 1, ampDecay = Decay(0.06);
        for (int i = 0; i < buffer.Length; i++)
        {
            double t = i / (double)Rate;
            if ((i & 15) == 0) tone.Set(180 + 2400 * sweep, 2.2);
            if ((saw += sawDt) >= 1) saw -= 1;
            if ((square += squareDt) >= 1) square -= 1;
            double s = tone.Low(Saw(saw, sawDt) + 0.5 * Square(square, squareDt));
            buffer[i] = (float)(s * Ramp(t, 0.002) * (0.55 + 0.45 * amp) * Tail(t, length, 0.012));
            sweep *= sweepDecay;
            amp *= ampDecay;
        }
        return Synth.Normalize(buffer, 0.9f);
    }

    /// <summary>A string-machine pad held for a bar: three detuned saws a note, darkened, swelling in over a quarter second.</summary>
    private static float[] Pad(int[] notes)
    {
        double length = BarSeconds + 0.35;
        var buffer = Silence(length);
        var (dt, phase) = Voices(notes, [Cents(-9), Cents(-2), Cents(8)], new Rng(59));
        var tone = new Svf(1900, 0.6);
        for (int i = 0; i < buffer.Length; i++)
        {
            double t = i / (double)Rate, swell = Ramp(t, 0.25);
            buffer[i] = (float)(tone.Low(Saws(dt, phase)) * swell * swell * (3 - 2 * swell) * Tail(t, length, 0.35));
        }
        return Synth.Normalize(buffer, 0.9f);
    }

    // DSP

    /// <summary>A small room: Schroeder's four damped combs into two allpasses, added so its peak is <paramref name="wet"/> of the dry peak.</summary>
    private static void Room(float[] buffer, double wet, double feedback)
    {
        double[][] combs = [new double[1687], new double[1753], new double[1617], new double[1543]];
        double[][] allpasses = [new double[605], new double[479]];
        var combAt = new int[combs.Length];
        var allpassAt = new int[allpasses.Length];
        var damped = new double[combs.Length];
        var tail = new double[buffer.Length];
        double dryPeak = 1e-9, wetPeak = 1e-9;
        for (int i = 0; i < buffer.Length; i++)
        {
            double x = buffer[i], y = 0;
            dryPeak = Math.Max(dryPeak, Math.Abs(x));
            for (int c = 0; c < combs.Length; c++)
            {
                double delayed = combs[c][combAt[c]];
                damped[c] = delayed * 0.75 + damped[c] * 0.25;
                combs[c][combAt[c]] = x + damped[c] * feedback;
                if (++combAt[c] == combs[c].Length) combAt[c] = 0;
                y += delayed;
            }
            for (int a = 0; a < allpasses.Length; a++)
            {
                double held = allpasses[a][allpassAt[a]];
                allpasses[a][allpassAt[a]] = y + held * 0.5;
                if (++allpassAt[a] == allpasses[a].Length) allpassAt[a] = 0;
                y = held - y;
            }
            tail[i] = y;
            wetPeak = Math.Max(wetPeak, Math.Abs(y));
        }
        double gain = wet * dryPeak / wetPeak;
        for (int i = 0; i < buffer.Length; i++) buffer[i] += (float)(tail[i] * gain);
    }

    /// <summary>Adds <paramref name="sound"/> at <paramref name="at"/> seconds, choked after <paramref name="maxSeconds"/> with a 12 ms fade.</summary>
    private static void Add(float[] into, float[] sound, double at, float gain, double maxSeconds)
    {
        int start = (int)Math.Round(at * Rate), length = sound.Length, fade = 0;
        if (maxSeconds * Rate < length)
        {
            length = Math.Max(0, (int)(maxSeconds * Rate));
            fade = Math.Min(length, (int)(0.012 * Rate));
        }
        for (int i = Math.Max(0, -start); i < length && start + i < into.Length; i++)
        {
            int left = length - i;
            into[start + i] += sound[i] * (left < fade ? gain * left / fade : gain);
        }
    }

    /// <summary>Detuned voices for each note: their phase steps (cycles a sample) and random starting phases.</summary>
    private static (double[] Dt, double[] Phase) Voices(int[] notes, double[] spread, Rng rng)
    {
        var dt = new double[notes.Length * spread.Length];
        var phase = new double[dt.Length];
        for (int v = 0; v < dt.Length; v++)
        {
            dt[v] = Midi(notes[v / spread.Length]) * spread[v % spread.Length] / Rate;
            phase[v] = rng.Unit();
        }
        return (dt, phase);
    }

    /// <summary>The mean of the voices' band-limited saws, advancing each one sample at <paramref name="ratio"/> times its pitch.</summary>
    private static double Saws(double[] dt, double[] phase, double ratio = 1)
    {
        double sum = 0;
        for (int v = 0; v < dt.Length; v++)
        {
            double step = dt[v] * ratio;
            if ((phase[v] += step) >= 1) phase[v] -= 1;
            sum += Saw(phase[v], step);
        }
        return sum / dt.Length;
    }

    /// <summary>A band-limited sawtooth (PolyBLEP), −1 to 1, <paramref name="t"/> cycles into its period, stepping <paramref name="dt"/> a sample.</summary>
    private static double Saw(double t, double dt) => 2 * t - 1 - Blep(t, dt);

    private static double Square(double t, double dt)
    {
        double half = t + 0.5;
        if (half >= 1) half -= 1;
        return (t < 0.5 ? 1 : -1) + Blep(t, dt) - Blep(half, dt);
    }

    private static double Blep(double t, double dt)
    {
        if (t < dt)
        {
            t /= dt;
            return t + t - t * t - 1;
        }
        if (t > 1 - dt)
        {
            t = (t - 1) / dt;
            return t * t + t + t + 1;
        }
        return 0;
    }

    /// <summary>sin(2π × <paramref name="cycles"/>) from a table, linearly interpolated (within 1e-6).</summary>
    private static double Sine(double cycles)
    {
        double x = (cycles - Math.Floor(cycles)) * SineSize;
        int i = (int)x;
        double f = x - i;
        i &= SineSize - 1;
        return SineTable[i] + (SineTable[i + 1] - SineTable[i]) * f;
    }

    private static float[] MakeSine()
    {
        var table = new float[SineSize + 1];
        for (int i = 0; i <= SineSize; i++) table[i] = (float)Math.Sin(2 * Math.PI * i / SineSize);
        return table;
    }

    private static double Midi(int note) => 440 * Math.Pow(2, (note - 69) / 12.0);

    private static double Cents(double cents) => Math.Pow(2, cents / 1200);

    /// <summary>Multiply by this every sample to fall by a factor of e every <paramref name="tau"/> seconds.</summary>
    private static double Decay(double tau) => Math.Exp(-1 / (tau * Rate));

    private static double Ramp(double t, double seconds) => t >= seconds ? 1 : t / seconds;

    private static double Tail(double t, double length, double release) => Math.Clamp((length - t) / release, 0, 1);

    private static float[] Silence(double seconds) => new float[(int)Math.Round(seconds * Rate)];

    /// <summary>
    /// A state-variable filter (Cytomic's trapezoidal SVF): stable while its cutoff sweeps, with low-, band- and high-pass outputs.
    /// </summary>
    private sealed class Svf
    {
        private double _k, _a1, _a2, _a3, _ic1, _ic2;

        public Svf(double hz = 1000, double q = 0.707) => Set(hz, q);

        public void Set(double hz, double q)
        {
            double g = Math.Tan(Math.PI * Math.Clamp(hz, 10, 0.45 * Rate) / Rate);
            _k = 1 / q;
            _a1 = 1 / (1 + g * (g + _k));
            _a2 = g * _a1;
            _a3 = g * _a2;
        }

        public double Low(double x)
        {
            Run(x, out _, out double low);
            return low;
        }

        public double Band(double x)
        {
            Run(x, out double band, out _);
            return band;
        }

        public double High(double x)
        {
            Run(x, out double band, out double low);
            return x - _k * band - low;
        }

        private void Run(double x, out double band, out double low)
        {
            double v3 = x - _ic2;
            band = _a1 * _ic1 + _a2 * v3;
            low = _ic2 + _a2 * _ic1 + _a3 * v3;
            _ic1 = 2 * band - _ic1;
            _ic2 = 2 * low - _ic2;
        }
    }
}
