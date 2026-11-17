using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Shapes = Microsoft.UI.Xaml.Shapes;
using static HapticsShowcase.App.Views.Ui;

namespace HapticsShowcase.App.Views.Pages;

/// <summary>
/// The top 25 consumer and top 25 commercial use cases, ranked by score (2 × Value + Wow + Ready + Reach). Each row expands to the
/// moment, what you'd feel, why it matters and the four scores; the top three of each segment open their prototype.
/// </summary>
internal sealed class UseCasesPage(Services services) : ShowcasePage(services)
{
    private sealed record Entry(UseCase UseCase, Expander Expander, TextBlock Rank, TextBlock Total);

    private readonly Dictionary<Segment, List<Entry>> _rows = [];
    private readonly Dictionary<Segment, StackPanel> _lists = [];
    private readonly Dictionary<Segment, SelectorBarItem> _segmentItems = [];
    private readonly Dictionary<string, Button> _open = [];
    private readonly Border _listHost = new();
    private readonly TextBlock _segmentSummary = Id(Body(""), "usecases-summary");
    private SelectorBar? _bar;
    private ScrollViewer? _scroller;
    private Segment _segment = Segment.Consumer;

    internal override string Tag => "usecases";

    protected override FrameworkElement Build()
    {
        int consumer = UseCases.Ranked(Segment.Consumer).Count, commercial = UseCases.Ranked(Segment.Commercial).Count;
        var header = Stack(6,
            Eyebrow("Use cases"),
            H1($"The top {consumer} consumer and top {commercial} commercial"),
            Set(Body(
                $"{UseCases.All.Count} places a haptic touchpad or pen could earn its keep, each scored 1 to 5 on four axes. " +
                $"Score = 2 × Value + Wow + Ready + Reach, out of {UseCase.MaxTotal}: Value counts twice because a haptic that doesn't " +
                "change the outcome is a gimmick, however good it feels. Ties go to higher Value, then higher Reach. The top three in " +
                "each segment are built as working prototypes: open a row to see why it scored where it did."),
                t => { t.MaxWidth = 900; t.HorizontalAlignment = HorizontalAlignment.Left; }));

        var rubric = new AdaptiveGrid(220, 4).With(UseCases.Rubric.Select(r =>
            (FrameworkElement)CardBorder(Stack(6, H3(r.Axis), Small(r.Question)), 16)).ToArray());

        var bar = _bar = Id(new SelectorBar(), "usecases-segment");
        foreach (var segment in Enum.GetValues<Segment>())
        {
            var item = _segmentItems[segment] = Named(new SelectorBarItem { Text = $"{segment} · {UseCases.Ranked(segment).Count}" },
                "usecases-" + segment.ToString().ToLowerInvariant(), $"{segment} use cases");
            bar.Items.Add(item);
        }
        bar.SelectedItem = _segmentItems[_segment];
        bar.SelectionChanged += (sender, _) =>
        {
            var selected = _segmentItems.FirstOrDefault(p => ReferenceEquals(p.Value, sender.SelectedItem));
            if (selected.Value is not null && selected.Key != _segment) ShowSegment(selected.Key);
        };

        ShowSegment(_segment);
        var scroller = _scroller = Page(Stack(24, header, rubric, Stack(12, bar, _segmentSummary, _listHost)));
        return scroller;
    }

    private void ShowSegment(Segment segment)
    {
        _segment = segment;
        if (!_lists.TryGetValue(segment, out var list)) _lists[segment] = list = BuildList(segment);
        _listHost.Child = list;
        var ranked = UseCases.Ranked(segment);
        int built = ranked.Count(u => UseCases.PrototypeFor(u) is not null);
        _segmentSummary.Text = $"{ranked.Count} {segment.ToString().ToLowerInvariant()} use cases, best first. Scores run from " +
                               $"{ranked[^1].Total} to {ranked[0].Total} out of {UseCase.MaxTotal}; {built} are built as prototypes.";
        if (_bar is not null && !ReferenceEquals(_bar.SelectedItem, _segmentItems[segment])) _bar.SelectedItem = _segmentItems[segment];
    }

