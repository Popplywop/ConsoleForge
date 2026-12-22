using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// <see cref="RegionChangedMsg"/>: the framework tells the model where its keyed widgets
/// ended up, so viewport sizes come from layout instead of hard-coded guesses (WISHLIST 9).
/// </summary>
public class RegionReporterTests
{
    private static IWidget Screen(int headerRows, string? listKey = "results", string? inputKey = "query") =>
        new Container(Axis.Vertical,
        [
            new TextBlock("header") { Height = SizeConstraint.Fixed(headerRows) },
            new TextInput { FocusKey = inputKey, Height = SizeConstraint.Fixed(1) },
            new List(["a", "b", "c"]) { FocusKey = listKey },
        ]);

    private static List<RegionChangedMsg> Report(RegionReporter reporter, IWidget root, int width = 30, int height = 10)
    {
        var posted = new List<IMsg>();
        reporter.Report(root, LayoutEngine.Resolve(root, width, height), posted.Add);
        return [.. posted.OfType<RegionChangedMsg>()];
    }

    [Fact]
    public void FirstFrame_ReportsEveryKeyedFocusable()
    {
        var posted = Report(new RegionReporter(), Screen(headerRows: 2));

        Assert.Equal<RegionChangedMsg>(
            [
                new("query", new Region(0, 2, 30, 1)),
                new("results", new Region(0, 3, 30, 7)),
            ],
            posted);
    }

    [Fact]
    public void UnchangedLayout_ReportsNothing()
    {
        var reporter = new RegionReporter();
        Report(reporter, Screen(2));

        // A new widget tree with the same layout: the common case, every frame.
        Assert.Empty(Report(reporter, Screen(2)));
    }

    [Fact]
    public void LayoutChange_ReportsOnlyWhatMoved()
    {
        var reporter = new RegionReporter();
        Report(reporter, Screen(2));

        // Taller header: the input moves down, the list moves and shrinks.
        var posted = Report(reporter, Screen(4));
        Assert.Equal<RegionChangedMsg>(
            [
                new("query", new Region(0, 4, 30, 1)),
                new("results", new Region(0, 5, 30, 5)),
            ],
            posted);

        // Terminal resize: only height changes reach the list.
        posted = Report(reporter, Screen(4), width: 30, height: 12);
        Assert.Equal(new RegionChangedMsg("results", new Region(0, 5, 30, 7)), Assert.Single(posted));
    }

    [Fact]
    public void UnkeyedFocusables_AreNotReported()
    {
        Assert.Empty(Report(new RegionReporter(), Screen(2, listKey: null, inputKey: null)));
    }

    [Fact]
    public void KeyThatLeaves_IsReportedAgainWhenItReturns()
    {
        var reporter = new RegionReporter();
        Report(reporter, Screen(2));
        Report(reporter, Screen(2, listKey: null));        // the list loses its key

        var posted = Report(reporter, Screen(2));
        Assert.Equal("results", Assert.Single(posted).FocusKey);
    }

    [Fact]
    public void DuplicateKeys_FirstInDeclarationOrderWins()
    {
        var posted = Report(new RegionReporter(), Screen(2, listKey: "same", inputKey: "same"));
        Assert.Equal(new RegionChangedMsg("same", new Region(0, 2, 30, 1)), Assert.Single(posted));
    }

