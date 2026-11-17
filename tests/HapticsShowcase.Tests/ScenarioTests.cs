using HapticsShowcase.Audio;
using HapticsShowcase.Haptics;
using HapticsShowcase.Scenarios;

namespace HapticsShowcase.Tests;

/// <summary>The six prototypes' haptic contracts: what each gesture must make you feel, and what must stay quiet.</summary>
internal static class ScenarioTests
{
    private static readonly Lazy<Record> TrackA = new(Tracks.BrassTacks);
    private static readonly Lazy<Record> TrackB = new(Tracks.NeonHit);

    public static void Register(Action<string, Action> add)
    {
        add("dj: a turn from the cue feels the hook, then each drum hit, on both tracks", DjRevolution);
        add("dj: a baby scratch Collides on each reversal, a tremor doesn't", DjBabyScratch);
        add("dj: pitch fader Steps per percent and Aligns at zero", DjPitch);
        add("dj: two-finger scroll grabs, then lets go when scrolling stops", DjWheel);
        add("dj: Cue drops the needle on the hook; a held record stays there", DjCue);
        add("dj: the crossfader cuts each deck in and out with an Align", DjCrossfader);
        add("dj: a cut button silences its deck only, Press down and Release up", DjCut);
        add("tracks: two different 30.6 s records, 17 turns each, one cue on the hook", TracksShape);
        add("tracks: matched loudness, a standout hook, a silent tail, a click-free loop", TracksLevels);
        add("tracks: hits under 30 ms apart merge into one onset", TracksMerge);
        add("deck: plays forward, silences when held, plays backward", DeckRender);
        add("mixer: two decks, voices and limiter stay in range", MixerRange);
        add("safe: opens by feel (right, left, right)", SafeOpens);
        add("safe: the wrong direction never catches", SafeWrongDirection);
        add("safe: whole-number turns click and catch on arrival", SafeWholeNumbers);
        add("safe: overshooting drops the tumbler", SafeOvershoot);
        add("safe: resting in the gate sets the wheel", SafeDwell);
        add("safe: a wrong pull is an Error and resets", SafeWrongPull);
        add("safe: random combinations are well spread", SafeCombinations);
        add("fabric: corduroy ribs only across the wale", FabricCorduroy);
        add("fabric: velvet only against the nap", FabricVelvet);
        add("fabric: a fast stroke never skips a rib but sends one pulse", FabricFastStroke);
        add("fabric: denim twill, cable knit, leather and silk feel distinct", FabricOthers);
        add("fabric: every swatch renders opaque and textured; velvet keeps a trail", FabricRender);
        add("scan: findings Grow on entry and Align at center, both ways", ScanFindings);
        add("scan: fast scrolling glides but still lands the findings", ScanFastGlide);
        add("scan: after a flick and a pause, the next slow slice is felt", ScanPauseAfterFlick);
        add("scan: the ends Collide once per push", ScanEnds);
        add("scan: haptics off is silent", ScanHapticsOff);
        add("scan: nodules are visible in the synthetic volume", ScanVolumeContent);
        add("scan: window/level Aligns on presets", ScanWindow);
        add("scan: challenge rounds and summaries", ScanChallengeRounds);
        add("market: a seeded range, tested levels, a news breakout", MarketSeriesShape);
        add("chart: scrubbing feels bars, levels and the news", ChartScrub);
        add("chart: fast scrubbing drops bar textures", ChartFastScrub);
        add("ticket: quantity Steps, limit Align and hard-limit Collide", TicketQuantity);
        add("ticket: hold-to-send routes or blocks with a reason", TicketHold);
        add("ticket: typed quantities are checked", TicketTyped);
        add("ticket: limit offset Steps every 5 bps and Aligns at zero", TicketOffset);
        add("layout: the starting floor plan is valid", LayoutInitial);
        add("layout: contact Collides once and slides along", LayoutCollide);
        add("layout: guides Align only when new and only when slow", LayoutGuides);
        add("layout: drops are checked; bad drops spring back", LayoutDrop);
        add("layout: rotation detents, cardinal Align, blocked turns", LayoutRotate);
        add("layout: entering a bay Hovers; reset restores the plan", LayoutBayAndReset);
        add("layout: a click selects without placing", LayoutClick);
        add("layout: nothing may stand in another machine's clearance", LayoutTheirClearance);
        add("layout: a canceled drag goes back without a pulse", LayoutCancel);
    }

    // DJ Scratch

    private static (Rig Rig, TurntableModel Dj) Dj(Record? record = null)
    {
        var rig = new Rig();
        return (rig, new TurntableModel(rig.Bus, new TurntableDeck(record ?? TrackA.Value)));
    }

    private static (Rig Rig, DjMixerModel Mixer, TurntableDeck A, TurntableDeck B) DjMixer()
    {
        var rig = new Rig();
        var (a, b) = (new TurntableDeck(TrackA.Value), new TurntableDeck(TrackB.Value));
        return (rig, new DjMixerModel(rig.Bus, a, b), a, b);
    }

    private static void Scratch(Rig rig, TurntableModel dj, double degrees, double stepDegrees = 2, double ms = 10)
    {
        int steps = (int)Math.Round(Math.Abs(degrees) / stepDegrees);
        for (int i = 0; i < steps; i++)
        {
            rig.Wait(ms);
            dj.MoveBy(Math.Sign(degrees) * stepDegrees, rig.Now);
        }
    }

    /// <summary>
    /// From just before the cue to 3.5 s into each track at the speed it plays (2° every 10 ms is 33⅓ RPM): the hook on the cue, then
    /// the fill that ends bar 1 and the first hits of the beat.
    /// </summary>
    private static void DjRevolution()
    {
        foreach (var (track, expected) in new[] { (TrackA.Value, "Stab,Snare,Snare,Snare,Snare,Kick,Snare"), (TrackB.Value, "Stab,Tom,Tom,Tom,Tom,Kick,Clap") })
        {
            var (rig, dj) = Dj(track);
            dj.Grab(rig.Now);
            Scratch(rig, dj, -20);
            // The first step forward is the turn's one change of direction; after it the hand only goes forward, to 700° (3.5 s).
            Scratch(rig, dj, 2);
            long mark = rig.Bus.Mark;
            var labels = new List<string>();
            for (int i = 0; i < 359; i++)
            {
                double before = dj.LastOnsetMs;
                Scratch(rig, dj, 2);
                if (dj.LastOnsetMs != before && dj.LastOnset is { } onset) labels.Add(onset.Label);
            }
            Assert.Equal(expected, string.Join(",", labels), $"{track.Name}: what passes the stylus, in order");
            Assert.Equal(1, rig.Count(Waveform.Align, mark), $"{track.Name}: an Align on the cue");
            Assert.Equal(6, rig.Count(Waveform.Step, mark), $"{track.Name}: a Step per hit");
            Assert.Equal(0, rig.Count(Waveform.Collide, mark), $"{track.Name}: no reversals going one way");
            var grain = rig.Sent(mark, Waveform.Hover);
            Assert.True(grain.Count >= 120, $"{track.Name}: groove grain ({grain.Count} Hovers over 718°)");
            double loud = grain.Max(e => e.Requested), quiet = grain.Min(e => e.Requested);
            Assert.True(loud > quiet * 1.3, $"{track.Name}: grain follows loudness ({quiet:0.00} to {loud:0.00})");
        }
    }

    private static void DjBabyScratch()
    {
        var (rig, dj) = Dj();
        dj.Grab(rig.Now);
        Scratch(rig, dj, 90);
        long mark = rig.Bus.Mark;
        int before = dj.Reversals;
        for (int i = 0; i < 6; i++)
        {
            Scratch(rig, dj, 20);
            Scratch(rig, dj, -20);
        }
        Assert.Equal(11, dj.Reversals - before, "each change of direction counts");
        Assert.Equal(11, rig.Count(Waveform.Collide, mark), "a Collide per reversal");
        mark = rig.Bus.Mark;
        before = dj.Reversals;
        for (int i = 0; i < 20; i++) Scratch(rig, dj, i % 2 == 0 ? 1 : -1, 1);
        Assert.Equal(0, dj.Reversals - before, "a 1° tremor is not a scratch");
        Assert.Equal(0, rig.Count(Waveform.Collide, mark), "no Collide for a tremor");
        dj.Release(rig.Now);
        Assert.True(!dj.HandDown && !dj.Deck.HandDown, "released");
    }

