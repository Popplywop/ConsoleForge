using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Performance;

/// <summary>
/// Tier 1 ceilings for <see cref="Tree"/>: a frame costs the rows on screen, not the nodes in
/// the tree, and the visible-rows projection costs the open rows, not the hidden ones.
/// </summary>
// Renders through the style caches every thread shares; another test filling them past their bound
// would empty them mid-measurement and bill the refill to this one. See StyleCacheCollection.
[Collection(Styling.StyleCacheCollection.Name)]
public class TreeAllocationTests
{
    private static long AllocatedPerCall(Action action, int warmup = 20, int iterations = 50)
    {
        for (int i = 0; i < warmup; i++) action();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++) action();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }

    // 100 roots of 100 children each, all open: 10,100 rows.
    private static IReadOnlyList<TreeNode> Big(out TreeState state)
    {
        var roots = Enumerable.Range(0, 100).Select(r => new TreeNode($"r{r}", $"Root {r}")
        {
            Children = [.. Enumerable.Range(0, 100).Select(c => new TreeNode($"r{r}/c{c}", $"Child {c}") { Detail = $"{c}%" })],
        }).ToArray();
        state = new TreeState(Enumerable.Range(0, 100).Select(r => $"r{r}"), "r50/c10");
        return roots;
    }

    [Fact]
    public void SteadyFrame_Of_TenThousandRows_CostsOnlyTheVisibleRows()
    {
        var roots = Big(out var state);
        state = state.WithViewport(30, roots);
        Assert.Equal(10_100, state.Rows(roots).Count);

        var tree = new Tree(roots, state) { FocusKey = "t", HasFocus = true };
        var layout = LayoutEngine.Resolve(tree, 80, 30);
        var ctx = new RenderContext(new Region(0, 0, 80, 30), Theme.Dark, ColorProfile.TrueColor, layout);
        tree.Render(ctx);
        ctx.ToAnsiFrame();

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            tree.Render(ctx);
            ctx.ToAnsiFrame();
        });

        // Measured 0: the labels and details are written as they are, and the rows are the
        // ones the state kept. Walking or copying the 10,100 rows would cost hundreds of
        // kilobytes, and a stray string per row (30 here) a couple of kilobytes.
        Assert.True(perFrame <= 256, $"{perFrame} bytes per frame, budget 256");
    }

    [Fact]
    public void SteadyFrame_With_StyledDetails_CostsOnlyTheVisibleRows()
    {
        var bold = Style.Default.Bold(true);
        var roots = Big(out var state);
        // The 100 children of one root fill the viewport; each detail is two spans.
        roots = [roots[0] with
        {
            Children = [.. roots[0].Children!.Select(c => c with { StyledDetail = StyledText.Of("cost ", new StyledSpan("87%", bold)) })],
        }];
        state = new TreeState(["r0"], "r0/c10").WithViewport(30, roots);

        var tree = new Tree(roots, state) { FocusKey = "t", HasFocus = true };
        var layout = LayoutEngine.Resolve(tree, 80, 30);
        var ctx = new RenderContext(new Region(0, 0, 80, 30), Theme.Dark, ColorProfile.TrueColor, layout);
        tree.Render(ctx);
        ctx.ToAnsiFrame();

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            tree.Render(ctx);
            ctx.ToAnsiFrame();
        });

        // Measured 1856: about 62 bytes a row for the two span runs StyledWriter writes, the
        // same cost a StyledLabel pays. Nothing here depends on the other 70 rows.
        Assert.True(perFrame <= 2560, $"{perFrame} bytes per frame, budget 2560 (30 rows of styled detail)");
    }

    [Fact]
    public void Moving_the_selection_reuses_the_rows()
    {
        var roots = Big(out var state);
        var rows = state.Rows(roots);
        var key = new KeyMsg(ConsoleKey.DownArrow, null);

        long perKey = AllocatedPerCall(() => state.HandleKey(key, roots));

        Assert.Same(rows, state.HandleKey(key, roots).State.Rows(roots));
        // Measured 88: the new state record. Nothing proportional to the 10,100 rows.
        Assert.True(perKey <= 256, $"{perKey} bytes per key press, budget 256");
    }

    [Fact]
    public void Rows_are_read_back_without_allocating()
    {
        var roots = Big(out var state);
        state.Rows(roots);
        Assert.Equal(0, AllocatedPerCall(() => state.Rows(roots)));
    }

    [Fact]
    public void Projection_costs_the_open_rows_not_the_hidden_nodes()
    {
        // The same 200 open roots in front of 1 hidden node each, and in front of 1,000.
        static IReadOnlyList<TreeNode> Roots(int hiddenEach) =>
        [.. Enumerable.Range(0, 200).Select(r => new TreeNode($"r{r}", $"Root {r}")
            { Children = [.. Enumerable.Range(0, hiddenEach).Select(c => new TreeNode($"r{r}/{c}", "x"))] })];

        var small = Roots(1);
        var large = Roots(1_000);

        long Flatten(IReadOnlyList<TreeNode> roots) =>
            AllocatedPerCall(() => new TreeState().Rows(roots), warmup: 5, iterations: 20);

        long cheap = Flatten(small);
        long dear = Flatten(large);

        Assert.True(dear <= cheap + 256, $"{dear} bytes with 200,000 hidden nodes, {cheap} with 200");
        // Measured 10,072: the row array and the list it grows in, about 50 bytes a row.
        Assert.True(cheap <= 16_000, $"{cheap} bytes for 200 rows, budget 16000");
    }
}
