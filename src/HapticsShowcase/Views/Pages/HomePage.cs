using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// The front door: what haptics add, this PC's haptic device, the six prototypes (each with its rank in the top 25 and the
/// waveforms it pulses), the haptic language they share, and how a pulse gets from a page to your finger. Every number on it is
/// computed: counts and ranks from the catalog, the device line from Windows, pulse counts from the bus.
/// </summary>
internal sealed class HomePage(Services services) : ShowcasePage(services)
{
    private readonly TextBlock _model = Set(H3(""), t => t.TextWrapping = TextWrapping.NoWrap);
    private readonly Border _status = Id(Pill("", Faint, Muted), "home-status");
    private readonly TextBlock _device = Id(Body(""), "home-device");
    private readonly StackPanel _sent = Stat("0", "pulses sent", "home-sent");
    private readonly StackPanel _accepted = Stat("0", "accepted by the device", "home-felt");
    private readonly StackPanel _held = Stat("0", "held back by timing", "home-held");
    private readonly Dictionary<string, Button> _open = [];

    internal override string Tag => "home";

    protected override FrameworkElement Build()
    {
        _model.Text = SelfTest.DeviceModel();
        int prototypes = UseCases.Prototypes.Count;
        int consumer = UseCases.Prototypes.Count(p => p.Segment == Segment.Consumer);
        int commercial = UseCases.Prototypes.Count(p => p.Segment == Segment.Commercial);
        var first = UseCases.Prototypes[0];

        var start = Named(Primary($"Start with {first.Title}"), "home-start", $"Start with {first.Title}");
        start.Click += (_, _) => Services.Navigate(first.Id);
        var top = Named(Secondary($"See the top {UseCases.Ranked(Segment.Consumer).Count} use cases"), "home-usecases", "See the use cases");
        top.Click += (_, _) => Services.Navigate("usecases");

        var hero = Stack(14,
            Eyebrow("Surface haptics showcase"),
            Set(H1("Feel what you're doing"), t => t.FontSize = 40),
            Set(Text(
                "A haptic touchpad can do more than click. These prototypes put a feel to the moments that matter: the groove under " +
                "the needle, a tumbler catching, the ridges of corduroy, a nodule in a CT stack, a risk limit on an order ticket, a " +
                $"machine's clearance on a factory floor. All {prototypes} work today: the top {consumer} consumer and top {commercial} " +
                $"commercial ideas from {UseCases.All.Count} ranked use cases.", 16, Muted),
                t => { t.LineHeight = 25; t.MaxWidth = 720; t.HorizontalAlignment = HorizontalAlignment.Left; }),
            Set(Row(10, start, top), r => r.Margin = new Thickness(0, 6, 0, 0)),
            Lead(8, Glyph("\uE7F8", 14, Muted), Small(
                "Best on a haptic touchpad: rest a finger on it and glide. Every pulse also shows on the monitor at the bottom of the " +
                "window, next to the switches that turn haptics off or down.")));
        hero.MaxWidth = 760;
        hero.HorizontalAlignment = HorizontalAlignment.Left;

        var device = CardBorder(Stack(12,
            Eyebrow("This PC"),
            Trail(12, _model, _status),
            _device,
            Columns(12, [-1, -1, -1], _sent, _accepted, _held),
            Small("Windows plays each pulse on the haptic device that last gave input: the touchpad, a haptic pen or a haptic mouse. " +
                  "Held back: pulses the timing rules kept apart so each one stays distinct.")), 22);
        device.VerticalAlignment = VerticalAlignment.Top;

        var language = new AdaptiveGrid(220, 4).With(Waveforms.Language.Select(LanguageTile).ToArray());
        var lab = Named(Secondary("Feel each one in the Haptics lab"), "home-lab", "Open the Haptics lab");
        lab.Click += (_, _) => Services.Navigate("lab");

        var content = Stack(36,
            Columns(32, [-1, 400], hero, device),
            Section("Consumer", "Play, shop and make, by feel",
                $"The top {consumer} of {UseCases.Ranked(Segment.Consumer).Count} consumer use cases, built to try. The chips are the waveforms each one pulses.",
                new AdaptiveGrid(300, 3).With(UseCases.Prototypes.Where(p => p.Segment == Segment.Consumer).Select(PrototypeCard).ToArray())),
            Section("Commercial", "Work you can feel",
                $"The top {commercial} of {UseCases.Ranked(Segment.Commercial).Count} commercial use cases: haptics that cut errors and keep eyes on the work.",
                new AdaptiveGrid(300, 3).With(UseCases.Prototypes.Where(p => p.Segment == Segment.Commercial).Select(PrototypeCard).ToArray())),
            Section("Haptic language", $"{Waveforms.Language.Count} pulses, one meaning each",
                "Every prototype speaks the same vocabulary, the waveforms Windows haptics defines, so a pulse means the same thing " +
                "everywhere: Align is always a snap into place, Collide is always a boundary, Success is always done.",
                Stack(16, language, lab)),
            Section("How it works", "From a page to your finger",
                "Three parts, shared by every prototype.",
                new AdaptiveGrid(280, 3).With(
                    HowCard("\uE9E9", "One bus for every pulse",
                        $"Pages ask the bus for a pulse. It applies your Haptics switch and Strength slider, keeps textures at least " +
                        $"{Bus.TextureGapMs:0} ms apart, leaves {Bus.EventQuietMs:0} ms of quiet after an event so it's felt on its own, " +
                        "and gives every event a cooldown so a burst can't blur into a buzz."),
                    HowCard("\uE7F8", "Windows input haptics",
                        "The bus plays each pulse through Windows' InputHapticsManager (Windows 11 24H2 and later), which routes it to " +
                        "the haptic device that last gave input. No drivers, no SDK to install."),
                    HowCard("\uE9D9", "The pulse monitor",
                        "The strip at the bottom draws every pulse as it fires, in its waveform's color: solid when sent, faint when " +
                        "muted, grey when the timing rules held it back. You see the rhythm you feel."))));

        WhileShown(1000, Refresh);
        Refresh();
        return Page(content);
    }