    private StackPanel BuildList(Segment segment)
    {
        var rows = _rows[segment] = [];
        var list = new StackPanel { Spacing = 8 };
        var ranked = UseCases.Ranked(segment);
        for (int i = 0; i < ranked.Count; i++)
        {
            var row = BuildRow(ranked[i], i + 1);
            rows.Add(row);
            list.Children.Add(row.Expander);
        }
        return list;
    }

    private Entry BuildRow(UseCase useCase, int rank)
    {
        var prototype = UseCases.PrototypeFor(useCase);
        var rankText = Set(Text(rank.ToString(CultureInfo.InvariantCulture), 14, prototype is null ? AccentDeep : White, FontWeights.SemiBold),
            t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.NoWrap; });
        var badge = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Background = prototype is null ? AccentTint : Accent,
            Child = rankText,
        };

        var title = Row(10, Set(Text(useCase.Title, 15, Ink, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap));
        if (prototype is not null) title.Children.Add(Pill("Prototype: " + prototype.Title, GreenTint, GreenInk));
        var who = Set(Small(useCase.Who), t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; });

        var (tint, ink) = useCase.Total >= 20 ? (GreenTint, GreenInk) : useCase.Total >= 16 ? (AccentTint, AccentDeep) : (GreyTint, GreyInk);
        var total = Set(Text($"{useCase.Total}", 15, ink, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap);
        var score = new Border
        {
            Background = tint,
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(12, 3, 12, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Row(2, total, Set(Text($"/{UseCase.MaxTotal}", 12, ink), t => { t.VerticalAlignment = VerticalAlignment.Bottom; t.Margin = new Thickness(0, 0, 0, 1); })),
        };

        var header = Columns(14, [0, -1, 0], badge, Set(Stack(2, title, who), s => s.VerticalAlignment = VerticalAlignment.Center), score);
        header.Padding = new Thickness(0, 8, 0, 8);

        var expander = Named(new Expander
        {
            Header = header,
            Content = Details(useCase, prototype),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        }, "usecase-" + useCase.Id, $"{rank}. {useCase.Title}, {useCase.Total} out of {UseCase.MaxTotal}");
        return new Entry(useCase, expander, rankText, total);
    }

    private FrameworkElement Details(UseCase useCase, Prototype? prototype)
    {
        var facts = Stack(12,
            Fact("The moment", useCase.Moment),
            Fact("What you feel", useCase.Feel),
            Fact("Why it matters", useCase.Why),
            Fact("Devices", useCase.Devices));
        var bars = Stack(10,
            Text("Scores", 12, Muted, FontWeights.SemiBold),
            ScoreBar("Value (counts twice)", useCase.Value),
            ScoreBar("Wow", useCase.Wow),
            ScoreBar("Ready", useCase.Ready),
            ScoreBar("Reach", useCase.Reach),
            Small($"2 × {useCase.Value} + {useCase.Wow} + {useCase.Ready} + {useCase.Reach} = {useCase.Total} of {UseCase.MaxTotal}"));
        if (prototype is not null)
        {
            var open = Named(Primary("Open " + prototype.Title), "usecases-open-" + prototype.Id, "Open " + prototype.Title);
            open.Click += (_, _) => Services.Navigate(prototype.Id);
            open.Margin = new Thickness(0, 6, 0, 0);
            _open[prototype.Id] = open;
            bars.Children.Add(open);
        }
        var grid = Columns(32, [-1, 260], facts, bars);
        grid.Padding = new Thickness(48, 4, 8, 6);
        return grid;
    }

    private static StackPanel Fact(string label, string text) =>
        Stack(2, Text(label, 12, Muted, FontWeights.SemiBold), Set(Text(text.TrimEnd('.') + ".", 14, Ink), t => t.LineHeight = 21));

    private static FrameworkElement ScoreBar(string label, int score)
    {
        var dots = Row(4, Enumerable.Range(1, 5).Select(i => (UIElement)new Shapes.Rectangle
        {
            Width = 22,
            Height = 6,
            RadiusX = 3,
            RadiusY = 3,
            Fill = i <= score ? Accent : Line,
            VerticalAlignment = VerticalAlignment.Center,
        }).ToArray());
        return Stack(3, Trail(8, Small(label), Set(Text($"{score}/5", 12, Ink, FontWeights.SemiBold), t => t.TextWrapping = TextWrapping.NoWrap)), dots);
    }

    internal override async Task SmokeAsync(Smoke smoke)
    {
        foreach (var segment in Enum.GetValues<Segment>())
        {
            string name = segment.ToString().ToLowerInvariant();
            bool selected = Smoke.Select(_segmentItems[segment]);
            await Smoke.Wait(250);
            var rows = _rows.GetValueOrDefault(segment) ?? [];
            int shown = _listHost.Child is StackPanel list ? list.Children.Count : 0;
            smoke.Check($"{name}.count", selected && _segment == segment && rows.Count == 25 && shown == 25,
                $"{shown} {name} rows shown (25 expected)");

            // Best first: totals never rise, and the rank badges read 1 to 25.
            bool ordered = true, numbered = true;
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0 && int.Parse(rows[i].Total.Text, CultureInfo.InvariantCulture) > int.Parse(rows[i - 1].Total.Text, CultureInfo.InvariantCulture)) ordered = false;
                if (rows[i].Rank.Text != (i + 1).ToString(CultureInfo.InvariantCulture)) numbered = false;
            }
            smoke.Check($"{name}.order", ordered && numbered && rows.Count > 0,
                rows.Count > 0 ? $"scores {rows[0].Total.Text} down to {rows[^1].Total.Text}, ranks 1 to {rows.Count}" : "no rows");

            // The prototypes are exactly the top three of the segment.
            var built = rows.Select((r, i) => (Row: r, Index: i)).Where(x => UseCases.PrototypeFor(x.Row.UseCase) is not null).Select(x => x.Index + 1).ToList();
            smoke.Check($"{name}.prototypes", built.SequenceEqual([1, 2, 3]),
                $"prototypes at ranks {string.Join(", ", built)}: {string.Join(", ", rows.Take(3).Select(r => r.UseCase.Title))}");
        }

        // Commercial is showing: open its top row and follow its Open button to the prototype and back.
        var commercialRows = _rows[Segment.Commercial];
        bool expanded = Smoke.Expand(commercialRows[0].Expander);
        await Smoke.Wait(400);
        string id = UseCases.PrototypeFor(commercialRows[0].UseCase)?.Id ?? "";
        var open = _open.GetValueOrDefault(id);
        smoke.Check("expand", expanded && commercialRows[0].Expander.IsExpanded && open is { ActualWidth: > 0, ActualHeight: > 0 },
            $"row 1 ({commercialRows[0].UseCase.Title}) expanded, its Open button laid out");
        _bar?.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0, AnimationDesired = false });
        await Smoke.Wait(250);
        await smoke.CaptureAsync("usecases-commercial");
        bool invoked = open is not null && Smoke.Invoke(open);
        await Smoke.Wait(350);
        bool left = !IsShown;
        Services.Navigate(Tag);
        await Smoke.Wait(350);
        smoke.Check("open", invoked && left && IsShown, $"Open {id} from its row, then back to the list");

        // Leave the consumer list showing with its top row open, scrolled to the top, for the page's screenshot.
        Smoke.Select(_segmentItems[Segment.Consumer]);
        await Smoke.Wait(250);
        Smoke.Expand(_rows[Segment.Consumer][0].Expander);
        _scroller?.ChangeView(null, 0, null, true);
        await Smoke.Wait(300);
        smoke.Check("back.consumer", _segment == Segment.Consumer && _rows[Segment.Consumer][0].Expander.IsExpanded, "consumer list showing, row 1 open");
    }
}