    private static void DjPitch()
    {
        var (rig, dj) = Dj();
        long mark = rig.Bus.Mark;
        for (int i = 1; i <= 80; i++)
        {
            rig.Wait(5);
            dj.SetPitch(i * 0.001);
        }
        Assert.Equal(8, rig.Count(Waveform.Step, mark), "a Step per percent up to +8%");
        Assert.Near(0.08, dj.Deck.Pitch, 1e-12, "deck pitch");
        mark = rig.Bus.Mark;
        for (int i = 79; i >= 0; i--)
        {
            rig.Wait(5);
            dj.SetPitch(i * 0.001);
        }
        Assert.Equal(7, rig.Count(Waveform.Step, mark), "Steps back down");
        Assert.Equal(1, rig.Count(Waveform.Align, mark), "Align landing on zero");
        rig.Wait(100);
        mark = rig.Bus.Mark;
        dj.SetPitch(0.01);
        rig.Wait(100);
        dj.SetPitch(0.0);
        Assert.Equal("Step,Align", string.Join(",", rig.Sent(mark).Select(e => e.Waveform)), "arrow-key steps");
        dj.SetPitch(0.5);
        Assert.Near(0.08, dj.Deck.Pitch, 1e-12, "clamped to ±8%");
    }

    private static void DjWheel()
    {
        var (rig, dj) = Dj();
        double start = dj.Deck.Angle;
        dj.Wheel(120, rig.Now);
        Assert.True(dj.HandDown, "scrolling grabs the record");
        // The platter follows the hand as the audio thread renders; Advance stands in for it.
        dj.Deck.Advance(0.1);
        rig.Wait(100);
        dj.Tick(rig.Now);
        Assert.True(dj.HandDown, "still held between scroll events");
        dj.Deck.Advance(0.1);
        rig.Wait(100);
        dj.Tick(rig.Now);
        Assert.True(!dj.HandDown && !dj.Deck.HandDown, "let go once scrolling stops");
        dj.Deck.Advance(0.2);
        Assert.Near(start + 24 * Math.PI / 180, dj.Deck.Angle, 1e-6, "the record moved 24° (120 units × 0.2°) and stayed put");
        dj.ReverseWheel = true;
        dj.Wheel(120, rig.Now);
        dj.Deck.Advance(0.2);
        Assert.Near(start, dj.Deck.Angle, 1e-6, "reverse wheel moves back");
    }

    private static void DjCue()
    {
        var (rig, dj) = Dj();
        dj.SetMotor(true);
        dj.SetMotor(true);
        Assert.Equal(1, rig.Count(Waveform.Grow), "motor start Grows once");
        dj.Deck.Advance(5);
        Assert.True(dj.Deck.PositionSeconds > 4, $"playing ({dj.Deck.PositionSeconds:0.00} s in)");
        long mark = rig.Bus.Mark;
        dj.Cue();
        Assert.Near(0, dj.Deck.PositionSeconds, 1e-9, "Cue drops the needle on the hook");
        Assert.Near(TurntableDeck.NominalOmega, dj.Deck.Omega, 0.01 * TurntableDeck.NominalOmega, "without touching the platter's speed");
        Assert.Equal(0, rig.Sent(mark).Count, "and without a pulse: the cue is felt when the record moves over it");

        // A hand on the record: Cue moves the hand with the needle, so the record stays held, on the hook.
        dj.Deck.Advance(2);
        dj.Grab(rig.Now);
        Scratch(rig, dj, 30);
        dj.Deck.Advance(0.2);
        dj.Cue();
        dj.Deck.Advance(0.5);
        double fromCue = Math.Min(dj.Deck.PositionSeconds, dj.Record.Seconds - dj.Deck.PositionSeconds);
        Assert.True(dj.HandDown && dj.Deck.HandDown && fromCue < 1e-3, $"held on the cue ({fromCue * 1000:0.000} ms from it)");
    }

    private static void DjCrossfader()
    {
        var (rig, mixer, a, b) = DjMixer();
        Assert.True(a.Gain == 1 && b.Gain == 1, "both decks play with the crossfader in the middle");
        mixer.SetCrossfader(0.3);
        Assert.Equal(0, rig.Sent().Count, "moving while both are open is quiet");
        rig.Wait(50);
        mixer.SetCrossfader(0.01);
        Assert.True(a.Gain == 1 && b.Gain == 0, "near the left end, deck A alone");
        rig.Wait(50);
        mixer.SetCrossfader(0);
        rig.Wait(50);
        mixer.SetCrossfader(0.3);
        Assert.True(a.Gain == 1 && b.Gain == 1, "B cuts back in");
        rig.Wait(50);
        mixer.SetCrossfader(0.99);
        Assert.True(a.Gain == 0 && b.Gain == 1, "near the right end, deck B alone");
        rig.Wait(50);
        mixer.SetCrossfader(0.02);
        Assert.True(a.Gain == 1 && b.Gain == 0, "a jump end to end swaps them");
        var aligns = rig.Sent(1, Waveform.Align);
        Assert.Equal("6,9,6,9", string.Join(",", aligns.Select(e => (int)Math.Round(e.Requested * 10))),
            "an Align each time a deck cuts in or out (sharper cutting in), and one for a swap");
        Assert.True(rig.Sent().Count == aligns.Count && aligns.All(e => e.Source == "turntable.crossfader"), "only those, from the crossfader");
    }

    private static void DjCut()
    {
        var (rig, mixer, a, b) = DjMixer();
        mixer.SetCut(1, true);
        Assert.True(a.Gain == 1 && b.Gain == 0 && mixer.CutHeld(1) && !mixer.CutHeld(0), "cut B silences B only");
        mixer.SetCut(1, true);
        rig.Wait(50);
        mixer.SetCut(1, false);
        Assert.True(a.Gain == 1 && b.Gain == 1, "letting go brings B back");
        Assert.Equal(1, rig.Count(Waveform.Press), "the cut button presses once, however long it's held");
        Assert.Equal(1, rig.Count(Waveform.Release), "and releases once");
        rig.Wait(50);
        mixer.SetCut(0, true);
        rig.Wait(50);
        mixer.SetCrossfader(0.99);
        rig.Wait(50);
        mixer.SetCrossfader(0.5);
        Assert.Equal(0.0, a.Gain, "a held cut keeps A silent whatever the crossfader does");
        rig.Wait(50);
        mixer.SetCut(0, false);
        Assert.Equal(1.0, a.Gain, "until it's let go");

        // In the audio: a cut deck fades out within milliseconds and stays silent.
        a.MotorOn = true;
        var playing = new float[3 * 48000];
        a.RenderAdd(playing, 48000);
        mixer.SetCut(0, true);
        var cut = new float[4800];
        a.RenderAdd(cut, 48000);
        double before = Rms(playing.AsSpan(2 * 48000)), after = Rms(cut.AsSpan(480));
        Assert.True(before > 0.05 && after < 0.002, $"playing at {before:0.000} RMS, {after:0.0000} RMS from 10 ms after the cut");
    }

