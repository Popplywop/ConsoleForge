using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Tests.Rendering;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// <see cref="Container.Gap"/>: empty cells between neighbouring children, placed the same
/// way by layout (focus, hit-testing) and by render.
/// </summary>
public class ContainerGapTests
{
    private static TextBlock Cell(string text, Axis axis, SizeConstraint main) =>
        axis == Axis.Vertical
            ? new TextBlock(text) { Height = main }
            : new TextBlock(text) { Width = main };

    private static string[] Screen(IWidget root, int width, int height)
    {
        var sim = new TerminalSim(width, height);
        sim.Apply(new Renderer().Render(root, width, height, Theme.Dark, ColorProfile.TrueColor).Content);
        return [.. sim.Lines.Select(l => l.TrimEnd())];
    }

    private static int Start(ResolvedLayout layout, IWidget w, Axis axis)
    {
        var r = layout.GetRegion(w)!.Value;
        return axis == Axis.Vertical ? r.Row : r.Col;
    }

    private static int Size(ResolvedLayout layout, IWidget w, Axis axis)
    {
        var r = layout.GetRegion(w)!.Value;
        return axis == Axis.Vertical ? r.Height : r.Width;
    }

    [Fact]
    public void Vertical_FixedChildren_AreSeparatedByTheGap()
    {
        var root = new Container(Axis.Vertical,
            [Cell("a", Axis.Vertical, SizeConstraint.Fixed(1)),
             Cell("b", Axis.Vertical, SizeConstraint.Fixed(1)),
             Cell("c", Axis.Vertical, SizeConstraint.Fixed(1))]) { Gap = 2 };

        Assert.Equal(["a", "", "", "b", "", "", "c"], Screen(root, 10, 7));
    }

    [Fact]
    public void Horizontal_FixedChildren_AreSeparatedByTheGap()
    {
        var root = new Container(Axis.Horizontal,
            [Cell("a", Axis.Horizontal, SizeConstraint.Fixed(1)),
             Cell("b", Axis.Horizontal, SizeConstraint.Fixed(1)),
             Cell("c", Axis.Horizontal, SizeConstraint.Fixed(1))]) { Gap = 1 };

        Assert.Equal(["a b c"], Screen(root, 10, 1));
    }

    [Theory]
    [InlineData(Axis.Vertical)]
    [InlineData(Axis.Horizontal)]
    public void FlexChildren_ShareWhatFixedSizesAndGapsLeave(Axis axis)
    {
        IWidget[] kids =
        [
            Cell("f", axis, SizeConstraint.Fixed(2)),
            Cell("x", axis, SizeConstraint.Flex(1)),
            Cell("y", axis, SizeConstraint.Flex(1)),
        ];
        var root = new Container(axis, kids) { Gap = 1 };
        var layout = LayoutEngine.Resolve(root, 10, 10);

        // 10 cells, 2 gaps, 2 fixed: 6 left for the two flex children.
        Assert.Equal([0, 3, 7], kids.Select(k => Start(layout, k, axis)));
        Assert.Equal([2, 3, 3], kids.Select(k => Size(layout, k, axis)));
    }

    [Fact]
    public void SingleChild_HasNoGapBeforeOrAfter()
    {
        var only = new TextBlock("x") { Height = SizeConstraint.Flex(1) };
        var layout = LayoutEngine.Resolve(new Container(Axis.Vertical, [only]) { Gap = 3 }, 10, 6);
        Assert.Equal(new Region(0, 0, 10, 6), layout.GetRegion(only));
    }

    [Fact]
    public void TheGap_ShowsTheContainersBackground()
    {
        var blue = Style.Default.Background(Color.FromRgb(0, 0, 200));
        var root = new Container(Axis.Vertical,
            [Cell("a", Axis.Vertical, SizeConstraint.Fixed(1)),
             Cell("b", Axis.Vertical, SizeConstraint.Fixed(1))], style: blue) { Gap = 1 };

        var renderer = new Renderer();
        var terminal = new VirtualTerminal(3, 3);
        renderer.Render(root, 3, 3, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);

        var snap = terminal.Snapshot();
        for (int col = 0; col < 3; col++)
            Assert.Equal(snap[0, 2].Style.Background, snap[1, col].Style.Background);
        Assert.NotEqual(default, snap[1, 0].Style.Background);
    }

