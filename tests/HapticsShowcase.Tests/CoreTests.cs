using HapticsShowcase.Catalog;
using HapticsShowcase.Haptics;

namespace HapticsShowcase.Tests;

/// <summary>The haptics core: the bus's timing rules, the picker, the signal helpers, and the use-case catalog.</summary>
internal static class CoreTests
{
    public static void Register(Action<string, Action> add)
    {
        add("bus: strength keeps a 35% floor", ScaleFloor);
        add("bus: textures and detents give way, events keep their cooldowns", Timing);
        add("bus: muted pulses keep the rhythm without sending", Muted);
        add("bus: a refused or failing device is NotDelivered", Refused);
        add("bus: log keeps the last 2048 and Since(mark) is exact", Log);
        add("picker: one pulse per event, the most important", Picker);
        add("emitter: grains by distance, never standing still, no burst", Emitter);
        add("detents: hysteresis passes, no chatter", DetentHysteresis);
        add("detents: nearest arrives on exact steps both ways", NearestExact);
        add("latch: once per contact, release delay", Latch);
        add("math: periodic crossings and circular deltas", MathHelpers);
        add("waveforms: optional pulses fall back to one every touchpad plays; nothing but the pen uses Click", WaveformFallbacks);
        add("catalog: 25 per segment, scored, ranked, top 3 are the prototypes", Catalog);
        add("catalog: each legend row explains its waveforms and names its sources, once each", Legends);
        add("catalog: the docs generated from code are up to date", CatalogDocs);
    }

    private static void ScaleFloor()
    {
        var rig = new Rig();
        rig.Bus.Strength = 0;
        Assert.Near(0.35, rig.Bus.Scale(1), 1e-9, "zero strength still 35%");
        rig.Bus.Strength = 1;
        Assert.Near(1.0, rig.Bus.Scale(1), 1e-9, "full strength");
        Assert.Near(0.05, rig.Bus.Scale(0), 1e-9, "never below 5%");
        rig.Bus.Strength = 0.75;
        Assert.Near((0.35 + 0.65 * 0.75) * 0.5, rig.Bus.Scale(0.5), 1e-9, "scaled request");
    }

    private static void Timing()
    {
        var rig = new Rig();
        var bus = rig.Bus;
        PulseOutcome At(double t, Waveform w, PulseKind kind)
        {
            rig.Now = t;
            return bus.Pulse(w, 0.5, kind, "test").Outcome;
        }
        Assert.Equal(PulseOutcome.Delivered, At(0, Waveform.Hover, PulseKind.Texture), "first texture");
        Assert.Equal(PulseOutcome.RateLimited, At(10, Waveform.Hover, PulseKind.Texture), "texture 10 ms later");
        Assert.Equal(PulseOutcome.Delivered, At(16, Waveform.Hover, PulseKind.Texture), "texture 16 ms later");
        Assert.Equal(PulseOutcome.RateLimited, At(20, Waveform.Step, PulseKind.Detent), "detent 4 ms after a texture");
        Assert.Equal(PulseOutcome.Delivered, At(21, Waveform.Collide, PulseKind.Event), "events ignore the texture gap");
        Assert.Equal(PulseOutcome.Suppressed, At(40, Waveform.Hover, PulseKind.Texture), "textures stay quiet 24 ms after an event");
        Assert.Equal(PulseOutcome.Delivered, At(45, Waveform.Step, PulseKind.Detent), "detent once the event has room");
        Assert.Equal(PulseOutcome.Cooldown, At(60, Waveform.Collide, PulseKind.Event), "Collide inside its 90 ms cooldown");
        Assert.Equal(PulseOutcome.Delivered, At(62, Waveform.Align, PulseKind.Event), "another waveform has its own cooldown");
        Assert.Equal(PulseOutcome.Delivered, At(111, Waveform.Collide, PulseKind.Event), "Collide after its cooldown");
        Assert.Equal(PulseOutcome.Delivered, At(400, Waveform.Success, PulseKind.Event), "Success");
        Assert.Equal(PulseOutcome.Cooldown, At(600, Waveform.Success, PulseKind.Event), "Success inside its 300 ms cooldown");
        Assert.Equal(PulseOutcome.Delivered, At(700, Waveform.Success, PulseKind.Event), "Success after its cooldown");
        Assert.Equal(8, rig.Output.Sent.Count, "sends reaching the device");
        Assert.Equal(8, bus.Stats.Delivered, "stats delivered");
        Assert.Equal(5, bus.Stats.Dropped, "stats dropped");
    }