    private static void TracksShape()
    {
        Record a = TrackA.Value, b = TrackB.Value;
        Assert.True(a.Name != b.Name && a.Style != b.Style, "two different tracks");
        foreach (var track in new[] { a, b })
        {
            Assert.Equal(Tracks.Samples, track.Samples.Length, $"{track.Name}: samples");
            Assert.Near(Tracks.Revolutions * 60 / TurntableDeck.Rpm, track.Seconds, 1e-4, $"{track.Name}: {Tracks.Revolutions} turns at 33⅓ RPM, so the cue stays under the sticker");
            var cues = track.Onsets.Where(o => o.Cue).ToList();
            Assert.True(cues.Count == 1 && cues[0].Seconds == 0 && track.Onsets[0].Cue, $"{track.Name}: one cue, the hook at the start");
            Assert.True(!track.Onsets.Any(o => o.Seconds > 0 && o.Seconds < 1.9), $"{track.Name}: the hook plays alone, so a baby scratch on it feels only the cue");
            for (int i = 1; i < track.Onsets.Count; i++)
                Assert.True(track.Onsets[i].Seconds - track.Onsets[i - 1].Seconds >= Tracks.MergeSeconds, $"{track.Name}: onsets in order, and far enough apart to feel");
        }
        Assert.Equal("Kick,Snare,Stab", string.Join(",", a.Onsets.Select(o => o.Label).Distinct().Order(StringComparer.Ordinal)), "Brass Tacks: what you feel");
        Assert.Equal("Clap,Kick,Stab,Tom", string.Join(",", b.Onsets.Select(o => o.Label).Distinct().Order(StringComparer.Ordinal)), "Neon Hit: what you feel");
    }

    private static void TracksLevels()
    {
        foreach (var track in new[] { TrackA.Value, TrackB.Value })
        {
            var s = track.Samples;
            int rate = track.Rate;
            double body = Tracks.Rms(s, Tracks.BodyStart, (int)(11 * Tracks.BarSeconds * rate));
            Assert.Near(Tracks.BodyRms, body, 0.005, $"{track.Name}: the beat's loudness, matched across the decks");
            double hook = Tracks.Rms(s, 0, (int)(0.4 * rate));
            Assert.True(hook > Tracks.BodyRms, $"{track.Name}: the hook stands out ({hook:0.000} RMS)");
            Assert.InRange(0.3, 0.95, s.Max(Math.Abs), $"{track.Name}: peak, with headroom");
            double tail = Tracks.Rms(s, s.Length - (int)(0.3 * rate), s.Length);
            Assert.True(tail < 0.01, $"{track.Name}: the last beat fades to silence ({tail:0.0000} RMS)");
            Assert.True(Math.Abs(s[^1] - s[0]) < 0.05, $"{track.Name}: looping back to the hook doesn't click ({s[^1]:0.000} to {s[0]:0.000})");
        }
    }

    private static void TracksMerge()
    {
        var merged = Tracks.Merge(
        [
            new Onset(0.5, 0.85, "Kick", false),
            new Onset(0, 0.8, "Stab", true),
            new Onset(0.51, 0.9, "Stab", false),
            new Onset(0.02, 0.9, "Snare", false),
            new Onset(1, 0.6, "Clap", false),
        ]);
        Assert.Equal("0 Snare cue, 0.5 Stab, 1 Clap", string.Join(", ", merged.Select(o => FormattableString.Invariant($"{o.Seconds} {o.Label}{(o.Cue ? " cue" : "")}"))),
            "sorted; hits under 30 ms apart are one, named after the strongest; a cue stays a cue");
    }

    private static double Rms(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (float s in samples) sum += s * s;
        return Math.Sqrt(sum / Math.Max(1, samples.Length));
    }

    private static void DeckRender()
    {
        var deck = new TurntableDeck(TrackA.Value) { MotorOn = true };
        var spin = new float[48000];
        deck.RenderAdd(spin, 48000);
        Assert.Near(TurntableDeck.NominalOmega, deck.Omega, 0.03 * TurntableDeck.NominalOmega, "up to 33⅓ RPM in a second");
        Assert.True(Rms(spin) > 0.02, $"a spinning record plays ({Rms(spin):0.000})");
        Assert.Equal(48000L, deck.RenderedSamples, "samples rendered");
        deck.Grab(deck.Angle);
        var held = new float[48000];
        deck.RenderAdd(held, 48000);
        Assert.True(Rms(held.AsSpan(43200)) < 0.003, $"a held record falls silent ({Rms(held.AsSpan(43200)):0.0000})");
        deck.Release();
        deck.MotorOn = false;
        deck.Advance(3);
        Assert.Near(0, deck.Omega, 0.05, "brakes to a stop with the motor off");

        // Pull a record back through the hook (the stab on the cue lasts 0.45 s): 1 rad of platter is 0.29 s of groove.
        var scratch = new TurntableDeck(TrackA.Value);
        scratch.Grab(0);
        scratch.MoveHand(1.2);
        scratch.Advance(0.1);
        scratch.MoveHand(0.2);
        var back = new float[2400];
        scratch.RenderAdd(back, 48000);
        Assert.True(scratch.Omega < 0, "pulling back turns the platter backward");
        Assert.True(Rms(back) > 0.02, $"and the stab plays backward ({Rms(back):0.000})");
        Assert.InRange(0, 0.12, scratch.PositionSeconds, "the stylus went back toward the cue");
    }

    private static void MixerRange()
    {
        var (a, b) = (new TurntableDeck(TrackA.Value) { MotorOn = true }, new TurntableDeck(TrackB.Value) { MotorOn = true });
        var mixer = new Mixer { Decks = [a, b], Volume = 1f };
        for (int i = 0; i < 30; i++) mixer.Play(Synth.Kick(), 1f);
        var buffer = new float[9600];
        mixer.Render(buffer, 48000);
        Assert.True(buffer.All(s => s is >= -1f and <= 1f && float.IsFinite(s)), "limited to ±1");
        Assert.True(Rms(buffer) > 0.05, "and audible");
        Assert.True(a.RenderedSamples == 9600 && b.RenderedSamples == 9600, "both decks play in the mix");
        mixer.Muted = true;
        Array.Clear(buffer);
        mixer.Render(buffer, 48000);
        Assert.True(buffer.All(s => s == 0), "muted is silent");
    }

    // Safe Cracker

    private static void TurnTo(Rig rig, SafeModel safe, double target, double step = 0.25, double ms = 20)
    {
        while (Math.Abs(target - safe.Dial) > 1e-9)
        {
            rig.Wait(ms);
            safe.Turn(Math.Sign(target - safe.Dial) * Math.Min(step, Math.Abs(target - safe.Dial)), rig.Now);
        }
    }

    private static void SafeOpens()
    {
        var rig = new Rig();
        var safe = new SafeModel(rig.Bus, [30, 70, 15]);
        var events = new List<SafeEvent>();
        safe.Happened += (e, _) => { if (e != SafeEvent.Detent) events.Add(e); };
        TurnTo(rig, safe, 30.5);
        Assert.True(safe.Armed, "first tumbler in its gate");
        TurnTo(rig, safe, 29);
        Assert.Equal(1, safe.WheelsSet, "reversing sets wheel 1");
        TurnTo(rig, safe, -30.5);
        Assert.True(safe.Armed, "second tumbler (70, turning left)");
        Assert.Equal(70, safe.Number == 69 || safe.Number == 70 ? 70 : safe.Number, "dial reads 70");
        TurnTo(rig, safe, -29);
        Assert.Equal(2, safe.WheelsSet, "reversing sets wheel 2");
        TurnTo(rig, safe, 15.5);
        Assert.True(safe.Armed, "third tumbler");
        rig.Wait(300);
        Assert.True(safe.Pull(rig.Now), "the door opens");
        Assert.True(safe.Open && safe.OpenedMs is not null, "open");
        Assert.Equal(3, rig.Count(Waveform.Align), "an Align per tumbler");
        Assert.Equal(2, rig.Count(Waveform.Grow), "a Grow per wheel set");
        Assert.Equal(1, rig.Count(Waveform.Success), "Success");
        Assert.Equal("Tumbler,WheelSet,Tumbler,WheelSet,Tumbler,Opened", string.Join(",", events), "event order");
        Assert.True(rig.Count(Waveform.Step) > 100, "a Step per number on the way");
        var steps = rig.Sent(1, Waveform.Step);
        Assert.True(steps.Any(e => e.Requested > 0.8) && steps.Any(e => e.Requested < 0.4), "firmer every 10");
        long mark = rig.Bus.Mark;
        safe.Turn(5, rig.Now + 20);
        Assert.Equal(0, rig.Since(mark).Count, "an open safe's dial is quiet");
    }