    [Fact]
    public void AutoChildren_AreMeasuredThenSeparated()
    {
        IWidget[] kids =
        [
            new TextBlock("a") { Height = SizeConstraint.Auto },
            new TextBlock("b\nc") { Height = SizeConstraint.Auto },
            new TextBlock("d") { Height = SizeConstraint.Auto },
        ];
        var root = new Container(Axis.Vertical, kids) { Gap = 1 };

        Assert.Equal(["a", "", "b", "c", "", "d"], Screen(root, 10, 8)[..6]);
    }

    [Fact]
    public void Percent_StaysAShareOfTheWholeExtent()
    {
        IWidget[] kids =
        [
            new TextBlock("p") { Height = SizeConstraint.Percent(50) },
            new TextBlock("f") { Height = SizeConstraint.Flex(1) },
        ];
        var layout = LayoutEngine.Resolve(new Container(Axis.Vertical, kids) { Gap = 2 }, 10, 10);

        Assert.Equal(new Region(0, 0, 10, 5), layout.GetRegion(kids[0]));
        Assert.Equal(new Region(0, 7, 10, 3), layout.GetRegion(kids[1]));
    }

    [Fact]
    public void ZeroSizeChild_StillGetsAGapOnEachSide()
    {
        IWidget[] kids =
        [
            Cell("a", Axis.Vertical, SizeConstraint.Fixed(1)),
            Cell("z", Axis.Vertical, SizeConstraint.Fixed(0)),
            Cell("b", Axis.Vertical, SizeConstraint.Fixed(1)),
        ];
        var root = new Container(Axis.Vertical, kids) { Gap = 1 };
        var layout = LayoutEngine.Resolve(root, 10, 6);

        Assert.Equal([0, 2, 3], kids.Select(k => Start(layout, k, Axis.Vertical)));
        Assert.Equal(["a", "", "", "b"], Screen(root, 10, 6)[..4]);
    }

    [Fact]
    public void MoreGapThanSpace_FlexChildrenGetNothing_AndNothingThrows()
    {
        IWidget[] kids = [.. "abc".Select(c => (IWidget)new TextBlock($"{c}") { Height = SizeConstraint.Flex(1) })];
        var root = new Container(Axis.Vertical, kids) { Gap = 5 };

        Assert.Null(Record.Exception(() => LayoutEngine.Resolve(root, 10, 4)));
        Assert.Null(Record.Exception(() => Screen(root, 10, 4)));
        var layout = LayoutEngine.Resolve(root, 10, 4);
        Assert.All(kids, k => Assert.Equal(0, Size(layout, k, Axis.Vertical)));
    }

    [Fact]
    public void MoreGapThanSpace_MeasuredChildren_ClipInOrder()
    {
        IWidget[] kids =
        [
            new TextBlock("a") { Height = SizeConstraint.Auto },
            new TextBlock("b") { Height = SizeConstraint.Auto },
            new TextBlock("c") { Height = SizeConstraint.Auto },
        ];
        var root = new Container(Axis.Vertical, kids) { Gap = 5 };

        Assert.Equal(["a", "", "", ""], Screen(root, 10, 4));
        var layout = LayoutEngine.Resolve(root, 10, 4);
        Assert.Equal([1, 0, 0], kids.Select(k => Size(layout, k, Axis.Vertical)));
    }

    [Fact]
    public void FixedChildrenThatFitOnlyWithoutGaps_ThrowLikeAnyOverfullFixedLayout()
    {
        IWidget[] kids = [.. Enumerable.Range(0, 3).Select(i => Cell($"r{i}", Axis.Vertical, SizeConstraint.Fixed(1)))];

        Assert.Null(Record.Exception(() => LayoutEngine.Resolve(new Container(Axis.Vertical, kids), 10, 3)));
        Assert.Throws<LayoutConstraintException>(
            () => LayoutEngine.Resolve(new Container(Axis.Vertical, kids) { Gap = 1 }, 10, 3));
    }

