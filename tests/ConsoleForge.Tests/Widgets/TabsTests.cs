using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;
using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Unit tests for <see cref="Tabs"/>.</summary>
public class TabsTests
{
    // ── Constructor ───────────────────────────────────────────────────────────

    [Fact]
    public void Constructor_ActiveIndex_ClampedToRange()
    {
        var tabs = new Tabs(["A", "B", "C"], activeIndex: 99);
        Assert.Equal(2, tabs.ActiveIndex);
    }

    [Fact]
    public void Constructor_EmptyLabels_ActiveIndexIsZero()
    {
        var tabs = new Tabs([]);
        Assert.Equal(0, tabs.ActiveIndex);
    }

    // ── Key handling ──────────────────────────────────────────────────────────

    [Fact]
    public void Update_RightArrow_AdvancesTab()
    {
        var tabs = new Tabs(["A", "B", "C"], activeIndex: 0);
        var (next, _) = tabs.Update(new KeyMsg(ConsoleKey.RightArrow, null));
        var result = (Tabs)next;

        Assert.Equal(1, result.ActiveIndex);
    }

    [Fact]
    public void Update_RightArrow_AtLast_WrapsToFirst()
    {
        var tabs = new Tabs(["A", "B", "C"], activeIndex: 2);
        var (next, _) = tabs.Update(new KeyMsg(ConsoleKey.RightArrow, null));
        var result = (Tabs)next;

        Assert.Equal(0, result.ActiveIndex);
    }

    [Fact]
    public void Update_LeftArrow_RetreatsTab()
    {
        var tabs = new Tabs(["A", "B", "C"], activeIndex: 2);
        var (next, _) = tabs.Update(new KeyMsg(ConsoleKey.LeftArrow, null));
        var result = (Tabs)next;

        Assert.Equal(1, result.ActiveIndex);
    }

    [Fact]
    public void Update_LeftArrow_AtFirst_WrapsToLast()
    {
        var tabs = new Tabs(["A", "B", "C"], activeIndex: 0);
        var (next, _) = tabs.Update(new KeyMsg(ConsoleKey.LeftArrow, null));
        var result = (Tabs)next;

        Assert.Equal(2, result.ActiveIndex);
    }

    [Fact]
    public void Update_NumberKey_JumpsToTab()
    {
        var tabs = new Tabs(["A", "B", "C"], activeIndex: 0);
        var (next, _) = tabs.Update(new KeyMsg(ConsoleKey.D3, '3'));
        var result = (Tabs)next;

        Assert.Equal(2, result.ActiveIndex); // '3' → index 2
    }

    [Fact]
    public void Update_NumberKey_OutOfRange_ClampsToLastTab()
    {
        var tabs = new Tabs(["A", "B"], activeIndex: 0); // only 2 tabs
        var (next, _) = tabs.Update(new KeyMsg(ConsoleKey.D9, '9'));
        var result = (Tabs)next;

        Assert.Equal(1, result.ActiveIndex); // '9' → clamped to last index
    }

    // ── Render ────────────────────────────────────────────────────────────────

    [Fact]
    public void Render_AllLabelsAppearInTabBar()
    {
        var tabs = new Tabs(["Overview", "Logs", "Settings"]);
        var descriptor = ViewDescriptor.From(tabs, width: 60, height: 10);
        var plain = TestHelpers.StripAnsi(descriptor.Content);

        Assert.Contains("Overview", plain);
        Assert.Contains("Logs",     plain);
        Assert.Contains("Settings", plain);
    }

    [Fact]
    public void Render_SeparatorAppearsBeweenTabs()
    {
        var tabs = new Tabs(["A", "B", "C"]) { Separator = '│' };
        var descriptor = ViewDescriptor.From(tabs, width: 40, height: 5);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.Contains("│", plain);
    }

    [Fact]
    public void Render_NoSeparator_NoBarChar()
    {
        var tabs = new Tabs(["A", "B"]) { Separator = '\0' };
        var descriptor = ViewDescriptor.From(tabs, width: 20, height: 5);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.DoesNotContain("│", plain);
    }

    [Fact]
    public void Render_BodyContentAppearsInBodyArea()
    {
        var body = new TextBlock("BodyContent");
        var tabs = new Tabs(["Tab1", "Tab2"], activeIndex: 0, body: body);
        var descriptor = ViewDescriptor.From(tabs, width: 40, height: 5);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.Contains("BodyContent", plain);
    }

    [Fact]
    public void Render_NullBody_OnlyTabBarDrawn_NoThrow()
    {
        var tabs = new Tabs(["A", "B"]);
        var ex = Record.Exception(() => ViewDescriptor.From(tabs, width: 30, height: 3));
        Assert.Null(ex);
    }

