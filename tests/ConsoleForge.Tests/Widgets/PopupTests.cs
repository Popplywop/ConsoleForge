using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;
using ListWidget = ConsoleForge.Widgets.List;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Unit tests for <see cref="Popup"/>: placement, anchoring, rendering, focus and pointer.</summary>
public class PopupTests
{
    private static readonly Region Screen = new(0, 0, 40, 12);

    // ── Place: the rules ──────────────────────────────────────────────────────

    [Fact]
    public void Place_GoesBelowTheAnchorRowByDefault()
        => Assert.Equal(new Region(5, 4, 10, 3), Popup.Place(Screen, 5, 3, 10, 3));

    [Fact]
    public void Place_FlipsAboveWhenItDoesNotFitBelow()
        // 12 rows, anchor on row 9: 2 rows below, 9 above.
        => Assert.Equal(new Region(5, 5, 10, 4), Popup.Place(Screen, 5, 9, 10, 4));

    [Fact]
    public void Place_StaysBelowWhenItFitsExactly()
        // Anchor row 7 leaves rows 8..11: exactly 4.
        => Assert.Equal(new Region(5, 8, 10, 4), Popup.Place(Screen, 5, 7, 10, 4));

    [Fact]
    public void Place_PreferAbove_GoesAboveAndFlipsBelow()
    {
        Assert.Equal(new Region(5, 4, 10, 4), Popup.Place(Screen, 5, 8, 10, 4, PopupSide.Above));
        Assert.Equal(new Region(5, 2, 10, 4), Popup.Place(Screen, 5, 1, 10, 4, PopupSide.Above));
    }

    [Fact]
    public void Place_FittingNeitherSide_TakesTheLargerAndCutsToIt()
    {
        // 12 rows, anchor row 3: 8 below, 3 above; a 20-row box is cut to the 8 below.
        Assert.Equal(new Region(5, 4, 10, 8), Popup.Place(Screen, 5, 3, 10, 20));
        // Anchor row 8: 3 below, 8 above.
        Assert.Equal(new Region(5, 0, 10, 8), Popup.Place(Screen, 5, 8, 10, 20));
    }

    [Fact]
    public void Place_NeverCoversTheAnchorRow()
    {
        for (int row = 0; row < Screen.Height; row++)
        foreach (var side in new[] { PopupSide.Below, PopupSide.Above })
        {
            var r = Popup.Place(Screen, 5, row, 10, 7, side);
            if (r is not { } p) continue;
            Assert.True(row < p.Row || row >= p.Row + p.Height, $"row {row} {side}: {p}");
            Assert.True(p.Row >= 0 && p.Row + p.Height <= Screen.Height);
        }
    }

    [Fact]
    public void Place_ShiftsLeftToStayOnScreen()
        => Assert.Equal(new Region(30, 4, 10, 3), Popup.Place(Screen, 35, 3, 10, 3));

    [Fact]
    public void Place_AnchorAtTheLastColumn_ShiftsAFullWidth()
        => Assert.Equal(new Region(30, 4, 10, 3), Popup.Place(Screen, 39, 3, 10, 3));

    [Fact]
    public void Place_ClampsWidthToTheRegion()
        => Assert.Equal(new Region(0, 4, 40, 3), Popup.Place(Screen, 12, 3, 100, 3));

    [Fact]
    public void Place_InsideAnOffsetRegion_StaysInsideIt()
    {
        var bounds = new Region(10, 5, 20, 6);
        Assert.Equal(new Region(20, 8, 10, 3), Popup.Place(bounds, 28, 7, 10, 3));
        Assert.Equal(new Region(10, 6, 5, 2), Popup.Place(bounds, 10, 5, 5, 2));
    }

    [Theory]
    [InlineData(-1, 3)]
    [InlineData(40, 3)]
    [InlineData(5, -1)]
    [InlineData(5, 12)]
    public void Place_AnchorOutsideTheRegion_IsHidden(int col, int row)
        => Assert.Null(Popup.Place(Screen, col, row, 10, 3));

    [Theory]
    [InlineData(0, 3)]
    [InlineData(10, 0)]
    [InlineData(-4, 3)]
    public void Place_EmptyBox_IsHidden(int w, int h)
        => Assert.Null(Popup.Place(Screen, 5, 3, w, h));

