using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Tests.Rendering;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// <see cref="Container.Justify"/>: where children sit along the main axis when they leave
/// space unclaimed, placed the same way by layout (focus, hit-testing) and by render.
/// </summary>
public class ContainerJustifyTests
{
    private static TextBlock Cell(string text, Axis axis, SizeConstraint main) =>
        axis == Axis.Vertical
            ? new TextBlock(text) { Height = main }
            : new TextBlock(text) { Width = main };

    private static IWidget[] Fixed1(Axis axis, int count) =>
        [.. Enumerable.Range(0, count).Select(i => (IWidget)Cell($"{(char)('a' + i)}", axis, SizeConstraint.Fixed(1)))];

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

    // Three one-cell children in ten cells leave seven unclaimed.
    [Theory]
    [InlineData(Axis.Vertical,   Justify.Start,        new[] { 0, 1, 2 })]
    [InlineData(Axis.Vertical,   Justify.End,          new[] { 7, 8, 9 })]
    [InlineData(Axis.Vertical,   Justify.Center,       new[] { 3, 4, 5 })]
    [InlineData(Axis.Vertical,   Justify.SpaceBetween, new[] { 0, 4, 9 })]
    [InlineData(Axis.Vertical,   Justify.SpaceAround,  new[] { 1, 4, 7 })]
    [InlineData(Axis.Horizontal, Justify.End,          new[] { 7, 8, 9 })]
    [InlineData(Axis.Horizontal, Justify.Center,       new[] { 3, 4, 5 })]
    [InlineData(Axis.Horizontal, Justify.SpaceBetween, new[] { 0, 4, 9 })]
    [InlineData(Axis.Horizontal, Justify.SpaceAround,  new[] { 1, 4, 7 })]
    public void FixedChildren_ArePlacedInTheUnclaimedSpace(Axis axis, Justify justify, int[] starts)
    {
        var kids = Fixed1(axis, 3);
        var root = new Container(axis, kids) { Justify = justify };

        Assert.Equal(starts, kids.Select(k => Start(LayoutEngine.Resolve(root, 10, 10), k, axis)));
    }

    [Fact]
    public void Render_DrawsWhereLayoutPlaces()
    {
        var root = new Container(Axis.Horizontal, Fixed1(Axis.Horizontal, 3)) { Justify = Justify.SpaceBetween };
        Assert.Equal(["a   b    c"], Screen(root, 10, 1));

        var column = new Container(Axis.Vertical, Fixed1(Axis.Vertical, 2)) { Justify = Justify.End };
        Assert.Equal(["", "", "a", "b"], Screen(column, 5, 4));
    }

    [Fact]
    public void Gaps_AreClaimedSpace_AndJustifyPlacesWhatIsLeft()
    {
        var kids = Fixed1(Axis.Vertical, 3);
        var root = new Container(Axis.Vertical, kids) { Gap = 1, Justify = Justify.End };

        // Three cells plus two gaps claim five of ten.
        Assert.Equal([5, 7, 9], kids.Select(k => Start(LayoutEngine.Resolve(root, 10, 10), k, Axis.Vertical)));
    }

    [Fact]
    public void AFlexChild_TakesTheLeftover_SoJustifyHasNothingToPlace()
    {
        IWidget[] kids = [Cell("a", Axis.Vertical, SizeConstraint.Fixed(1)), Cell("b", Axis.Vertical, SizeConstraint.Flex(1))];
        var layout = LayoutEngine.Resolve(new Container(Axis.Vertical, kids) { Justify = Justify.End }, 10, 10);

        Assert.Equal([0, 1], kids.Select(k => Start(layout, k, Axis.Vertical)));
        Assert.Equal(9, layout.GetRegion(kids[1])!.Value.Height);
    }

    [Fact]
    public void SpaceBetween_WithOneChild_StartsIt()
    {
        var kids = Fixed1(Axis.Vertical, 1);
        var layout = LayoutEngine.Resolve(new Container(Axis.Vertical, kids) { Justify = Justify.SpaceBetween }, 10, 10);
        Assert.Equal(0, Start(layout, kids[0], Axis.Vertical));
    }

    [Fact]
    public void Center_GivesTheOddCellAfter()
    {
        var kids = Fixed1(Axis.Vertical, 2);
        var layout = LayoutEngine.Resolve(new Container(Axis.Vertical, kids) { Justify = Justify.Center }, 10, 5);
        Assert.Equal([1, 2], kids.Select(k => Start(layout, k, Axis.Vertical)));
    }