    private static void Muted()
    {
        var rig = new Rig();
        rig.Bus.Enabled = false;
        Assert.Equal(PulseOutcome.Muted, rig.Bus.Pulse(Waveform.Align, 1, PulseKind.Event, "t").Outcome, "muted event");
        rig.Now = 5;
        Assert.Equal(PulseOutcome.Suppressed, rig.Bus.Pulse(Waveform.Hover, 1, PulseKind.Texture, "t").Outcome, "muted pulses still pace the rest");
        rig.Now = 30;
        Assert.Equal(PulseOutcome.Cooldown, rig.Bus.Pulse(Waveform.Align, 1, PulseKind.Event, "t").Outcome, "muted pulses still start cooldowns");
        Assert.Equal(0, rig.Output.Sent.Count, "nothing reached the device");
    }

    private sealed class ThrowingOutput : IHapticOutput
    {
        public bool Send(Waveform waveform, double intensity) => throw new InvalidOperationException("device lost");

        public void Stop() => throw new InvalidOperationException("device lost");
    }

    private static void Refused()
    {
        var rig = new Rig();
        rig.Output.Accept = false;
        var e = rig.Bus.Pulse(Waveform.Click, 1, PulseKind.Event, "t");
        Assert.Equal(PulseOutcome.NotDelivered, e.Outcome, "refused send");
        Assert.True(e.Sent, "a refused pulse still counts as sent");
        rig.Bus.Output = new ThrowingOutput();
        rig.Now = 100;
        Assert.Equal(PulseOutcome.NotDelivered, rig.Bus.Pulse(Waveform.Align, 1, PulseKind.Event, "t").Outcome, "throwing device");
        rig.Bus.Stop();
        Assert.Equal(2, rig.Bus.Stats.Sent, "stats");
        Assert.Equal(0, rig.Bus.Stats.Delivered, "none delivered");
    }

    private static void Log()
    {
        var rig = new Rig();
        long first = rig.Bus.Mark;
        for (int i = 0; i < 3000; i++)
        {
            rig.Now += 16;
            rig.Bus.Pulse(Waveform.Hover, 0.5, PulseKind.Texture, "t");
        }
        var all = rig.Bus.Since(first);
        Assert.Equal(2048, all.Count, "ring size");
        Assert.Equal(3000L - 2048 + 1, all[0].Sequence, "oldest kept");
        long mark = rig.Bus.Mark;
        rig.Now += 16;
        rig.Bus.Pulse(Waveform.Step, 0.5, PulseKind.Detent, "t");
        var since = rig.Bus.Since(mark);
        Assert.Equal(1, since.Count, "since mark");
        Assert.Equal(Waveform.Step, since[0].Waveform, "since mark waveform");
        Assert.Equal(7, rig.Bus.Recent(100).Count, "recent window (100 ms at 16 ms spacing)");
    }

    private static void Picker()
    {
        var rig = new Rig();
        var pick = new PulsePicker();
        Assert.True(pick.Commit(rig.Bus, "t") is null, "nothing offered, nothing sent");
        pick.Offer(Waveform.Hover, 0.9, PulseKind.Texture);
        pick.Offer(Waveform.Step, 0.3, PulseKind.Detent);
        pick.Offer(Waveform.Collide, 0.4, PulseKind.Event);
        pick.Offer(Waveform.Align, 1.0, PulseKind.Event);
        var e = pick.Commit(rig.Bus, "t");
        Assert.Equal(Waveform.Collide, e?.Waveform, "Collide outranks Align, Step and Hover");
        Assert.True(!pick.HasPulse, "cleared after commit");
        rig.Now = 200;
        pick.Offer(Waveform.Step, 0.3, PulseKind.Detent);
        pick.Offer(Waveform.Step, 0.6, PulseKind.Detent);
        pick.Offer(Waveform.Click, 0.5, PulseKind.Detent);
        e = pick.Commit(rig.Bus, "t");
        Assert.Equal(0.6, e?.Requested ?? 0, "same priority keeps the strongest");
        Assert.Equal(2, rig.Output.Sent.Count, "one send per commit");
    }