    [Fact]
    public void UnchangedFrame_AllocatesNothing()
    {
        // Tier 1: this runs after every frame, so its steady state must be free.
        IWidget root = new Container(Axis.Vertical, [.. Enumerable.Range(0, 20).Select(i =>
            (IWidget)new Container(Axis.Horizontal,
                [new TextBlock($"label {i}"), new TextInput { FocusKey = $"in{i}" }, new Checkbox { FocusKey = $"cb{i}" }]))]);
        var layout   = LayoutEngine.Resolve(root, 120, 40);
        var reporter = new RegionReporter();
        int posted   = 0, orders = 0;
        Action<IMsg> post = m => { if (m is FocusOrderMsg) orders++; else posted++; };

        for (int i = 0; i < 100; i++) reporter.Report(root, layout, post);   // warm up
        Assert.Equal(40, posted);                                           // first frame only
        Assert.Equal(1, orders);

        // Best of a few windows. A steady-state allocation is at least one 24-byte object per
        // frame, 24 KB a window, and fails every window; a one-off on this thread during a
        // busy full-suite run (the runtime still warming up) spoils only the window it lands
        // in. Against a single window that one-off failed this test about once in a hundred
        // runs, though Report itself allocated nothing.
        const int frames = 1000, windows = 3;
        double perFrame = double.MaxValue;
        for (int w = 0; w < windows && perFrame >= 1; w++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < frames; i++) reporter.Report(root, layout, post);
            perFrame = Math.Min(perFrame, (GC.GetAllocatedBytesForCurrentThread() - before) / (double)frames);
        }