    private static void SafeWrongDirection()
    {
        var rig = new Rig();
        var safe = new SafeModel(rig.Bus, [30, 70, 15]);
        TurnTo(rig, safe, -70.5);
        Assert.True(!safe.Armed, "passing 30 turning left doesn't catch");
        Assert.Equal(0, rig.Count(Waveform.Align), "no Align");
    }

    private static void SafeWholeNumbers()
    {
        // Arrow keys and wheel notches land exactly on numbers: each one clicks, and landing on the number catches its tumbler.
        var rig = new Rig();
        var safe = new SafeModel(rig.Bus, [30, 70, 15]);
        TurnTo(rig, safe, 30, step: 1, ms: 30);
        Assert.True(safe.Armed, "landing on 30 catches the tumbler");
        Assert.Equal((29, 1), (rig.Count(Waveform.Step), rig.Count(Waveform.Align)), "a Step for 1 to 29, then the Align on 30");
        TurnTo(rig, safe, 29, step: 1, ms: 30);
        Assert.Equal(1, safe.WheelsSet, "one number back sets the wheel");
        TurnTo(rig, safe, 32, step: 1, ms: 30);
        Assert.Equal(32, rig.Count(Waveform.Step), "29 Steps up, the Grow in place of 29's Step, then 30 to 32 click going right");
    }

    private static void SafeOvershoot()
    {
        var rig = new Rig();
        var safe = new SafeModel(rig.Bus, [30, 70, 15]);
        TurnTo(rig, safe, 32);
        Assert.True(!safe.Armed, "two numbers past drops the tumbler");
        TurnTo(rig, safe, 31);
        Assert.Equal(0, safe.WheelsSet, "reversing after overshooting doesn't set the wheel");
        Assert.Equal(0, rig.Count(Waveform.Grow), "no Grow");
    }

    private static void SafeDwell()
    {
        var rig = new Rig();
        var safe = new SafeModel(rig.Bus, [30, 70, 15]);
        TurnTo(rig, safe, 30.25);
        rig.Wait(SafeModel.DwellMs / 2);
        safe.Rest(rig.Now);
        Assert.Equal(0, safe.WheelsSet, "not yet");
        rig.Wait(SafeModel.DwellMs);
        safe.Rest(rig.Now);
        Assert.Equal(1, safe.WheelsSet, "resting sets the wheel");
        Assert.Equal(1, rig.Count(Waveform.Grow), "Grow");
        Assert.Equal(-1, safe.RequiredDirection, "next turn is left");
    }

    private static void SafeWrongPull()
    {
        var rig = new Rig();
        var safe = new SafeModel(rig.Bus, [30, 70, 15]);
        TurnTo(rig, safe, 30.25);
        Assert.True(!safe.Pull(rig.Now), "one number isn't the combination");
        Assert.Equal(1, rig.Count(Waveform.Error), "Error");
        Assert.Equal((1, 0, false), (safe.Attempts, safe.WheelsSet, safe.Armed), "attempt counted and wheels reset");
        Assert.True(!safe.Open, "still shut");
    }

    private static void SafeCombinations()
    {
        for (int seed = 0; seed < 300; seed++)
        {
            int[] c = SafeModel.RandomCombination(seed);
            Assert.Equal(3, c.Length, "three numbers");
            Assert.True(c.All(n => n is >= 8 and <= 92), $"seed {seed} in range");
            for (int i = 0; i < 3; i++)
                for (int j = i + 1; j < 3; j++)
                    Assert.True(Math.Abs(HapticMath.CircularDelta(c[i], c[j], 100)) >= 12, $"seed {seed} spread");
        }
        Assert.True(SafeModel.RandomCombination(7).SequenceEqual(SafeModel.RandomCombination(7)), "seeded");
    }

    // Feel the Fabric

    private static int Stroke(Rig rig, FabricModel fabric, double x0, double y0, double x1, double y1, double stepDip = 3, double ms = 8)
    {
        fabric.Lift();
        int before = fabric.Crossings;
        double length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        int steps = Math.Max(1, (int)Math.Ceiling(length / stepDip));
        for (int i = 0; i <= steps; i++)
        {
            rig.Wait(ms);
            double t = i / (double)steps;
            fabric.Move(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, rig.Now);
        }
        return fabric.Crossings - before;
    }

    private static void FabricCorduroy()
    {
        var rig = new Rig();
        var fabric = new FabricModel(rig.Bus) { Fabric = FabricKind.Corduroy };
        Assert.Equal(20, Stroke(rig, fabric, 6, 50, 246, 50), "20 wales across 240 DIP");
        Assert.Equal(20, rig.Count(Waveform.Step), "a Step per wale");
        long mark = rig.Bus.Mark;
        Assert.Equal(0, Stroke(rig, fabric, 30, 10, 30, 300), "along the wale");
        Assert.Equal(0, rig.Since(mark).Count, "silent along the wale");
    }

    private static void FabricVelvet()
    {
        var rig = new Rig();
        var fabric = new FabricModel(rig.Bus) { Fabric = FabricKind.Velvet };
        Assert.Equal(0, Stroke(rig, fabric, 100, 20, 100, 260), "with the nap (down)");
        int against = Stroke(rig, fabric, 100, 260, 100, 20);
        Assert.InRange(55, 105, against, "against the nap (up), a grain every ~3 DIP");
        Assert.True(rig.Count(Waveform.Hover) >= 40, $"Hovers sent ({rig.Count(Waveform.Hover)})");
    }

    private static void FabricFastStroke()
    {
        var rig = new Rig();
        var fabric = new FabricModel(rig.Bus) { Fabric = FabricKind.Corduroy };
        fabric.Move(6, 50, rig.Now);
        rig.Wait(16);
        fabric.Move(246, 50, rig.Now);
        Assert.Equal(20, fabric.Crossings, "every wale crossed in one event");
        Assert.Equal(1, rig.Sent().Count, "but one pulse for the event");
        Assert.True(fabric.Speed > 1000, "fast");
    }

    private static void FabricOthers()
    {
        var rig = new Rig();
        var fabric = new FabricModel(rig.Bus) { Fabric = FabricKind.Denim };
        int across = Stroke(rig, fabric, 20, 100, 320, 100);
        Assert.InRange(36, 40, across, "denim: twill lines across 300 DIP (7 DIP apart at 63°)");
        double angle = FabricModel.TwillDegrees * Math.PI / 180;
        Assert.Equal(0, Stroke(rig, fabric, 100, 100, 100 + 200 * Math.Cos(angle), 100 - 200 * Math.Sin(angle)), "denim: tracing along the twill is quiet");

        fabric.Fabric = FabricKind.CableKnit;
        long mark = rig.Bus.Mark;
        int cable = Stroke(rig, fabric, 0, 40, 480, 40);
        Assert.InRange(19, 22, cable, "cable knit: two edges per cable across 10 columns");
        Assert.True(rig.Count(Waveform.Collide, mark) >= 15, "cable edges Collide");
        mark = rig.Bus.Mark;
        int purl = Stroke(rig, fabric, 46, 0, 46, 270);
        Assert.InRange(29, 31, purl, "cable knit: a purl row every 9 DIP down the channel");
        Assert.True(rig.Sent(mark).All(e => e.Waveform == Waveform.Hover), "purl rows are Hover");

        fabric.Fabric = FabricKind.Leather;
        int leather = Stroke(rig, fabric, 0, 60, 400, 60);
        fabric.Fabric = FabricKind.Silk;
        mark = rig.Bus.Mark;
        int silk = Stroke(rig, fabric, 0, 60, 400, 60);
        Assert.InRange(15, 40, leather, "leather: a crease per pebble");
        Assert.InRange(2, 3, silk, "silk: almost nothing");
        Assert.True(rig.Sent(mark).All(e => e.Requested <= 0.2), "silk is a whisper");
    }