    [Fact]
    public void Overfull_LeavesNothingToPlace_AndNothingThrows()
    {
        IWidget[] kids = [.. Enumerable.Range(0, 3).Select(i => (IWidget)new TextBlock($"k{i}") { Height = SizeConstraint.Auto })];
        var layout = LayoutEngine.Resolve(new Container(Axis.Vertical, kids) { Justify = Justify.SpaceAround }, 10, 2);
        Assert.Equal([0, 1], kids.Take(2).Select(k => Start(layout, k, Axis.Vertical)));
    }

    [Fact]
    public void Scrollable_IgnoresJustify()
    {
        var kids = Fixed1(Axis.Vertical, 2);
        var root = new Container(Axis.Vertical, kids, scrollable: true) { Justify = Justify.End };
        Assert.Equal([0, 1], kids.Select(k => Start(LayoutEngine.Resolve(root, 10, 10), k, Axis.Vertical)));
    }

    public static TheoryData<string, Justify> Shapes()
    {
        var data = new TheoryData<string, Justify>();
        foreach (var shape in new[] { "plain", "margins", "padding", "horizontal" })
            foreach (var justify in Enum.GetValues<Justify>())
                data.Add(shape, justify);
        return data;
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void LayoutRegions_AreWhereRenderDrawsThem(string shape, Justify justify)
    {
        var horizontal = shape == "horizontal";
        var margin = shape == "margins" ? Style.Default.Margin(1, 0, 0, 0) : Style.Default;
        IWidget[] kids =
        [
            .. Enumerable.Range(0, 3).Select(i => (IWidget)new TextBlock($"k{i}")
            {
                Style = margin,
                Width = horizontal ? SizeConstraint.Fixed(3) : SizeConstraint.Auto,
                Height = horizontal ? SizeConstraint.Flex(1) : SizeConstraint.Fixed(1),
            }),
        ];
        var root = shape switch
        {
            "padding"    => new Container(Axis.Vertical, kids, style: Style.Default.Padding(1, 1, 1, 1)) { Gap = 1, Justify = justify },
            "horizontal" => new Container(Axis.Horizontal, kids) { Gap = 1, Justify = justify },
            _            => new Container(Axis.Vertical, kids) { Gap = 1, Justify = justify },
        };
        var layout = LayoutEngine.Resolve(root, 20, 12);
        var screen = Screen(root, 20, 12);

        for (int i = 0; i < kids.Length; i++)
        {
            var r = layout.GetRegion(kids[i])!.Value;
            Assert.StartsWith($"k{i}", screen[r.Row][r.Col..]);
        }
    }

    [Fact]
    public void ChangingOnlyJustify_ReRendersLikeAFreshRender()
    {
        IWidget[] kids = [.. Enumerable.Range(0, 3).Select(i => (IWidget)new BorderBox($"b{i}", new TextBlock("x")) { Height = SizeConstraint.Fixed(3) })];
        var renderer = new Renderer();
        var sim = new TerminalSim(20, 16);

        sim.Apply(renderer.Render(new Container(Axis.Vertical, kids), 20, 16, Theme.Dark, ColorProfile.TrueColor).Content);
        sim.Apply(renderer.Render(new Container(Axis.Vertical, kids) { Justify = Justify.Center }, 20, 16, Theme.Dark, ColorProfile.TrueColor).Content);

        var fresh = new TerminalSim(20, 16);
        fresh.Apply(new Renderer().Render(new Container(Axis.Vertical, kids) { Justify = Justify.Center }, 20, 16, Theme.Dark, ColorProfile.TrueColor).Content);
        Assert.Equal(fresh.Lines, sim.Lines);
    }

    [Fact]
    public void ADifferentJustify_IsADifferentContainer()
    {
        IWidget[] kids = [new TextBlock("a")];
        Assert.NotEqual(new Container(Axis.Vertical, kids), new Container(Axis.Vertical, kids) { Justify = Justify.End });
        Assert.Equal(Justify.Start, new Container(Axis.Vertical).Justify);
    }

    [Theory]
    [InlineData(Justify.SpaceBetween)]
    [InlineData(Justify.SpaceAround)]
    [InlineData(Justify.Center)]
    [InlineData(Justify.End)]
    public void Shifts_NeverPushAChildPastTheEnd(Justify justify)
    {
        for (int count = 1; count <= 6; count++)
            for (int leftover = 0; leftover <= 20; leftover++)
            {
                int prev = -1;
                for (int i = 0; i < count; i++)
                {
                    int shift = LayoutSolver.JustifyShift(justify, i, count, leftover);
                    Assert.InRange(shift, 0, leftover);
                    Assert.True(shift >= prev, "shifts must not decrease, or children would overlap");
                    prev = shift;
                }
            }
    }
}