        Assert.True(perFrame < 1, $"{perFrame:F1} bytes per unchanged frame, best of {windows} windows");
        Assert.Equal(40, posted);
        Assert.Equal(1, orders);
    }

    // ── Focus order ───────────────────────────────────────────────────────────

    private static List<FocusOrderMsg> Orders(RegionReporter reporter, IWidget root)
    {
        var posted = new List<IMsg>();
        reporter.Report(root, LayoutEngine.Resolve(root, 30, 10), posted.Add);
        return [.. posted.OfType<FocusOrderMsg>()];
    }

    [Fact]
    public void FirstFrame_ReportsTheKeysInTreeOrder()
    {
        var posted = Orders(new RegionReporter(), Screen(2));

        Assert.Equal([new FocusOrderMsg(["query", "results"])], posted);
    }

    [Fact]
    public void SameKeys_ReportNoOrder_EvenWhenTheyMove()
    {
        var reporter = new RegionReporter();
        Orders(reporter, Screen(2));

        Assert.Empty(Orders(reporter, Screen(4)));
    }

    [Fact]
    public void AKeyLeaving_ReportsTheNewOrder_AndComingBackReportsAgain()
    {
        var reporter = new RegionReporter();
        Orders(reporter, Screen(2));

        Assert.Equal([new FocusOrderMsg(["results"])], Orders(reporter, Screen(2, inputKey: null)));
        Assert.Equal([new FocusOrderMsg(["query", "results"])], Orders(reporter, Screen(2)));
    }

    [Fact]
    public void AllKeysLeaving_ReportsAnEmptyOrder()
    {
        var reporter = new RegionReporter();
        Orders(reporter, Screen(2));

        Assert.Equal([new FocusOrderMsg([])], Orders(reporter, Screen(2, listKey: null, inputKey: null)));
    }

    [Fact]
    public void AViewWithNoKeys_NeverReportsAnOrder()
    {
        var reporter = new RegionReporter();

        Assert.Empty(Orders(reporter, new TextBlock("plain")));
        Assert.Empty(Orders(reporter, new TextBlock("plain")));
    }

    [Fact]
    public void ADuplicateKey_IsInTheOrderOnce()
    {
        IWidget root = new Container(Axis.Vertical,
            [new TextInput { FocusKey = "a" }, new TextInput { FocusKey = "b" }, new TextInput { FocusKey = "a" }]);

        Assert.Equal([new FocusOrderMsg(["a", "b"])], Orders(new RegionReporter(), root));
    }

    // ── Through App ───────────────────────────────────────────────────────────

    private sealed record ListModel(ListState List, TaskCompletionSource<int> Viewport) : IModel
    {
        public ICmd? Init() => null;

        public Step Update(IMsg msg)
        {
            switch (msg)
            {
                case RegionChangedMsg { FocusKey: "results" } r:
                    Viewport.TrySetResult(r.Region.Height);
                    return (this with { List = List.WithViewport(r.Region.Height) }, null);
                case KeyMsg { Key: ConsoleKey.Q }:
                    return (this, Cmd.Quit());
                default:
                    return (this, null);
            }
        }

        public IWidget View() => new Container(Axis.Vertical,
        [
            new TextBlock("header") { Height = SizeConstraint.Fixed(3) },
            new List([.. Enumerable.Range(0, 50).Select(i => $"item {i}")]) { FocusKey = "results" },
        ]);
    }

    [Fact]
    public async Task App_DeliversTheRegionToTheModel()
    {
        var viewport = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminal = new VirtualTerminal(30, 12);
        var run = App.Run(new ListModel(new ListState(50), viewport), terminal, Theme.Dark);

        // 12 rows minus the 3-row header — derived from layout, not hard-coded.
        Assert.Equal(9, await viewport.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
    }

    private sealed record FormModel(FocusState Focus, TaskCompletionSource Ordered, TaskCompletionSource<string> Reached) : IModel
    {
        public Step Update(IMsg msg)
        {
            if (Focus.Handles(msg))
            {
                var next = Focus.Handle(msg);
                if (msg is FocusOrderMsg) Ordered.TrySetResult();
                if (next.IsFocused("c")) Reached.TrySetResult(string.Join(",", next.Order));
                return (this with { Focus = next }, null);
            }
            return msg is KeyMsg { Key: ConsoleKey.Q } ? (this, Cmd.Quit()) : (this, null);
        }

        public IWidget View() => new Container(Axis.Vertical,
        [
            Focus.Bind(new TextInput(), "a"),
            Focus.Bind(new TextInput(), "b"),
            Focus.Bind(new TextInput(), "c"),
        ]);
    }

    [Fact]
    public async Task App_TabsThroughTheOrderTheViewDraws()
    {
        var ordered  = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reached  = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminal = new VirtualTerminal(30, 12);
        var run = App.Run(new FormModel(new FocusState(), ordered, reached), terminal, Theme.Dark);
        await ordered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Shift+Tab from the first key wraps to the last, which the model learned from the
        // view: nothing in it names "c" as last.
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Tab, '\t', Shift: true));
        Assert.Equal("a,b,c", await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;
    }

    // ── Table: opt-in, like List ──────────────────────────────────────────────

    private static IWidget WithTable(string? key) =>
        new Container(Axis.Vertical,
        [
            new TextBlock("title") { Height = SizeConstraint.Fixed(2) },
            new Table([new TableColumn("A", 6)], [["x"], ["y"]]) { FocusKey = key },
        ]);

    [Fact]
    public void KeyedTable_ReportsItsRegion_HeaderRowIncluded()
    {
        var posted = Report(new RegionReporter(), WithTable("grid"), width: 30, height: 10);

        // The grid's visible rows are Height - 1, which an app feeds to TableState.WithViewport.
        var grid = Assert.Single(posted);
        Assert.Equal(new RegionChangedMsg("grid", new Region(0, 2, 30, 8)), grid);
    }

    [Fact]
    public void KeylessTable_ReportsNothing_AndIsNotInTheFocusOrder()
    {
        var reporter = new RegionReporter();
        var root = WithTable(null);
        var posted = new List<IMsg>();
        reporter.Report(root, LayoutEngine.Resolve(root, 30, 10), posted.Add);

        Assert.Empty(posted.OfType<RegionChangedMsg>());
        Assert.DoesNotContain(posted.OfType<FocusOrderMsg>(), m => m.Keys.Count > 0);
    }

    [Fact]
    public void KeyedTable_RegionFeedsTableState()
    {
        var grid = Assert.Single(Report(new RegionReporter(), WithTable("grid"), width: 30, height: 10));
        var state = new TableState(rowCount: 50, columnCount: 3).WithViewport(grid.Region.Height - 1, grid.Region.Width);

        Assert.Equal(7, state.ViewportHeight);
        Assert.Equal(30, state.ViewportWidth);
    }
}