    private static void FabricRender()
    {
        const int w = 160, h = 100;
        foreach (var kind in Enum.GetValues<FabricKind>())
        {
            var bgra = new byte[w * h * 4];
            FabricRenderer.Render(kind, bgra, w, h, 1.5, kind == FabricKind.Velvet ? new VelvetNap(w / 1.5, h / 1.5) : null);
            bool opaque = true;
            double sum = 0, sum2 = 0;
            for (int i = 0; i < w * h; i++)
            {
                opaque &= bgra[i * 4 + 3] == 255;
                double luma = 0.11 * bgra[i * 4] + 0.59 * bgra[i * 4 + 1] + 0.3 * bgra[i * 4 + 2];
                sum += luma;
                sum2 += luma * luma;
            }
            double mean = sum / (w * h), sd = Math.Sqrt(Math.Max(0, sum2 / (w * h) - mean * mean));
            Assert.True(opaque, $"{kind} opaque");
            Assert.True(sd > 2, $"{kind} textured (luma sd {sd:0.0})");
        }
        var nap = new VelvetNap(200, 120);
        var plain = new byte[200 * 120 * 4];
        FabricRenderer.Render(FabricKind.Velvet, plain, 200, 120, 1, nap);
        var dirty = nap.Brush(100, 100, 100, 20);
        Assert.True(dirty is { Width: > 0, Height: > 0 }, "brushing returns the dirty area");
        Assert.True(nap.At(100, 60) < -0.2, "brushed up against the nap");
        var brushed = (byte[])plain.Clone();
        FabricRenderer.Render(FabricKind.Velvet, brushed, 200, 120, 1, nap);
        int changed = 0;
        for (int i = 0; i < plain.Length; i++)
            if (plain[i] != brushed[i]) changed++;
        Assert.True(changed > 500, "the brushed trail shows");
        Assert.True(nap.Brush(10, 10, 60, 11) is null, "a sideways stroke leaves no trail");
    }

    // Feel the Finding

    private static readonly Lazy<ScanVolume> Volume = new(() => new ScanVolume());

    private static void ScrollSlices(Rig rig, ScanNavigator nav, int to, double msPerSlice)
    {
        int dir = Math.Sign(to - nav.Slice);
        while (nav.Slice != to)
        {
            rig.Wait(msPerSlice);
            nav.ScrollBy(dir, rig.Now);
        }
    }

    private static void ScanFindings()
    {
        var rig = new Rig();
        var nav = new ScanNavigator(rig.Bus, Volume.Value, 30);
        var f = Volume.Value.Findings[0];
        ScrollSlices(rig, nav, 45, 100);
        Assert.Equal("Step,Step,Step,Step,Step,Grow,Step,Align,Step,Step,Step,Step,Step,Step,Step",
            string.Join(",", rig.Sent().Select(e => e.Waveform)), "going up: Grow entering the flag, Align at its center");
        Assert.Equal((36, 38, 40), (f.FirstSlice, f.CenterSlice, f.LastSlice), "finding 1 slab");
        long mark = rig.Bus.Mark;
        ScrollSlices(rig, nav, 30, 100);
        var down = rig.Sent(mark).Select(e => e.Waveform).ToList();
        Assert.Equal(Waveform.Grow, down[45 - 40 - 1], "going down: Grow entering at slice 40");
        Assert.Equal(Waveform.Align, down[45 - 38 - 1], "Align at 38");
        Assert.True(rig.Sent(mark).Where(e => e.Waveform == Waveform.Step).Any(e => e.Requested > 0.4), "Steps inside the flag are firmer");
        Assert.Equal((30, 0), (nav.StepsFelt, nav.StepsGlided), "every slice arrived slowly enough to feel");
        Assert.True(nav.CurrentFinding is null, "slice 30 has no finding");
        nav.JumpTo(38);
        Assert.Equal(1, nav.CurrentFinding?.Id ?? 0, "slice 38 is finding 1");
    }

    private static void ScanFastGlide()
    {
        var rig = new Rig();
        var nav = new ScanNavigator(rig.Bus, Volume.Value, 0);
        ScrollSlices(rig, nav, ScanVolume.SliceCount - 1, 10);
        Assert.True(nav.StepsGlided > 90 && nav.StepsFelt < 15, $"100 slices/s glides (felt {nav.StepsFelt}, glided {nav.StepsGlided})");
        Assert.Equal(3, rig.Count(Waveform.Align), "every finding's center still Aligns");
        Assert.Equal(0, rig.Count(Waveform.Grow), "and only the Align: no Grow blurring into it");
        Assert.Equal(3, rig.Sent().Count(e => e.Waveform != Waveform.Step), "one landmark per finding");
    }

    private static void ScanPauseAfterFlick()
    {
        var rig = new Rig();
        var nav = new ScanNavigator(rig.Bus, Volume.Value, 0);
        ScrollSlices(rig, nav, 25, 10);
        Assert.True(nav.Speed > 50, $"the flick ran at {nav.Speed:0} slices/s");
        rig.Wait(600);
        long mark = rig.Bus.Mark;
        ScrollSlices(rig, nav, 30, 100);
        Assert.Equal(5, rig.Count(Waveform.Step, mark), "every slow slice after the pause is felt, not glided");
    }

    private static void ScanEnds()
    {
        var rig = new Rig();
        var nav = new ScanNavigator(rig.Bus, Volume.Value, 0);
        for (int i = 0; i < 5; i++)
        {
            rig.Wait(30);
            nav.ScrollBy(-1, rig.Now);
        }
        Assert.Equal(1, rig.Count(Waveform.Collide), "pushing past the first slice Collides once");
        Assert.Equal(0, nav.Slice, "stays on the first slice");
        rig.Wait(200);
        nav.ScrollBy(2, rig.Now);
        rig.Wait(200);
        nav.ScrollBy(-5, rig.Now);
        Assert.Equal(2, rig.Count(Waveform.Collide), "a new push Collides again");
        nav.JumpTo(ScanVolume.SliceCount - 1);
        rig.Wait(200);
        nav.ScrollBy(3, rig.Now);
        Assert.Equal(3, rig.Count(Waveform.Collide), "the last slice too");
    }

    private static void ScanHapticsOff()
    {
        var rig = new Rig();
        var nav = new ScanNavigator(rig.Bus, Volume.Value, 20) { Haptics = false };
        int changes = 0;
        nav.SliceChanged += _ => changes++;
        ScrollSlices(rig, nav, 90, 100);
        Assert.Equal(0, rig.Since(1).Count, "no pulses at all");
        Assert.Equal(70, changes, "slices still change");
    }

    private static double PatchMean(short[] slice, double cx, double cy, int half = 2)
    {
        double sum = 0;
        int n = 0;
        for (int y = (int)cy - half; y <= (int)cy + half; y++)
            for (int x = (int)cx - half; x <= (int)cx + half; x++)
            {
                sum += slice[y * ScanVolume.Size + x];
                n++;
            }
        return sum / n;
    }

    private static void ScanVolumeContent()
    {
        var volume = Volume.Value;
        foreach (var f in volume.Findings)
        {
            double inside = PatchMean(volume.Slice(f.CenterSlice), f.X, f.Y, 1);
            double away = Math.Min(PatchMean(volume.Slice(f.CenterSlice - 12), f.X, f.Y, 1), PatchMean(volume.Slice(f.CenterSlice + 12), f.X, f.Y, 1));
            Assert.True(inside - away > 250, $"finding {f.Id} stands out ({inside:0} HU vs {away:0} HU)");
            Assert.True(f.DiameterMm is > 6 and < 15, $"finding {f.Id} is {f.DiameterMm:0.0} mm");
        }
        Assert.True(PatchMean(volume.Slice(60), 84, 126, 3) < -600, "lung is air-dark");
        Assert.True(PatchMean(volume.Slice(62), 128, 200, 2) > 200, "a vertebral body is bone-bright");
        Assert.True(PatchMean(volume.Slice(60), 128, 200, 2) < 150, "an intervertebral disc (every 12th slice) is not");
        var bgra = new byte[12];
        ScanVolume.Window([-1600, -600, 150], bgra, 1500, -600);
        Assert.Equal((0, 127, 255, 255), ((int)bgra[0], (int)bgra[4], (int)bgra[8], (int)bgra[11]), "lung window maps -600 HU to mid-gray");
    }