    protected override void OnShown() => Refresh();

    private static StackPanel Section(string eyebrow, string title, string summary, FrameworkElement body) => Stack(14,
        Stack(4, Eyebrow(eyebrow), H2(title), Set(Body(summary), t => { t.MaxWidth = 860; t.HorizontalAlignment = HorizontalAlignment.Left; })),
        body);

    private Border PrototypeCard(Prototype prototype)
    {
        var ranked = UseCases.Ranked(prototype.Segment);
        var useCase = ranked.FirstOrDefault(u => u.PrototypeId == prototype.Id);
        int rank = useCase is null ? 0 : ranked.ToList().IndexOf(useCase) + 1;
        var tile = GlyphTile(PageGlyph(prototype.Id), 18);
        tile.HorizontalAlignment = HorizontalAlignment.Left;
        var rankPill = Id(Pill(useCase is null ? prototype.Segment.ToString() : $"#{rank} of {ranked.Count} · {useCase.Total}/{UseCase.MaxTotal}", AccentTint, AccentDeep),
            "home-rank-" + prototype.Id);

        var open = Named(Primary("Open"), "home-open-" + prototype.Id, "Open " + prototype.Title);
        open.Click += (_, _) => Services.Navigate(prototype.Id);
        _open[prototype.Id] = open;

        var top = Stack(10,
            Trail(12, tile, rankPill),
            H3(prototype.Title),
            Body(prototype.Tagline),
            Wrap(6, prototype.Feels.Select(w => (UIElement)WaveChip(w))));
        if (useCase is not null) top.Children.Add(Lead(8, Glyph("\uE716", 13, Muted), Small(useCase.Who)));
        return CardBorder(Rows(16, [0, -1, 0], top, new Border(), open));
    }

    private Border LanguageTile(Waveform waveform)
    {
        var info = Waveforms.Info(waveform);
        int used = UseCases.Prototypes.Count(p => p.Feels.Contains(waveform));
        return CardBorder(Stack(8,
            WaveChip(waveform),
            Text(info.Feel, 14, Ink, FontWeights.SemiBold),
            Small(info.UseFor),
            Id(Small($"Used by {used} of {UseCases.Prototypes.Count} prototypes", AccentDeep), "home-used-" + info.Name.ToLowerInvariant())), 16);
    }

    private static Border HowCard(string glyph, string title, string text) =>
        CardBorder(Stack(10, Set(GlyphTile(glyph, 16), g => g.HorizontalAlignment = HorizontalAlignment.Left), H3(title), Body(text)));

    private void Refresh()
    {
        var haptics = Services.Haptics;
        _device.Text = haptics.Describe();
        var (text, background, foreground) =
            !haptics.ApiPresent ? ("Needs Windows 11 24H2", AmberTint, AmberInk)
            : !haptics.DevicePresent ? ("No haptic device", GreyTint, GreyInk)
            : !haptics.Available ? ("Haptics off after an error", RedTint, RedInk)
            : !Bus.Enabled ? ("Muted by the Haptics switch", AmberTint, AmberInk)
            : ("Ready to feel", GreenTint, GreenInk);
        SetPill(_status, text, background, foreground);
        StatValue(_sent).Text = Bus.Stats.Sent.ToString("N0");
        StatValue(_accepted).Text = haptics.Accepted.ToString("N0");
        StatValue(_held).Text = Bus.Stats.Dropped.ToString("N0");
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        Refresh();
        int laidOut = _open.Values.Count(b => b.ActualWidth > 0 && b.ActualHeight > 0);
        smoke.Check("cards", _open.Count == UseCases.Prototypes.Count && laidOut == _open.Count,
            $"{laidOut} of {UseCases.Prototypes.Count} prototype cards laid out");

        // Each card's rank pill is the prototype's place in its segment's ranking.
        var wrong = new List<string>();
        foreach (var p in UseCases.Prototypes)
        {
            var ranked = UseCases.Ranked(p.Segment);
            int rank = ranked.ToList().FindIndex(u => u.PrototypeId == p.Id) + 1;
            var pill = Smoke.Find<Border>(Root, "home-rank-" + p.Id);
            if (pill?.Child is not TextBlock t || !t.Text.StartsWith($"#{rank} of {ranked.Count}", StringComparison.Ordinal)) wrong.Add(p.Id);
        }
        smoke.Check("ranks", wrong.Count == 0, wrong.Count == 0 ? "every card shows its rank in the top 25" : "wrong: " + string.Join(", ", wrong));
        smoke.Check("device", _device.Text == Services.Haptics.Describe() && StatValue(_sent).Text == Bus.Stats.Sent.ToString("N0"),
            $"{_model.Text}: {_device.Text} ({StatValue(_sent).Text} sent)");

        bool invoked = Smoke.Invoke(_open["safe"]);
        await Smoke.Wait(300);
        bool left = !IsShown;
        Services.Navigate("home");
        await Smoke.Wait(300);
        smoke.Check("open", invoked && left && IsShown, "Open on the Safe Cracker card opened it; Home came back");
    }
}
