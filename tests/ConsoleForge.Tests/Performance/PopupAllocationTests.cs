using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;
using ListWidget = ConsoleForge.Widgets.List;

namespace ConsoleForge.Tests.Performance;

/// <summary>
/// Tier 1 budgets for <see cref="Popup"/>: a frame with one open must cost about what the
/// popup's own cells do, and laying one out must not allocate once the layout is reused.
/// </summary>
// Renders through the style caches every thread shares; another test filling them past their bound
// would empty them mid-measurement and bill the refill to this one. See StyleCacheCollection.
[Collection(Styling.StyleCacheCollection.Name)]
public class PopupAllocationTests
{
    private static IWidget Screen() => new ZStack([
        new Container(Axis.Vertical, [
            new TextBlock("header"),
            new TextArea(Enumerable.Range(0, 30).Select(i => $"select column{i} from table{i}").ToArray())
                { FocusKey = "editor", HasFocus = true, CursorRow = 3, CursorCol = 8, LineNumbers = true },
        ]),
        new Popup(new BorderBox(body: new ListWidget(["alpha", "beta", "gamma", "delta"], 1)), "editor")
        {
            AnchorText = (3, 7),
            AnchorCol = -1,
            ChildWidth = 14,
            ChildHeight = 6,
        },
    ]);

    private static long AllocatedPerCall(Action action, int warmup = 30, int iterations = 100)
    {
        for (int i = 0; i < warmup; i++) action();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++) action();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }

    [Fact]
    public void ResolveInto_WithAKeyedPopup_AllocatesNothingOnceWarm()
    {
        // The key index and the deferred list are kept on the layout; a frame refills them.
        var root = Screen();
        var buf = new ResolvedLayout();

        long perCall = AllocatedPerCall(() => LayoutEngine.ResolveInto(buf, root, 80, 24));

        Assert.True(perCall <= 256, $"{perCall} bytes per layout, budget 256 ");
    }

    private static long Frame(IWidget root)
    {
        var buf = new ResolvedLayout();
        LayoutEngine.ResolveInto(buf, root, 80, 24);
        var ctx = new RenderContext(new Region(0, 0, 80, 24), Theme.Dark, ColorProfile.TrueColor, buf);
        root.Render(ctx);
        ctx.ToAnsiFrame();

        return AllocatedPerCall(() =>
        {
            LayoutEngine.ResolveInto(buf, root, 80, 24);
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, buf);
            root.Render(ctx);
            ctx.ToAnsiFrame();
        });
    }

    [Fact]
    public void AFrameWithAnOpenPopup_CostsLittleMoreThanTheSameFrameWithout()
    {
        // The popup redraws every frame (it is never replayed from the cache), so its cost
        // is its own cells: the fill, the border and four list rows (measured: 320 bytes). Nothing per frame for
        // finding the anchor or placing it.
        var withPopup = Screen();
        var without = new ZStack([((ZStack)withPopup).Layers[0]]);

        long baseline = Frame(without), popup = Frame(withPopup);

        Assert.True(popup <= baseline + POPUP_SLACK,
            $"{popup} bytes per frame with a popup, {baseline} without; allowed {POPUP_SLACK} more");
    }

    private const long POPUP_SLACK = 768;
}