    private static void ScanWindow()
    {
        var rig = new Rig();
        var window = new WindowLeveler(rig.Bus);
        window.Apply(WindowPreset.All[0]);
        for (int i = 0; i < 50; i++)
        {
            rig.Wait(20);
            window.Adjust(-1150 / 50.0, 640 / 50.0);
        }
        Assert.Equal("Mediastinum", window.Preset?.Name, "landed on mediastinum");
        Assert.Equal(1, rig.Count(Waveform.Align), "one Align arriving at the preset");
        for (int i = 0; i < 5; i++)
        {
            rig.Wait(20);
            window.Adjust(4, 1);
        }
        Assert.Equal(1, rig.Count(Waveform.Align), "moving within the preset doesn't re-fire");
        rig.Wait(20);
        window.Adjust(400, 0);
        rig.Wait(80);
        window.Adjust(-400, 0);
        Assert.Equal(2, rig.Count(Waveform.Align), "leaving and coming back fires again");
    }

    private static void ScanChallengeRounds()
    {
        var challenge = new ScanChallenge(Volume.Value);
        for (int round = 0; round < 6; round++)
        {
            var (target, start) = challenge.Start(round % 2 == 0, round * 10_000);
            Assert.True(Math.Abs(start - target.CenterSlice) >= 25, "starts well away");
            challenge.Mark(target.CenterSlice + (round % 2 == 0 ? 0 : 2), round * 10_000 + 4_000);
        }
        var on = challenge.Summary(true);
        var off = challenge.Summary(false);
        Assert.Equal((3, 0.0, 1.0, 4.0), on, "haptics rounds");
        Assert.Equal((3, 2.0, 0.0, 4.0), off, "eyes-only rounds");
        Assert.Equal("1,2,3,1,2,3", string.Join(",", challenge.Rounds.Select(r => r.FindingId)), "rounds cycle the findings");
        Assert.True(!challenge.Running, "idle between rounds");
    }

    // Trading Desk

    private static readonly Lazy<MarketSeries> Market = new(() => MarketSeries.Generate());

    private static int Episodes(MarketSeries s, Func<Bar, bool> touches)
    {
        int episodes = 0;
        bool previous = false;
        for (int i = 0; i < s.NewsBar; i++)
        {
            bool now = touches(s.Bars[i]);
            if (now && !previous) episodes++;
            previous = now;
        }
        return episodes;
    }

    private static void MarketSeriesShape()
    {
        var s = Market.Value;
        Assert.Equal(180, s.Bars.Count, "a session of minute bars");
        Assert.True(s.Bars.SequenceEqual(MarketSeries.Generate().Bars), "seeded: the same every run");
        Assert.True(s.Bars.All(b => b.High >= Math.Max(b.Open, b.Close) && b.Low <= Math.Min(b.Open, b.Close)), "OHLC consistent");
        var range = s.Bars.Take(s.NewsBar).ToList();
        Assert.True(range.All(b => b.High <= s.Resistance + 0.03 + 1e-9 && b.Low >= s.Support - 0.03 - 1e-9), "the range holds before the news");
        int resistance = Episodes(s, b => b.High >= s.Resistance - MarketSeries.LevelTolerance);
        int support = Episodes(s, b => b.Low <= s.Support + MarketSeries.LevelTolerance);
        Assert.True(resistance >= 2 && support >= 2, $"both levels are tested repeatedly (resistance {resistance}, support {support})");
        var news = s.Bars[s.NewsBar];
        Assert.Near(0.021, news.Close / news.Open - 1, 0.001, "the headline jumps 2.1%");
        long median = s.Bars.Select(b => b.Volume).Order().ElementAt(s.Bars.Count / 2);
        Assert.True(news.Volume > 4 * median, "on heavy volume");
        Assert.True(s.Bars.Skip(s.NewsBar + 1).All(b => b.Low > s.Resistance + 0.5 && !s.TestsLevel(b.Index)), "it never looks back");
        Assert.InRange(s.Bars.Min(b => b.Low), s.Bars.Max(b => b.High), s.Vwap[^1], "VWAP inside the day's range");
    }

    private static void ChartScrub()
    {
        var rig = new Rig();
        var s = Market.Value;
        var chart = new ChartScrubber(rig.Bus, s);
        for (int i = 0; i < s.Bars.Count; i++)
        {
            rig.Wait(70);
            chart.ScrubTo(i, rig.Now);
        }
        int levelBars = Enumerable.Range(1, s.Bars.Count - 1).Count(i => i != s.NewsBar && s.TestsLevel(i));
        Assert.True(levelBars >= 6, $"level tests to feel ({levelBars})");
        Assert.Equal(levelBars, rig.Count(Waveform.Align), "an Align per bar testing a level");
        Assert.Equal(1, rig.Count(Waveform.Grow), "a Grow on the news bar");
        Assert.Equal(s.Bars.Count - 1 - levelBars - 1, rig.Count(Waveform.Hover), "a Hover on every other bar");
        var hovers = rig.Sent(1, Waveform.Hover);
        Assert.True(hovers.Max(e => e.Requested) > hovers.Min(e => e.Requested) + 0.3, "wide bars feel stronger");
        Assert.Near(1000 / 70.0, chart.Speed, 0.5, "the scrub's speed in bars a second");
        chart.Leave();
        Assert.True(!chart.Active && chart.Speed == 0, "left");
    }

    private static void ChartFastScrub()
    {
        var rig = new Rig();
        var s = Market.Value;
        var chart = new ChartScrubber(rig.Bus, s);
        for (int i = 0; i < s.Bars.Count; i++)
        {
            rig.Wait(4);
            chart.ScrubTo(i, rig.Now);
        }
        Assert.True(rig.Count(Waveform.Hover) <= 3, $"250 bars/s: textures drop out ({rig.Count(Waveform.Hover)})");
        Assert.Equal(1, rig.Count(Waveform.Grow), "the news still lands");
        Assert.True(chart.Speed > ChartScrubber.FastBarsPerSecond, $"measured as fast ({chart.Speed:0} bars/s)");
        // One quick move over the bars pinned at resistance (104-112) and onto the news bar: the news wins.
        chart.Leave();
        rig.Wait(300);
        chart.ScrubTo(100, rig.Now);
        rig.Wait(16);
        long mark = rig.Bus.Mark;
        chart.ScrubTo(s.NewsBar + 2, rig.Now);
        Assert.Equal("Grow", string.Join(",", rig.Sent(mark).Select(e => e.Waveform)), "a jump over level tests onto the news lands as the news");
    }

    private static OrderTicket Ticket(Rig rig, int quantity = 5_000) => new(rig.Bus, () => 183.40, quantity);

    private static void TicketQuantity()
    {
        var rig = new Rig();
        var ticket = Ticket(rig);
        for (int q = 5_250; q <= 45_000; q += 250)
        {
            rig.Wait(20);
            ticket.DragQuantity(q, rig.Now);
        }
        Assert.Equal(OrderTicket.HardLimit, ticket.Quantity, "pinned at the hard limit");
        Assert.True(ticket.AtWall, "against the wall");
        Assert.Equal(1, rig.Count(Waveform.Collide), "one Collide for the push");
        Assert.Equal(1, rig.Count(Waveform.Align), "an Align at the 20,000 desk limit");
        var steps = rig.Sent(1, Waveform.Step);
        Assert.Equal(34, steps.Count, "a Step per 1,000 from 6,000 to 40,000 (but 20,000)");
        Assert.Equal(20, steps.Count(e => e.Requested > 0.7), "firmer past the desk limit");
        for (int q = 40_000; q >= 38_000; q -= 500)
        {
            rig.Wait(20);
            ticket.DragQuantity(q, rig.Now);
        }
        Assert.True(!ticket.AtWall, "off the wall");
        rig.Wait(20);
        ticket.DragQuantity(52_000, rig.Now);
        Assert.Equal(2, rig.Count(Waveform.Collide), "a new push Collides again");
        ticket.EndQuantityDrag();
        rig.Wait(300);
        ticket.DragQuantity(50_000, rig.Now);
        Assert.Equal(3, rig.Count(Waveform.Collide), "letting go, then pressing past the limit again, is a new push");
        rig.Wait(20);
        ticket.DragQuantity(12_340, rig.Now);
        Assert.Equal(12_300, ticket.Quantity, "round lots of 100");
    }