    [Fact]
    public void Measure_IncludesTheGaps()
    {
        IWidget[] kids =
        [
            Cell("a", Axis.Vertical, SizeConstraint.Fixed(1)),
            Cell("bb", Axis.Vertical, SizeConstraint.Fixed(2)),
            Cell("c", Axis.Vertical, SizeConstraint.Fixed(1)),
        ];
        var root = new Container(Axis.Vertical, kids, style: Style.Default.Padding(1, 0, 1, 0)) { Gap = 2 };

        // 1 + 2 + 1 rows, two gaps of 2, one row of padding above and below.
        Assert.Equal(10, root.Measure(20, 20).Height);
        Assert.Equal(6, new Container(Axis.Vertical, kids).Measure(20, 20).Height + 2);
    }

    [Fact]
    public void Measure_Horizontal_IncludesTheGaps()
    {
        IWidget[] kids =
        [
            Cell("a", Axis.Horizontal, SizeConstraint.Fixed(3)),
            Cell("b", Axis.Horizontal, SizeConstraint.Fixed(4)),
        ];
        Assert.Equal(10, new Container(Axis.Horizontal, kids) { Gap = 3 }.Measure(40, 5).Width);
    }

    [Fact]
    public void AutoContainer_InsideAParent_SizesToItsChildrenAndGaps()
    {
        var inner = new Container(Axis.Vertical,
            [new TextBlock("a") { Height = SizeConstraint.Fixed(1) },
             new TextBlock("b") { Height = SizeConstraint.Fixed(1) }])
        { Gap = 2, Height = SizeConstraint.Auto };
        var after = new TextBlock("after") { Height = SizeConstraint.Fixed(1) };
        var root = new Container(Axis.Vertical, [inner, after]);

        Assert.Equal(new Region(0, 4, 10, 1), LayoutEngine.Resolve(root, 10, 8).GetRegion(after));
        Assert.Equal(["a", "", "", "b", "after"], Screen(root, 10, 8)[..5]);
    }

    private static Container Scroller(IWidget[] kids, int offset, int gap) =>
        new(Axis.Vertical, kids, scrollable: true) { ScrollOffset = offset, Gap = gap };

    [Fact]
    public void Scrollable_GapsScrollWithTheContent_AndTheEndIsReachable()
    {
        IWidget[] kids = [.. Enumerable.Range(0, 5).Select(i => Cell($"row{i}", Axis.Vertical, SizeConstraint.Fixed(1)))];

        // 5 rows + 4 gaps = 9 lines in a 4-line viewport: the furthest offset is 5.
        Assert.Equal(["", "row3", "", "row4"], Screen(Scroller(kids, 100, 1), 10, 4));
        Assert.Equal(["row0", "", "row1", ""], Screen(Scroller(kids, 0, 1), 10, 4));
        Assert.Equal(["row1", "", "row2", ""], Screen(Scroller(kids, 2, 1), 10, 4));

        var layout = LayoutEngine.Resolve(Scroller(kids, 100, 1), 10, 4);
        Assert.Equal(3, layout.GetRegion(kids[4])!.Value.Row);
    }

    [Fact]
    public void Scrollable_FlexChildren_ShareWhatTheViewportHasLeftAfterGaps()
    {
        var flex = new TextBlock("flex") { Height = SizeConstraint.Flex(1) };
        IWidget[] kids = [Cell("fixed", Axis.Vertical, SizeConstraint.Fixed(1)), flex];

        Assert.Equal(2, Size(LayoutEngine.Resolve(Scroller(kids, 0, 1), 10, 4), flex, Axis.Vertical));
    }

    public static TheoryData<string> Shapes => ["plain", "margins", "padding", "scrolled", "horizontal"];