    private static void Emitter()
    {
        var emitter = new TextureEmitter(4);
        int grains = 0;
        for (int i = 0; i < 1000; i++)
            if (emitter.Feed(0.4, 0.016)) grains++;
        Assert.InRange(85, 115, grains, "about one grain per 4 units over 400");
        for (int i = 0; i < 100; i++)
            Assert.True(!emitter.Feed(0, 0.016), "standing still is silent");
        Assert.True(emitter.Feed(400, 0.016), "a big flick fires");
        int after = 0;
        for (int i = 0; i < 10; i++)
            if (emitter.Feed(0.01, 0.016)) after++;
        Assert.True(after <= 1, "a flick banks at most one more grain, not a burst");
    }

    private static void DetentHysteresis()
    {
        var detents = new DetentTracker(1, 0, 0.12);
        detents.Reset(0.5);
        Assert.True(!detents.Update(1.05).Any, "not past the detent by the hysteresis");
        var up = detents.Update(1.2);
        Assert.Equal((1, 1, 1L, 1L), (up.Count, up.Direction, up.First, up.Last), "passed 1 going up");
        Assert.True(!detents.Update(0.95).Any && !detents.Update(1.1).Any && !detents.Update(0.9).Any, "resting on a detent doesn't chatter");
        var down = detents.Update(0.8);
        Assert.Equal((1, -1, 1L, 1L), (down.Count, down.Direction, down.First, down.Last), "passed 1 going down");
        var jump = detents.Update(5.5);
        Assert.Equal((5, 1L, 5L), (jump.Count, jump.First, jump.Last), "a jump reports every detent");
        Assert.True(jump.Crossed(3) && !jump.Crossed(6), "Crossed");
    }

    private static void NearestExact()
    {
        var detents = new NearestDetent(1, 0, 0.12);
        detents.Reset(0);
        for (int i = 1; i <= 3; i++)
        {
            var arrived = detents.Update(i);
            Assert.Equal((1, (long)i), (arrived.Count, arrived.Last), $"exact step up to {i}");
        }
        for (int i = 2; i >= -2; i--)
        {
            var arrived = detents.Update(i);
            Assert.Equal((1, -1, (long)i), (arrived.Count, arrived.Direction, arrived.Last), $"exact step down to {i}");
        }
        Assert.True(!detents.Update(-1.55).Any, "within hysteresis of halfway");
        var arrive = detents.Update(-1.3);
        Assert.Equal(-1L, arrive.Last, "arrived at -1 past halfway");
        var many = detents.Update(3.0);
        Assert.Equal((4, 0L, 3L), (many.Count, many.First, many.Last), "jump up arrives at 0..3");
        var back = detents.Update(1.0);
        Assert.Equal((2, 2L, 1L), (back.Count, back.First, back.Last), "jump down arrives at 2 then 1");
        Assert.True(back.Indexes().SequenceEqual([2L, 1L]), "travel order");
        var fine = new NearestDetent(0.01, 0, 0.1);
        fine.Reset(0);
        Assert.Equal(1L, fine.Update(0.01).Last, "fractional exact step");
        Assert.Equal(0L, fine.Update(0.0).Last, "and back to zero");
    }