    private static void TicketHold()
    {
        var rig = new Rig();
        var ticket = Ticket(rig, 1_000);
        ticket.BeginHold(rig.Now);
        Assert.Equal(1, rig.Count(Waveform.Grow), "the hold arms with a Grow");
        rig.Wait(500);
        Assert.True(ticket.UpdateHold(rig.Now) is null, "not yet");
        Assert.Near(0.625, ticket.HoldProgress(rig.Now) ?? 0, 1e-9, "progress");
        rig.Wait(300);
        var order = ticket.UpdateHold(rig.Now);
        Assert.True(order is { Accepted: true, Quantity: 1_000 }, "routed");
        Assert.Equal(1, rig.Count(Waveform.Success), "Success");
        Assert.True(ticket.HoldProgress(rig.Now) is null, "hold finished");

        Assert.True(ticket.TypeQuantity("30,000", rig.Now), "30,000 is a valid quantity");
        rig.Wait(400);
        ticket.BeginHold(rig.Now);
        rig.Wait(800);
        order = ticket.UpdateHold(rig.Now);
        Assert.True(order is { Accepted: false } && order.Reason.Contains("Notional"), $"fat finger blocked ({order?.Reason})");
        Assert.Equal(1, rig.Count(Waveform.Error), "Error");

        ticket.TypeQuantity("1000", rig.Now);
        ticket.DragOffset(30, rig.Now);
        rig.Wait(400);
        ticket.BeginHold(rig.Now);
        rig.Wait(800);
        order = ticket.UpdateHold(rig.Now);
        Assert.True(order is { Accepted: false } && order.Reason.Contains("Price"), $"price band blocked ({order?.Reason})");

        rig.Wait(400);
        ticket.BeginHold(rig.Now);
        rig.Wait(300);
        ticket.CancelHold();
        rig.Wait(1000);
        Assert.True(ticket.UpdateHold(rig.Now) is null, "letting go early sends nothing");
        Assert.Equal(3, ticket.Orders.Count, "three orders tried");
    }

    private static void TicketTyped()
    {
        var rig = new Rig();
        var ticket = Ticket(rig);
        Assert.True(ticket.TypeQuantity("12,500", rig.Now) && ticket.Quantity == 12_500, "typed with a separator");
        rig.Wait(400);
        Assert.True(!ticket.TypeQuantity("lots", rig.Now) && ticket.Quantity == 12_500, "not a number");
        rig.Wait(400);
        Assert.True(!ticket.TypeQuantity("90000", rig.Now) && ticket.Quantity == OrderTicket.HardLimit, "over the hard limit is clamped");
        Assert.Equal(2, rig.Count(Waveform.Error), "an Error for each");
        Assert.True(ticket.Message?.Contains("hard limit") == true, "and says why");
        rig.Wait(20);
        ticket.DragQuantity(30_000, rig.Now);
        Assert.True(ticket.Message is null, "adjusting the quantity clears the old message");
    }

    private static void TicketOffset()
    {
        var rig = new Rig();
        var ticket = Ticket(rig);
        for (double bps = 0.5; bps <= 20; bps += 0.5)
        {
            rig.Wait(20);
            ticket.DragOffset(bps, rig.Now);
        }
        Assert.Equal(4, rig.Count(Waveform.Step), "Steps at 5, 10, 15 and 20 bps");
        Assert.Near(183.77, ticket.LimitPrice, 1e-9, "a buy 20 bps through");
        long mark = rig.Bus.Mark;
        for (double bps = 19.5; bps >= -10; bps -= 0.5)
        {
            rig.Wait(20);
            ticket.DragOffset(bps, rig.Now);
        }
        Assert.Equal("Step,Step,Step,Align,Step,Step", string.Join(",", rig.Sent(mark).Select(e => e.Waveform)), "Align landing on zero");
        ticket.Side = Side.Sell;
        Assert.Near(183.22, ticket.LimitPrice, 1e-9, "a sell at -10 bps rests 10 bps below last, whichever the side");
    }

    // Precision Layout

    private static void Drag(Rig rig, LayoutModel layout, Vec from, Vec to, double stepM = 0.05, double ms = 16)
    {
        double length = (to - from).Length;
        int steps = Math.Max(1, (int)Math.Ceiling(length / stepM));
        for (int i = 1; i <= steps; i++)
        {
            rig.Wait(ms);
            layout.DragTo(from + (to - from) * (i / (double)steps), rig.Now);
        }
    }

    private static void LayoutInitial()
    {
        var layout = new LayoutModel(new Rig().Bus);
        foreach (var m in layout.Machines)
            Assert.True(layout.Problem(m) is null, $"{m.Name}: {layout.Problem(m)}");
        Assert.Equal(4, layout.Machines.Count(m => m.Movable), "four machines to place");
        Assert.Equal(8, layout.Columns.Count, "eight columns");
    }

    private static void LayoutCollide()
    {
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        var cnc = layout.Get("cnc");
        Assert.True(layout.BeginDrag("cnc", cnc.Center, rig.Now), "picked up");
        Assert.Equal(1, rig.Count(Waveform.Grow), "Grow on pickup");
        Drag(rig, layout, new(5, 4.5), new(9.5, 4.5));
        Assert.Near(8.5, cnc.Center.X, 0.01, "stopped flush against the robot cell");
        Assert.True(layout.InContact, "in contact");
        var collides = rig.Sent(1, Waveform.Collide);
        Assert.Equal(1, collides.Count(e => e.Requested >= 1), "one hard Collide for the contact");
        Assert.Equal(1, collides.Count(e => e.Requested < 0.5), "one soft Collide as the clearance ran into it");
        Drag(rig, layout, new(9.5, 4.5), new(10, 5.5));
        Assert.Near(8.5, cnc.Center.X, 0.01, "x held at contact");
        Assert.True(cnc.Center.Y > 5.2, $"slid along it in y ({cnc.Center.Y:0.00})");
        Assert.Equal(1, rig.Sent(1, Waveform.Collide).Count(e => e.Requested >= 1), "sliding along doesn't re-fire");
        Drag(rig, layout, new(10, 5.5), new(7, 5.5));
        Assert.True(!layout.InContact, "backed off");
        Drag(rig, layout, new(7, 5.5), new(9.5, 5.5));
        Assert.Equal(2, rig.Sent(1, Waveform.Collide).Count(e => e.Requested >= 1), "a new contact Collides again");
    }

    private static void LayoutGuides()
    {
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        layout.BeginDrag("cnc", new(5, 4.5), rig.Now);
        rig.Wait(16);
        layout.DragTo(new(5, 4.45), rig.Now);
        int first = rig.Count(Waveform.Align);
        Assert.True(layout.ActiveGuides.Count > 0, "a guide engaged near the start");
        Drag(rig, layout, new(5, 4.45), new(4.5, 4.45), 0.02);
        Assert.Equal(first, rig.Count(Waveform.Align), "moving along the same guide doesn't re-fire");
        layout.Drop(rig.Now);

        var fast = new Rig();
        var plan = new LayoutModel(fast.Bus);
        plan.BeginDrag("inspection", new(35.5, 18.5), fast.Now);
        Drag(fast, plan, new(35.5, 18.5), new(35.5, 15), 1.0);
        Assert.True(plan.ActiveGuides.Count >= 0, "dragged");
        Assert.Equal(0, fast.Count(Waveform.Align), "a fast sweep snaps without buzzing at every guide");

        var slow = new Rig();
        plan = new LayoutModel(slow.Bus);
        plan.BeginDrag("inspection", new(35.5, 18.5), slow.Now);
        Drag(slow, plan, new(35.5, 18.5), new(35.5, 15), 0.03);
        Assert.True(slow.Count(Waveform.Align) >= 2, $"a slow pass feels each new guide ({slow.Count(Waveform.Align)})");
    }