    [Fact]
    public void Render_SingleRow_OnlyTabBar_NoBody()
    {
        var body = new TextBlock("ShouldNotAppear");
        var tabs = new Tabs(["X"], activeIndex: 0, body: body);

        // Height=1 means no room for body
        var descriptor = ViewDescriptor.From(tabs, width: 20, height: 1);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.DoesNotContain("ShouldNotAppear", plain);
    }

    [Fact]
    public void Render_EmptyLabels_DoesNotThrow()
    {
        var tabs = new Tabs([]);
        var ex = Record.Exception(() => ViewDescriptor.From(tabs, width: 30, height: 5));
        Assert.Null(ex);
    }

    [Fact]
    public void Render_BodyInsideBorderBox_RendersCorrectly()
    {
        // Verify Tabs composed inside a BorderBox doesn't blow up
        var tabs = new Tabs(["One", "Two"], body: new TextBlock("content"));
        var box = new BorderBox(title: "Panel", body: tabs);
        var ex = Record.Exception(() => ViewDescriptor.From(box, width: 40, height: 10));
        Assert.Null(ex);
    }
}
/// <summary>
/// <see cref="Tabs"/> as a single-body widget: layout, focus, hit-testing and region
/// reporting must reach the body, and agree with where Render draws it.
/// </summary>
public class TabsBodyLayoutTests
{
    private sealed record RegionProbe : IWidget
    {
        public Style Style => Style.Default;
        public SizeConstraint Width => SizeConstraint.Flex(1);
        public SizeConstraint Height => SizeConstraint.Flex(1);
        public Region? Rendered { get; private set; }
        public void Render(IRenderContext ctx) => Rendered = ctx.Region;
    }

    private static Tabs TabsWith(IWidget body, string? key = "tabs") =>
        new(["One", "Two"], 0, body) { FocusKey = key };

    [Fact]
    public void Body_IsAllocatedBelowTheTabBar()
    {
        var table = new Table([new TableColumn("a", 4)], [["x"]]) { FocusKey = "grid" };
        var root = TabsWith(table);
        var layout = LayoutEngine.Resolve(root, 30, 10);

        Assert.Equal(new Region(0, 1, 30, 9), layout.GetRegion(table));
    }

    [Fact]
    public void KeyedBodyWidgets_AreReportedWithTheirRegion()
    {
        var list = new List(["a", "b"]) { FocusKey = "items" };
        var root = new Container(Axis.Vertical, [
            new TextBlock("header") { Height = SizeConstraint.Fixed(2) },
            TabsWith(list),
        ]);
        var posted = new List<IMsg>();
        new RegionReporter().Report(root, LayoutEngine.Resolve(root, 30, 10), posted.Add);

        Assert.Contains(new RegionChangedMsg("items", new Region(0, 3, 30, 7)), posted.OfType<RegionChangedMsg>());
    }

    [Fact]
    public void BodyFocusables_FollowTheTabsInFocusOrder()
    {
        var input = new TextInput { FocusKey = "name" };
        var root = TabsWith(input);

        Assert.Equal<string>(["tabs", "name"], FocusManager.CollectFocusKeys(root));
    }

    [Fact]
    public void ClickInBody_FocusesTheBodyWidget_ClickOnBarFocusesTabs()
    {
        var input = new TextInput { FocusKey = "name" };
        var root = TabsWith(input);
        var layout = LayoutEngine.Resolve(root, 30, 10);

        Assert.Same(input, FocusManager.FindFocusableAt(root, layout, col: 5, row: 4));
        Assert.Same(root, FocusManager.FindFocusableAt(root, layout, col: 5, row: 0));
    }

    [Fact]
    public void LayoutRegion_EqualsTheRegionRenderDraws()
    {
        var probe = new RegionProbe();
        var root = new Container(Axis.Vertical, [
            new TextBlock("header") { Height = SizeConstraint.Fixed(2) },
            TabsWith(probe),
        ]);
        var layout = LayoutEngine.Resolve(root, 30, 10);
        var ctx = new RenderContext(new Region(0, 0, 30, 10), Theme.Dark, ColorProfile.TrueColor, layout);
        root.Render(ctx);

        Assert.NotNull(probe.Rendered);
        Assert.Equal(layout.GetRegion(probe), probe.Rendered);
    }

    [Fact]
    public void ComputeBodyRegion_IsOneRowShorterAndNeverNegative()
    {
        var tabs = TabsWith(new RegionProbe());

        Assert.Equal(new Region(2, 4, 20, 5), tabs.ComputeBodyRegion(new Region(2, 3, 20, 6)));
        Assert.Equal(new Region(2, 4, 20, 0), tabs.ComputeBodyRegion(new Region(2, 3, 20, 1)));
    }
}