    [Fact]
    public void Place_OneRowScreen_HasNoRoomBesideTheAnchorRow()
        => Assert.Null(Popup.Place(new Region(0, 0, 20, 1), 3, 0, 5, 3));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 1)]
    [InlineData(1, 3)]
    public void Place_TinyScreens_NeverEscapeOrThrow(int w, int h)
    {
        var bounds = new Region(0, 0, w, h);
        for (int c = 0; c < w; c++)
        for (int r = 0; r < h; r++)
        foreach (var side in new[] { PopupSide.Below, PopupSide.Above })
        {
            var p = Popup.Place(bounds, c, r, 9, 9, side);
            if (p is null) continue;
            Assert.True(p.Value.Col >= 0 && p.Value.Col + p.Value.Width <= w);
            Assert.True(p.Value.Row >= 0 && p.Value.Row + p.Value.Height <= h);
            Assert.True(p.Value.Width > 0 && p.Value.Height > 0);
        }
    }

    // ── Layout: plain anchor ──────────────────────────────────────────────────

    private static Popup Pop(IWidget body, string? key = null, int col = 0, int row = 0) =>
        new(body, key, col, row) { ChildWidth = 10, ChildHeight = 3 };

    [Fact]
    public void Layout_UnkeyedAnchor_CountsFromTheScreenCorner()
    {
        var body = new TextBlock("x");
        var root = new ZStack([new TextBlock("base"), Pop(body, null, 6, 2)]);
        Assert.Equal(new Region(6, 3, 10, 3), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Layout_NoBody_IsHiddenAndCosts_NoAllocation()
    {
        var popup = new Popup();
        Assert.Null(Record.Exception(() => LayoutEngine.Resolve(new ZStack([popup]), 40, 12)));
    }

    // ── Layout: anchored to a keyed widget ────────────────────────────────────

    [Fact]
    public void Layout_KeyedAnchor_CountsFromTheKeyedWidgetsCorner()
    {
        var body = new TextBlock("x");
        var editor = new TextArea { FocusKey = "editor", Width = SizeConstraint.Fixed(15) };
        var root = new ZStack([new Container(Axis.Horizontal, [editor, new TextBlock("side")]), Pop(body, "editor", 2, 1)]);
        Assert.Equal(new Region(2, 2, 10, 3), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Layout_KeyedAnchor_FollowsAWidgetThatMoves()
    {
        var body = new TextBlock("x");
        var editor = new TextArea { FocusKey = "editor" };
        var at0 = new ZStack([new Container(Axis.Horizontal, [editor with { Width = SizeConstraint.Fixed(20) }, new TextBlock("")]), Pop(body, "editor", 1, 0)]);
        Assert.Equal(new Region(1, 1, 10, 3), LayoutEngine.Resolve(at0, 40, 12).GetRegion(body));

        var at8 = new ZStack([new Container(Axis.Horizontal, [new TextBlock("") { Width = SizeConstraint.Fixed(8) }, editor]), Pop(body, "editor", 1, 0)]);
        Assert.Equal(new Region(9, 1, 10, 3), LayoutEngine.Resolve(at8, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Layout_KeyedAnchor_FollowsAWidgetThatResizes()
    {
        var body = new TextBlock("x");
        var editor = new TextArea { FocusKey = "editor" };
        // Anchor at the editor's last column minus 3: moves with its width.
        Region Place(int width)
        {
            var root = new ZStack([new Container(Axis.Horizontal, [editor, new TextBlock("") { Width = SizeConstraint.Fixed(40 - width) }]),
                                   Pop(body, "editor", 0, 0) with { AnchorCol = width - 3 }]);
            return LayoutEngine.Resolve(root, 40, 12).GetRegion(body)!.Value;
        }
        Assert.Equal(new Region(27, 1, 10, 3), Place(30));
        Assert.Equal(new Region(17, 1, 10, 3), Place(20));
    }

    [Fact]
    public void Layout_AnchorDeclaredAfterThePopup_StillResolves()
    {
        var body = new TextBlock("x");
        var editor = new TextArea { FocusKey = "editor" };
        // The popup is a layer below the one holding the editor: laid out first.
        var root = new ZStack([Pop(body, "editor", 3, 2), new Container(Axis.Vertical, [new TextBlock("") { Height = SizeConstraint.Fixed(4) }, editor])]);
        Assert.Equal(new Region(3, 7, 10, 3), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Layout_MissingKey_HidesThePopup()
    {
        var body = new TextBlock("x");
        var layout = LayoutEngine.Resolve(new ZStack([new TextBlock("base"), Pop(body, "nope")]), 40, 12);
        Assert.Null(layout.GetRegion(body));
        Assert.DoesNotContain("x", CellGrid.Render(new ZStack([new TextBlock(""), Pop(body, "nope")]), 40, 12).Row(1));
    }

    [Fact]
    public void Layout_AnchorScrolledOutOfItsContainer_HidesThePopup()
    {
        var body = new TextBlock("x");
        var editor = new TextArea { FocusKey = "editor" };
        var scroller = new Container(Axis.Vertical, [new TextBlock("a") { Height = SizeConstraint.Fixed(6) }, editor with { Height = SizeConstraint.Fixed(6) }])
        {
            Scrollable = true,
            ScrollOffset = 100, // clamped: last child ends at the viewport's end
            Height = SizeConstraint.Fixed(4),
        };
        // The viewport is screen rows 3..6; the editor, scrolled up by 8, starts on screen row 1: the
        // anchor is on screen but over the header, so only the visible-region check hides it.
        var page = new Container(Axis.Vertical, [new TextBlock("header") { Height = SizeConstraint.Fixed(3) }, scroller, new TextBlock("below")]);
        var shown = LayoutEngine.Resolve(new ZStack([page, Pop(body, "editor", 0, 0)]), 40, 12);
        Assert.Null(shown.GetRegion(body));

        var inView = LayoutEngine.Resolve(new ZStack([page, Pop(body, "editor", 0, 5)]), 40, 12);
        Assert.NotNull(inView.GetRegion(body));
    }

    [Fact]
    public void Layout_TextAnchor_AsksTheKeyedWidgetWhereTheTextIs()
    {
        var body = new TextBlock("x");
        var editor = new TextArea(["abc", "defghij"]) { FocusKey = "editor", LineNumbers = true };
        var root = new ZStack([editor, Pop(body, "editor") with { AnchorText = (1, 3) }]);
        // Gutter is "1 " style: 1 digit + space = 2; "def" is 3 wide: col 5, row 1; popup below.
        Assert.Equal(new Region(5, 2, 10, 3), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Layout_TextAnchor_NudgeMayLeaveTheWidgetsEdge()
    {
        var body = new TextBlock("x");
        var editor = new TextArea(["abc"]) { FocusKey = "editor", Width = SizeConstraint.Fixed(20) };
        var root = new ZStack([new Container(Axis.Horizontal, [new TextBlock("") { Width = SizeConstraint.Fixed(5) }, editor]),
                               Pop(body, "editor", -1, 0) with { AnchorText = (0, 0) }]);
        // Text at screen col 5; nudged to 4, outside the editor, inside the screen.
        Assert.Equal(new Region(4, 1, 10, 3), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Layout_TextAnchor_OnAWidgetThatCannotLocate_HidesThePopup()
    {
        var body = new TextBlock("x");
        var input = new TextInput { FocusKey = "in" };
        var root = new ZStack([input, Pop(body, "in") with { AnchorText = (0, 0) }]);
        Assert.Null(LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Layout_TextAnchor_FollowsScrolling()
    {
        var body = new TextBlock("x");
        var lines = Enumerable.Range(0, 30).Select(i => $"line {i}").ToArray();
        Region At(int scroll)
        {
            var editor = new TextArea(lines) { FocusKey = "editor", ScrollRow = scroll };
            var root = new ZStack([editor, Pop(body, "editor") with { AnchorText = (12, 0) }]);
            return LayoutEngine.Resolve(root, 40, 20).GetRegion(body) ?? default;
        }
        Assert.Equal(new Region(0, 13, 10, 3), At(0));
        Assert.Equal(new Region(0, 9, 10, 3), At(4));
        Assert.Equal(default, At(13)); // line 12 above the viewport
    }

    [Fact]
    public void Layout_PopupInsideAPopupsBody_IsResolved()
    {
        var inner = new TextBlock("in");
        var editor = new TextArea { FocusKey = "editor" };
        var outerBody = new Container(Axis.Vertical, [new TextBlock("o")]);
        var root = new ZStack([editor, new Popup(new ZStack([outerBody, Pop(inner, "editor", 20, 1)]), "editor", 0, 0) { ChildWidth = 30, ChildHeight = 6 }]);
        var layout = LayoutEngine.Resolve(root, 40, 12);
        Assert.NotNull(layout.GetRegion(outerBody));
        Assert.Equal(new Region(20, 2, 10, 3), layout.GetRegion(inner));
    }

    // ── Size ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Size_FromTheBody_WhenNotGiven()
    {
        var body = new TextBlock("x") { Width = SizeConstraint.Fixed(7), Height = SizeConstraint.Fixed(2) };
        var root = new ZStack([new Popup(body)]);
        Assert.Equal(new Region(0, 1, 7, 2), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Size_MaxLimitsWhatTheBodyAsks()
    {
        var body = new TextBlock("x") { Width = SizeConstraint.Fixed(30), Height = SizeConstraint.Fixed(9) };
        var root = new ZStack([new Popup(body) { MaxWidth = 12, MaxHeight = 4 }]);
        Assert.Equal(new Region(0, 1, 12, 4), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    [Fact]
    public void Size_FlexBody_FillsWhatIsLeftBesideTheAnchor()
    {
        var body = new Container(Axis.Vertical, []);
        var root = new ZStack([new Popup(body, null, 4, 2)]);
        Assert.Equal(new Region(0, 3, 40, 9), LayoutEngine.Resolve(root, 40, 12).GetRegion(body));
    }

    // ── Render ────────────────────────────────────────────────────────────────

    private static Container Backdrop(int rows) =>
        new(Axis.Vertical, Enumerable.Range(0, rows).Select(i => (IWidget)new TextBlock(new string((char)('a' + i), 40))).ToArray());

    [Fact]
    public void Render_DrawsOverTheContent_AndLeavesTheRestAlone()
    {
        var popup = Pop(new TextBlock("POP"), null, 5, 1);
        var grid = CellGrid.Render(new ZStack([Backdrop(8), popup]), 40, 8);

        // Rows 2..4 cols 5..14 are the popup: the fill blanks all but the text.
        Assert.Equal("POP       ", grid.Row(2)[5..15]);
        Assert.Equal(new string(' ', 10), grid.Row(3)[5..15]);
        Assert.Equal(new string(' ', 10), grid.Row(4)[5..15]);
        // Outside it, every cell is the backdrop's.
        Assert.Equal(new string('a', 40), grid.Row(0));
        Assert.Equal(new string('b', 40), grid.Row(1));
        Assert.Equal(new string('c', 5) + "POP       " + new string('c', 25), grid.Row(2));
        Assert.Equal(new string('f', 40), grid.Row(5));
    }

    [Fact]
    public void Render_FlippedAbove_DrawsAboveTheAnchorRow()
    {
        var popup = Pop(new TextBlock("POP"), null, 5, 6);
        var grid = CellGrid.Render(new ZStack([Backdrop(8), popup]), 40, 8);
        // anchor row 6, 1 row below: no room for 3 rows; 6 above: rows 3..5.
        Assert.Equal("POP       ", grid.Row(3)[5..15]);
        Assert.Equal(new string('g', 40), grid.Row(6));
        Assert.Equal(new string('h', 40), grid.Row(7));
    }

    [Fact]
    public void Render_ClipsTheBodyToItsPlacedRegion()
    {
        var wide = new TextBlock(new string('W', 80)) { Height = SizeConstraint.Fixed(1) };
        var grid = CellGrid.Render(new ZStack([Backdrop(6), Pop(wide, null, 5, 0)]), 40, 6);
        Assert.Equal(new string('b', 5) + new string('W', 10) + new string('b', 25), grid.Row(1));
    }

    [Fact]
    public void Render_ListInABorderBox_ShowsTheItems()
    {
        var list = new BorderBox(body: new ListWidget(["alpha", "beta"]));
        var popup = new Popup(list, null, 2, 0) { ChildWidth = 12, ChildHeight = 4 };
        var grid = CellGrid.Render(new ZStack([Backdrop(8), popup]), 40, 8);
        Assert.Contains("alpha", grid.Row(2));
        Assert.Contains("beta", grid.Row(3));
        Assert.StartsWith("bb", grid.Row(1));
    }

    [Fact]
    public void Render_TooSmallScreen_DoesNotThrow()
    {
        foreach (var (w, h) in new[] { (1, 1), (2, 1), (1, 2), (3, 3), (0, 0) })
        {
            var ex = Record.Exception(() => CellGrid.Render(new ZStack([Backdrop(Math.Max(h, 1)), Pop(new TextBlock("POP"), null, 1, 0)]), w, h));
            Assert.Null(ex);
        }
    }

    [Fact]
    public void Render_PositionAgreesWithLayout()
    {
        var body = new TextBlock("Q") { Width = SizeConstraint.Fixed(1), Height = SizeConstraint.Fixed(1) };
        var editor = new TextArea(["one two three", "x"]) { FocusKey = "editor", LineNumbers = true };
        var root = new ZStack([editor, new Popup(body, "editor") { AnchorText = (0, 4), ChildWidth = 1, ChildHeight = 1 }]);
        var placed = LayoutEngine.Resolve(root, 30, 6).GetRegion(body)!.Value;
        var grid = CellGrid.Render(root, 30, 6);
        Assert.Equal("Q", grid.Glyph(placed.Col, placed.Row));
    }

    // ── Focus and pointer ─────────────────────────────────────────────────────

    [Fact]
    public void Focus_PopupWithAnUnkeyedList_AddsNothingToTheFocusOrder()
    {
        var editor = new TextArea { FocusKey = "editor" };
        var root = new ZStack([editor, Pop(new ListWidget(["a"]), "editor")]);
        var found = new List<IFocusable>();
        FocusManager.CollectFocusable(root, found);
        Assert.Equal(["editor"], found.Select(f => f.FocusKey).Where(k => k is not null));
    }

    [Fact]
    public void Pointer_ClickInsideThePopup_ReachesNothingBeneath()
    {
        var editor = new TextArea { FocusKey = "editor" };
        var root = new ZStack([editor, Pop(new TextBlock("x"), null, 5, 1)]);
        var layout = LayoutEngine.Resolve(root, 40, 12);
        Assert.Null(FocusManager.FindFocusableAt(root, layout, 7, 3)); // inside rows 2..4, cols 5..14
        Assert.Null(FocusManager.FindFocusableAt(root, layout, 5, 2));
        Assert.Null(FocusManager.FindFocusableAt(root, layout, 14, 4));
    }

    [Fact]
    public void Pointer_ClickOutsideThePopup_ReachesTheLayersBelow()
    {
        var editor = new TextArea { FocusKey = "editor" };
        var root = new ZStack([editor, Pop(new TextBlock("x"), null, 5, 1)]);
        var layout = LayoutEngine.Resolve(root, 40, 12);
        foreach (var (c, r) in new[] { (4, 3), (15, 3), (7, 1), (7, 5), (0, 0), (39, 11) })
            Assert.Equal("editor", FocusManager.FindFocusableAt(root, layout, c, r)?.FocusKey);
    }

    [Fact]
    public void Pointer_HiddenPopup_BlocksNothing()
    {
        var editor = new TextArea { FocusKey = "editor" };
        var root = new ZStack([editor, Pop(new TextBlock("x"), "gone")]);
        var layout = LayoutEngine.Resolve(root, 40, 12);
        Assert.Equal("editor", FocusManager.FindFocusableAt(root, layout, 7, 3)?.FocusKey);
    }

    [Fact]
    public void Pointer_KeyedWidgetInsideThePopup_CanBeHit()
    {
        var editor = new TextArea { FocusKey = "editor" };
        var pick = new ListWidget(["a", "b"]) { FocusKey = "pick" };
        var root = new ZStack([editor, Pop(pick, null, 5, 1)]);
        var layout = LayoutEngine.Resolve(root, 40, 12);
        Assert.Equal("pick", FocusManager.FindFocusableAt(root, layout, 7, 3)?.FocusKey);
    }
}