    private static Container Shape(string shape, IWidget[] kids) => shape switch
    {
        "padding"    => new Container(Axis.Vertical, kids, style: Style.Default.Padding(1, 1, 1, 1)) { Gap = 1 },
        "scrolled"   => new Container(Axis.Vertical, kids, scrollable: true) { Gap = 1, ScrollOffset = 2 },
        "horizontal" => new Container(Axis.Horizontal, kids) { Gap = 1 },
        _            => new Container(Axis.Vertical, kids) { Gap = 1 },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void LayoutRegions_AreWhereRenderDrawsThem(string shape)
    {
        var horizontal = shape == "horizontal";
        var margin = shape == "margins" ? Style.Default.Margin(1, 0, 0, 0) : Style.Default;
        IWidget[] kids =
        [
            .. Enumerable.Range(0, 4).Select(i => (IWidget)new TextBlock($"k{i}")
            {
                Style = margin,
                Width = horizontal ? SizeConstraint.Fixed(3) : SizeConstraint.Flex(1),
                Height = horizontal ? SizeConstraint.Flex(1) : SizeConstraint.Fixed(1),
            }),
        ];
        var root = Shape(shape, kids);
        var layout = LayoutEngine.Resolve(root, 20, 12);
        var screen = Screen(root, 20, 12);

        var visible = 0;
        for (int i = 0; i < kids.Length; i++)
        {
            var r = layout.GetRegion(kids[i])!.Value;
            var seen = layout.GetVisibleRegion(kids[i]);
            if (seen is not { Width: > 0, Height: > 0 }) continue;
            visible++;
            Assert.StartsWith($"k{i}", screen[r.Row][r.Col..]);
        }
        Assert.True(visible >= 2, "the shape should show at least two children");
    }

    [Fact]
    public void ChangingOnlyTheGap_ReRendersLikeAFreshRender()
    {
        // Composite children, so the widget cache can serve them; the same instances in both
        // frames, so only the container differs.
        IWidget[] kids = [.. Enumerable.Range(0, 3).Select(i => (IWidget)new BorderBox($"b{i}", new TextBlock("x")) { Height = SizeConstraint.Fixed(3) })];
        var renderer = new Renderer();
        var sim = new TerminalSim(20, 16);

        sim.Apply(renderer.Render(new Container(Axis.Vertical, kids) { Gap = 1 }, 20, 16, Theme.Dark, ColorProfile.TrueColor).Content);
        sim.Apply(renderer.Render(new Container(Axis.Vertical, kids) { Gap = 2 }, 20, 16, Theme.Dark, ColorProfile.TrueColor).Content);

        var fresh = new TerminalSim(20, 16);
        fresh.Apply(new Renderer().Render(new Container(Axis.Vertical, kids) { Gap = 2 }, 20, 16, Theme.Dark, ColorProfile.TrueColor).Content);
        Assert.Equal(fresh.Lines, sim.Lines);
    }

    [Fact]
    public void ADifferentGap_IsADifferentContainer()
    {
        IWidget[] kids = [new TextBlock("a")];
        Assert.NotEqual(new Container(Axis.Vertical, kids) { Gap = 1 }, new Container(Axis.Vertical, kids) { Gap = 2 });
        Assert.Equal(0, new Container(Axis.Vertical).Gap);
    }

    [Fact]
    public void NegativeGap_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Container(Axis.Vertical) { Gap = -1 });

    [Fact]
    public void AContainerThatDoesNotSayAGap_HasNone()
        => Assert.Equal(0, ((IContainer)new Bare()).Gap);

    private sealed record Bare : IContainer
    {
        public Axis Direction => Axis.Vertical;
        public IReadOnlyList<IWidget> Children => [];
        public SizeConstraint Width => SizeConstraint.Flex(1);
        public SizeConstraint Height => SizeConstraint.Flex(1);
        public Style Style => Style.Default;
        public void Render(IRenderContext ctx) { }
    }
}