    private static void LayoutDrop()
    {
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        var cnc = layout.Get("cnc");
        layout.BeginDrag("cnc", new(5, 4.5), rig.Now);
        Drag(rig, layout, new(5, 4.5), new(5, 12));
        rig.Wait(16);
        Assert.Equal(DropOutcome.Reverted, layout.Drop(rig.Now), "can't leave it in the aisle");
        Assert.True(layout.Message?.Contains("aisle") == true, $"says why ({layout.Message})");
        Assert.Near(4.5, cnc.Center.Y, 1e-9, "sprang back");
        Assert.Equal(1, rig.Count(Waveform.Error), "Error");
        rig.Wait(400);
        layout.BeginDrag("cnc", new(5, 4.5), rig.Now);
        Drag(rig, layout, new(5, 4.5), new(5, 7));
        rig.Wait(16);
        Assert.Equal(DropOutcome.Placed, layout.Drop(rig.Now), $"placed ({layout.Message})");
        Assert.True(layout.Message?.Contains("Cell A") == true, "in Cell A");
        Assert.Equal(1, rig.Count(Waveform.Success), "Success");
        Assert.True(layout.Problem(cnc) is null, "valid where it was dropped");
    }

    private static void LayoutRotate()
    {
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        Assert.True(layout.Select("conveyor"), "selected");
        for (int i = 0; i < 6; i++)
        {
            rig.Wait(100);
            layout.Rotate(15, rig.Now);
        }
        Assert.Near(90, layout.Get("conveyor").Angle, 1e-9, "turned 90°");
        Assert.Equal("Step,Step,Step,Step,Step,Align", string.Join(",", rig.Sent().Select(e => e.Waveform)), "Steps and an Align at 90°");
        long mark = rig.Bus.Mark;
        for (int i = 0; i < 5; i++)
        {
            rig.Wait(10);
            layout.Rotate(1, rig.Now);
        }
        Assert.Near(90, layout.Get("conveyor").Angle, 1e-9, "a 5° twist stays on the nearest detent");
        for (int i = 0; i < 5; i++)
        {
            rig.Wait(10);
            layout.Rotate(1, rig.Now);
        }
        Assert.Near(105, layout.Get("conveyor").Angle, 1e-9, "past halfway it rounds on to 105°");
        rig.Wait(100);
        layout.Rotate(-10, rig.Now);
        Assert.Near(90, layout.Get("conveyor").Angle, 1e-9, "and back to 90°");
        Assert.Equal("Step,Align", string.Join(",", rig.Sent(mark).Select(e => e.Waveform)), "one pulse per detent arrived at");
        mark = rig.Bus.Mark;
        Assert.True(layout.Select("robot"), "selected the robot");
        rig.Wait(100);
        Assert.True(!layout.Rotate(15, rig.Now), "the turn is refused");
        Assert.Near(0, layout.Get("robot").Angle, 1e-9, "the robot can't turn: its clearance would leave the hall");
        Assert.Equal("Collide", string.Join(",", rig.Sent(mark).Select(e => e.Waveform)), "Collide");
        Assert.True(layout.Message?.Contains("clearance") == true, $"says why ({layout.Message})");
    }

    private static void LayoutBayAndReset()
    {
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        layout.BeginDrag("inspection", new(35.5, 18.5), rig.Now);
        Drag(rig, layout, new(35.5, 18.5), new(35.5, 13.6));
        Assert.True(layout.CurrentBay is null, "left the QA bay");
        int hovers = rig.Count(Waveform.Hover);
        long mark = rig.Bus.Mark;
        Drag(rig, layout, new(35.5, 13.6), new(35.5, 18.5));
        Assert.Equal("QA bay", layout.CurrentBay?.Name, "back in the QA bay");
        Assert.Equal(hovers + 1, rig.Count(Waveform.Hover), "a Hover entering the bay");
        var entry = rig.Sent(mark);
        int hover = entry.FindIndex(e => e.Waveform == Waveform.Hover);
        Assert.True(hover > 0 && entry[hover - 1].Waveform == Waveform.Align, "entering coincided with snapping to the aisle edge");
        Assert.True(entry[hover].TimeMs - entry[hover - 1].TimeMs >= LayoutModel.BayQuietMs, "so the Hover waited for its own moment");
        layout.Drop(rig.Now);
        layout.BeginDrag("cnc", new(5, 4.5), rig.Now);
        Drag(rig, layout, new(5, 4.5), new(5, 7));
        layout.Drop(rig.Now);
        layout.Reset();
        Assert.Near(4.5, layout.Get("cnc").Center.Y, 1e-9, "reset restores the plan");
        Assert.True(layout.Selected is null && layout.Dragging is null, "and clears the selection");
    }

    private static void LayoutClick()
    {
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        Assert.True(layout.BeginDrag("cnc", new(5, 4.5), rig.Now), "picked up");
        rig.Wait(120);
        Assert.Equal(DropOutcome.Unchanged, layout.Drop(rig.Now), "a click puts it straight back");
        Assert.Equal(0, rig.Count(Waveform.Success) + rig.Count(Waveform.Error), "with no outcome pulse");
        Assert.True(layout.Message is null && layout.Selected?.Id == "cnc", "and leaves it selected, with nothing to report");
        rig.Wait(400);
        layout.BeginDrag("cnc", new(5, 4.5), rig.Now);
        Drag(rig, layout, new(5, 4.5), new(5, 7));
        Drag(rig, layout, new(5, 7), new(5, 4.5));
        Assert.Equal(DropOutcome.Placed, layout.Drop(rig.Now), "moved away and back is still a placement");
        Assert.Equal(1, rig.Count(Waveform.Success), "so it's confirmed");
    }

    private static void LayoutTheirClearance()
    {
        // At x = 7.3 the CNC's own 1 m clearance stops short of the robot cell (9.8 < 10), but the mill itself stands in the
        // robot's 1.5 m clearance (8.8 > 8.5).
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        var cnc = layout.Get("cnc");
        layout.BeginDrag("cnc", new(5, 4.5), rig.Now);
        Drag(rig, layout, new(5, 4.5), new(7.3, 4.5));
        Assert.Near(7.3, cnc.Center.X, 1e-6, "not snapped or stopped");
        var collides = rig.Sent(1, Waveform.Collide);
        Assert.True(collides.Count == 1 && collides[0].Requested < 0.5, $"one soft Collide entering the robot's clearance ({collides.Count})");
        Assert.True(layout.InClearance && !layout.InContact, "in the clearance, not touching");
        rig.Wait(16);
        Assert.Equal(DropOutcome.Reverted, layout.Drop(rig.Now), "can't be left there");
        Assert.True(layout.Message?.Contains("robot cell's 1.5 m service clearance") == true, $"says whose ({layout.Message})");
        Assert.Near(5, cnc.Center.X, 1e-9, "sprang back");
    }

    private static void LayoutCancel()
    {
        var rig = new Rig();
        var layout = new LayoutModel(rig.Bus);
        var cnc = layout.Get("cnc");
        layout.BeginDrag("cnc", new(5, 4.5), rig.Now);
        Drag(rig, layout, new(5, 4.5), new(5, 7));
        int before = rig.Sent().Count;
        Assert.True(layout.Cancel(), "canceled");
        Assert.True(cnc.Center == new Vec(5, 4.5) && cnc.Angle == 0, $"back where it started ({cnc.Center})");
        Assert.True(layout.Dragging is null && layout.Selected?.Id == "cnc" && layout.ActiveGuides.Count == 0, "not dragging, still selected");
        Assert.Equal(before, rig.Sent().Count, "and nothing felt");
        Assert.True(!layout.Cancel(), "nothing left to cancel");
        Assert.Equal(DropOutcome.Unchanged, layout.Drop(rig.Now), "or to drop");
    }
}