    private static void Latch()
    {
        var latch = new EdgeLatch();
        Assert.True(latch.Update(true, 0), "fires on contact");
        Assert.True(!latch.Update(true, 10), "quiet while in contact");
        Assert.True(!latch.Update(false, 20), "leaving doesn't fire");
        Assert.True(latch.Update(true, 30), "fires on the next contact");
        var slow = new EdgeLatch(100);
        slow.Update(true, 0);
        slow.Update(false, 10);
        Assert.True(!slow.Update(true, 50), "a brief gap doesn't re-fire");
        slow.Update(false, 60);
        slow.Update(false, 170);
        Assert.True(slow.Update(true, 180), "re-fires after the release delay");
    }

    private static void MathHelpers()
    {
        Assert.True(HapticMath.CrossesPeriodic(0.9, 1.1, 0, 1.0), "crosses 1.0");
        Assert.True(!HapticMath.CrossesPeriodic(0.1, 0.9, 0, 1.0), "between markers");
        Assert.True(HapticMath.CrossesPeriodic(-0.1, 0.1, 0, 1.8), "crosses 0");
        Assert.True(HapticMath.CrossesPeriodic(3.5, 3.7, 0, 1.8), "crosses 3.6 (two periods on)");
        Assert.True(!HapticMath.CrossesPeriodic(0, 0.5, 0, 1.8), "starting on a marker isn't crossing it");
        Assert.Near(20, HapticMath.CircularDelta(350, 10, 360), 1e-9, "wraps forward");
        Assert.Near(-20, HapticMath.CircularDelta(10, 350, 360), 1e-9, "wraps back");
        Assert.Near(Math.PI, HapticMath.WrapAngle(3 * Math.PI), 1e-9, "wrap angle");
        Assert.Equal(70L, HapticMath.Mod(-30L, 100L), "mod of a negative");
    }

    /// <summary>
    /// Windows' implementation guide requires every haptic touchpad and mouse to play the mandatory five, makes the rest optional, and
    /// forbids Click on touchpads. A pulse a device can't play must still be felt, so each optional one names a mandatory fallback.
    /// </summary>
    private static void WaveformFallbacks()
    {
        foreach (var info in Waveforms.All.Where(w => w.Kind is WaveformKind.Pulse or WaveformKind.Outcome))
        {
            if (info.Optional)
                Assert.True(Waveforms.Mandatory.Contains(info.Fallback), $"{info.Name} is optional and falls back to {info.Fallback}, which every device plays");
            else
                Assert.True(Waveforms.Mandatory.Contains(info.Waveform), $"{info.Name} is mandatory");
        }
        Assert.True(!Waveforms.Language.Contains(Waveform.Click), "Click isn't in the prototypes' language");
        foreach (var p in UseCases.Prototypes)
            Assert.True(!p.Feels.Contains(Waveform.Click), $"{p.Id} doesn't use Click: a touchpad never plays it");
        foreach (var u in UseCases.All.Where(u => u.Id != "pen-grain"))
            Assert.True(!u.Feel.Contains("Click"), $"{u.Id} doesn't ask for Click");
    }

    private static readonly string[] WaveformNames = ["Hover", "Collide", "Align", "Step", "Grow", "Click", "Press", "Release", "Success", "Error", "Ink", "Pencil", "Eraser"];

    private static void Catalog()
    {
        Assert.Equal(UseCases.All.Count, UseCases.All.Select(u => u.Id).Distinct().Count(), "unique ids");
        foreach (var u in UseCases.All)
        {
            foreach (var score in new[] { u.Value, u.Wow, u.Ready, u.Reach })
                Assert.InRange(1, 5, score, $"{u.Id} score");
            Assert.True(u.Total <= UseCase.MaxTotal, $"{u.Id} total");
            Assert.True(WaveformNames.Any(u.Feel.Contains), $"{u.Id} names a waveform");
            foreach (var text in new[] { u.Title, u.Who, u.Moment, u.Feel, u.Why, u.Devices })
                Assert.True(!string.IsNullOrWhiteSpace(text) && !text.Contains('|') && !text.EndsWith('.'), $"{u.Id} text is table-safe");
        }
        foreach (var segment in Enum.GetValues<Segment>())
        {
            var ranked = UseCases.Ranked(segment);
            Assert.Equal(25, ranked.Count, $"{segment} count");
            var top = ranked.Take(3).Select(u => u.PrototypeId).ToArray();
            var prototypes = UseCases.Prototypes.Where(p => p.Segment == segment).Select(p => (string?)p.Id).ToArray();
            Assert.Equal(string.Join(",", prototypes), string.Join(",", top), $"{segment} top 3 are the prototypes, in order");
            Assert.True(ranked.Skip(3).All(u => u.PrototypeId is null), $"{segment}: only the top 3 are prototyped");
            for (int i = 1; i < ranked.Count; i++)
                Assert.True(ranked[i - 1].Total >= ranked[i].Total, $"{segment} sorted by score");
            Assert.True(ranked[2].Total > ranked[3].Total, $"{segment}: the top 3 are clear of the 4th");
        }
    }

