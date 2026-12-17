using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Tests.Rendering;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Layout;

/// <summary><c>SizeConstraint.Percent</c> and <c>Ratio</c>: a share of the container's whole extent.</summary>
public class RatioConstraintTests
{
    private static int[] Widths(int available, params SizeConstraint[] widths)
    {
        var children = widths.Select(w => (IWidget)new TextBlock("x") { Width = w }).ToArray();
        var layout = LayoutEngine.Resolve(new Container(Axis.Horizontal, children), available, 1);
        return children.Select(c => layout.GetRegion(c)!.Value.Width).ToArray();
    }

    // ── Arguments ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Percent_OutsideZeroToHundred_Throws(int percent) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SizeConstraint.Percent(percent));

    [Theory]
    [InlineData(-1, 4)]
    [InlineData(1, 0)]
    [InlineData(1, -3)]
    [InlineData(5, 4)]
    public void Ratio_InvalidArguments_Throws(int numerator, int denominator) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SizeConstraint.Ratio(numerator, denominator));

    [Fact]
    public void Percent_IsRatioOverHundred() =>
        Assert.Equal(SizeConstraint.Ratio(30, 100), SizeConstraint.Percent(30));

    // ── Solver ────────────────────────────────────────────────────────────────

    [Fact]
    public void Percent_TakesAShareOfTheWholeExtent_RestGoesToFlex() =>
        Assert.Equal([30, 70], Widths(100, SizeConstraint.Percent(30), SizeConstraint.Flex(1)));

    [Fact]
    public void Percent_IsOfTheWholeNotOfWhatFixedChildrenLeave() =>
        Assert.Equal([20, 50, 30], Widths(100, SizeConstraint.Fixed(20), SizeConstraint.Percent(50), SizeConstraint.Flex(1)));

    [Fact]
    public void Ratio_RoundsDown() =>
        Assert.Equal([3, 3, 3, 1], Widths(10, SizeConstraint.Ratio(1, 3), SizeConstraint.Ratio(1, 3), SizeConstraint.Ratio(1, 3), SizeConstraint.Flex(1)));

    [Fact]
    public void ZeroPercent_IsZeroWide() =>
        Assert.Equal([0, 40], Widths(40, SizeConstraint.Percent(0), SizeConstraint.Flex(1)));

    [Fact]
    public void HundredPercent_TakesEverything_FlexGetsNothing() =>
        Assert.Equal([40, 0], Widths(40, SizeConstraint.Percent(100), SizeConstraint.Flex(1)));

    [Fact]
    public void Percent_WithAutoSibling_AutoKeepsItsContent()
    {
        var auto = new TextBlock("abcd") { Width = SizeConstraint.Auto };
        var pct  = new TextBlock("x") { Width = SizeConstraint.Percent(25) };
        var flex = new TextBlock("y") { Width = SizeConstraint.Flex(1) };
        var layout = LayoutEngine.Resolve(new Container(Axis.Horizontal, [auto, pct, flex]), 40, 1);

        Assert.Equal(4,  layout.GetRegion(auto)!.Value.Width);
        Assert.Equal(10, layout.GetRegion(pct)!.Value.Width);
        Assert.Equal(26, layout.GetRegion(flex)!.Value.Width);
    }

    [Fact]
    public void Percent_OverFull_ClipsInOrder_NoThrow() =>
        Assert.Equal([60, 40], Widths(100, SizeConstraint.Percent(60), SizeConstraint.Percent(60)));

    [Fact]
    public void Percent_WithFixedOverFull_ClipsRatherThanThrows() =>
        Assert.Equal([30, 10], Widths(40, SizeConstraint.Fixed(30), SizeConstraint.Percent(50)));

    [Fact]
    public void Min_RaisesAPercentShare() =>
        Assert.Equal([10, 30], Widths(40, SizeConstraint.Min(10, SizeConstraint.Percent(5)), SizeConstraint.Flex(1)));

    [Fact]
    public void Max_CapsAPercentShare() =>
        Assert.Equal([15, 25], Widths(40, SizeConstraint.Max(15, SizeConstraint.Percent(80)), SizeConstraint.Flex(1)));

    [Fact]
    public void Percent_OfALargeExtent_DoesNotOverflowInt()
    {
        var constraint = SizeConstraint.Percent(100);
        Assert.Equal(int.MaxValue / 2, LayoutSolver.ResolveFixed(constraint, -1, int.MaxValue / 2));
        Assert.Equal(1_500_000_000, LayoutSolver.ResolveFixed(SizeConstraint.Percent(75), -1, 2_000_000_000));
    }

    [Fact]
    public void Percent_InUnlimitedSpace_MeasuresAsNothing()
    {
        // The along axis of a scrolling container is measured with an unlimited budget.
        var child = new TextBlock("x") { Height = SizeConstraint.Percent(50) };
        var desired = LayoutSolver.DesiredSize(child, 10, 1_000_000_000, flexWidth: 10, flexHeight: int.MaxValue / 4);

        Assert.Equal(0, desired.Height);
    }

    [Fact]
    public void Percent_OnTheCrossAxis_MeasuresAsAShareOfTheRoomOffered()
    {
        var child = new TextBlock("x") { Width = SizeConstraint.Percent(50) };
        var desired = LayoutSolver.DesiredSize(child, 20, 5, flexWidth: 20, flexHeight: 0);

        Assert.Equal(10, desired.Width);
    }

    [Fact]
    public void Percent_AlongTheStackingAxis_MeasuresAsNothingInAnAutoContainer()
    {
        // Like a flex child: the container's own size is what a share would be taken of.
        var child = new TextBlock("x") { Width = SizeConstraint.Percent(50) };
        var box = new Container(Axis.Horizontal, [child]);

        Assert.Equal(0, box.Measure(40, 5).Width);
    }

    [Fact]
    public void Percent_DirectChildOfScrollingContainer_TakesAShareOfTheViewport()
    {
        var a = new TextBlock("AAA") { Height = SizeConstraint.Percent(50) };
        var b = new TextBlock("BBB") { Height = SizeConstraint.Fixed(30) };
        var root = new Container(Axis.Vertical, [a, b], scrollable: true);

        var layout = LayoutEngine.Resolve(root, 20, 20);
        var sim = new TerminalSim(20, 20);
        sim.Apply(ViewDescriptor.From(root, width: 20, height: 20).Content);

        Assert.Equal(10, layout.GetRegion(a)!.Value.Height);
        Assert.Equal(30, layout.GetRegion(b)!.Value.Height);
        Assert.Equal(layout.GetRegion(a)!.Value.Row,
            Array.FindIndex(sim.Lines, l => l.Contains("AAA", StringComparison.Ordinal)));
        Assert.Equal(layout.GetRegion(b)!.Value.Row,
            Array.FindIndex(sim.Lines, l => l.Contains("BBB", StringComparison.Ordinal)));
    }

    // ── Layout and render agree ───────────────────────────────────────────────

    [Fact]
    public void RenderPlacesPercentChildrenWhereLayoutSaysTheyGo()
    {
        var a = new TextBlock("AAA") { Height = SizeConstraint.Percent(25) };
        var b = new TextBlock("BBB") { Height = SizeConstraint.Ratio(1, 3) };
        var c = new TextBlock("CCC") { Height = SizeConstraint.Flex(1) };
        var root = new Container(Axis.Vertical, [a, b, c]);

        var layout = LayoutEngine.Resolve(root, 20, 24);
        var sim = new TerminalSim(20, 24);
        sim.Apply(ViewDescriptor.From(root, width: 20, height: 24).Content);

        foreach (var (child, text) in new[] { (a, "AAA"), (b, "BBB"), (c, "CCC") })
            Assert.Equal(layout.GetRegion(child)!.Value.Row,
                Array.FindIndex(sim.Lines, l => l.Contains(text, StringComparison.Ordinal)));
        Assert.Equal(6, layout.GetRegion(a)!.Value.Height);
        Assert.Equal(8, layout.GetRegion(b)!.Value.Height);
    }

    [Fact]
    public void RenderAgreesWithLayoutWhenPercentChildrenOverflow_WithMargins()
    {
        var a = new TextBlock("AAA") { Height = SizeConstraint.Percent(70), Style = Style.Default.Margin(1, 0, 0, 0) };
        var b = new TextBlock("BBB") { Height = SizeConstraint.Percent(70) };
        var root = new Container(Axis.Vertical, [a, b]);

        var layout = LayoutEngine.Resolve(root, 20, 20);
        var sim = new TerminalSim(20, 20);
        sim.Apply(ViewDescriptor.From(root, width: 20, height: 20).Content);

        Assert.Equal(layout.GetRegion(b)!.Value.Row,
            Array.FindIndex(sim.Lines, l => l.Contains("BBB", StringComparison.Ordinal)));
    }
}