    private static void Legends()
    {
        foreach (var p in UseCases.Prototypes)
        {
            Assert.True(p.Legend.Count > 0, $"{p.Id} has a legend");
            Assert.Equal(p.Feels.Count, p.Feels.Distinct().Count(), $"{p.Id} explains each waveform once");
            foreach (var row in p.Legend)
            {
                Assert.True(Waveforms.Info(row.Waveform).Kind is WaveformKind.Pulse or WaveformKind.Outcome, $"{p.Id}: {row.Waveform} is a pulse");
                Assert.True(!string.IsNullOrWhiteSpace(row.Meaning) && !row.Meaning.Contains('|') && !row.Meaning.EndsWith('.'), $"{p.Id}: the {row.Waveform} row is table-safe");
                if (row.With != Waveform.None)
                    Assert.True(row.Meaning.Contains(Waveforms.Info(row.With).Name), $"{p.Id}: the {row.Waveform} row says what {row.With} means");
                Assert.True(row.Sources.Count > 0 && row.Sources.Distinct().Count() == row.Sources.Count, $"{p.Id}: the {row.Waveform} row names its sources once each");
                Assert.True(row.Sources.All(s => s.Count(c => c == '.') == 1 && s.All(c => c == '.' || char.IsAsciiLetterLower(c))),
                    $"{p.Id}: the {row.Waveform} row's sources look like bus sources (area.name)");
            }
        }
        var owners = UseCases.Prototypes.SelectMany(p => p.Claims.Select(c => (c.Source, p.Id))).Distinct().GroupBy(o => o.Source);
        foreach (var owner in owners)
            Assert.Equal(1, owner.Count(), $"source {owner.Key} belongs to one prototype");
    }

    /// <summary>
    /// Registered after the scenario tests, which drive every model through a <see cref="Rig"/>: each waveform a model requested from a
    /// prototype's area of sources must be explained by a legend row naming that source. The app's smoke test checks the same on the pages.
    /// </summary>
    internal static void LegendsExplainRequests()
    {
        static string Area(string source) => source.Contains('.') ? source[..source.IndexOf('.')] : "";
        var areas = UseCases.Prototypes.SelectMany(p => p.Claims).Select(c => Area(c.Source)).ToHashSet();
        var requested = Rig.Requested.Where(r => areas.Contains(Area(r.Source))).ToList();
        if (requested.Count == 0) return; // run alone (--filter): no scenario test has run
        var unexplained = requested.Where(r => !UseCases.Prototypes.Any(p => p.Explains(r.Waveform, r.Source)))
            .Select(r => $"{r.Waveform} from {r.Source}").Order().ToList();
        Assert.True(unexplained.Count == 0, $"{requested.Count} waveform-source pairs requested; no legend row explains {string.Join(", ", unexplained)}");
    }

    private static void CatalogDocs()
    {
        string? root = Program.RepoRoot();
        Assert.True(root is not null, "repo root found");
        foreach (var (file, generate) in Program.Docs)
        {
            string path = Path.Combine(root!, "docs", file);
            Assert.True(File.Exists(path), $"docs/{file} exists (run the tests with --write-docs)");
            Assert.True(File.ReadAllText(path).Replace("\r\n", "\n") == generate(), $"docs/{file} matches the code (run the tests with --write-docs)");
        }
    }
}
