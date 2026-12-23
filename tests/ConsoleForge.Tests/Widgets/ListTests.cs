using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Core;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Unit tests for <see cref="List"/>.</summary>
public class ListTests
{
    [Fact]
    public void Constructor_FromState_ShowsItsSelectionAndScroll()
    {
        string[] items = ["a", "b", "c", "d", "e"];
        var state = new ListState(items.Length, viewportHeight: 2).MoveTo(4);

        var list = new List(items, state);

        Assert.Equal(items, list.Items);
        Assert.Equal(4, list.SelectedIndex);
        Assert.Equal(state.ScrollOffset, list.ScrollOffset);
        Assert.Equal(3, list.ScrollOffset);
    }

    // ── Constructor ───────────────────────────────────────────────────────────

    [Fact]
    public void Constructor_SelectedIndex_ClampedToLastItem()
    {
        var list = new List(["a", "b", "c"], selectedIndex: 99);
        Assert.Equal(2, list.SelectedIndex);
    }

    [Fact]
    public void Constructor_NegativeSelectedIndex_MarksNoRow()
    {
        Assert.Equal(-1, new List(["a", "b"], selectedIndex: -1).SelectedIndex);
        Assert.Equal(-1, new List(["a", "b"], selectedIndex: -7).SelectedIndex);
        Assert.Equal(-1, new List(["a", "b"], new ListState(2, -1)).SelectedIndex);
    }

    [Fact]
    public void ComputeScrollOffset_WithNoRow_LeavesTheOffset()
    {
        Assert.Equal(3, List.ComputeScrollOffset(-1, 5, 3));
    }

    [Fact]
    public void NoRow_EnterDoesNothing_AndDownMarksTheFirstRow()
    {
        var list = new List(["a", "b"], selectedIndex: -1);
        var (same, cmd) = list.Update(new KeyMsg(ConsoleKey.Enter, null));
        Assert.Same(list, same);
        Assert.Null(cmd);

        var (next, _) = list.Update(new KeyMsg(ConsoleKey.DownArrow, null));
        Assert.Equal(0, ((List)next).SelectedIndex);
    }

    [Fact]
    public void Constructor_EmptyItems_SelectedIndexIsZero()
    {
        var list = new List([]);
        Assert.Equal(0, list.SelectedIndex);
    }

    // ── DownArrow ─────────────────────────────────────────────────────────────

    [Fact]
    public void Update_DownArrow_IncrementsSelection()
    {
        var list = new List(["a", "b", "c"], selectedIndex: 0);
        var (next, _) = list.Update(new KeyMsg(ConsoleKey.DownArrow, null));
        var result = (List)next;

        Assert.Equal(1, result.SelectedIndex);
    }

    [Fact]
    public void Update_DownArrow_AtLastItem_DoesNotExceedBound()
    {
        var list = new List(["a", "b", "c"], selectedIndex: 2);
        var (next, _) = list.Update(new KeyMsg(ConsoleKey.DownArrow, null));
        var result = (List)next;

        Assert.Equal(2, result.SelectedIndex); // stays at 2
    }

    // ── UpArrow ───────────────────────────────────────────────────────────────

    [Fact]
    public void Update_UpArrow_DecrementsSelection()
    {
        var list = new List(["a", "b", "c"], selectedIndex: 2);
        var (next, _) = list.Update(new KeyMsg(ConsoleKey.UpArrow, null));
        var result = (List)next;

        Assert.Equal(1, result.SelectedIndex);
    }

    [Fact]
    public void Update_UpArrow_AtFirstItem_StaysAtZero()
    {
        var list = new List(["a", "b", "c"], selectedIndex: 0);
        var (next, _) = list.Update(new KeyMsg(ConsoleKey.UpArrow, null));
        var result = (List)next;

        Assert.Equal(0, result.SelectedIndex);
    }

    // ── Enter ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Update_Enter_DispatchesListItemSelectedMsg()
    {
        var list = new List(["alpha", "beta", "gamma"], selectedIndex: 1);
        var (next, cmd) = list.Update(new KeyMsg(ConsoleKey.Enter, null));
        var result = (List)next;

        Assert.Equal(1, result.SelectedIndex);
        Assert.Equal("beta", result.Items[result.SelectedIndex]);
        Assert.NotNull(cmd);
    }

    [Fact]
    public void Update_Enter_EmptyList_DoesNothing()
    {
        var list = new List([]);
        var (next, _) = list.Update(new KeyMsg(ConsoleKey.Enter, null));
        var result = (List)next;
        Assert.Empty(result.Items);
    }

    // ── Render ────────────────────────────────────────────────────────────────

    [Fact]
    public void Render_ShowsAllItems()
    {
        var list = new List(["apple", "banana", "cherry"]);
        var descriptor = ViewDescriptor.From(list, width: 30, height: 10);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.Contains("apple",  plain);
        Assert.Contains("banana", plain);
        Assert.Contains("cherry", plain);
    }

    [Fact]
    public void Render_EmptyList_DoesNotThrow()
    {
        var list = new List([]);
        var ex = Record.Exception(() => ViewDescriptor.From(list, width: 30, height: 10));
        Assert.Null(ex);
    }

    [Fact]
    public void Render_ItemsClippedToHeight()
    {
        // 10 items in a 3-row region → only first 3 should appear
        var items = Enumerable.Range(1, 10).Select(i => $"item{i}").ToArray();
        var list = new List(items);
        var descriptor = ViewDescriptor.From(list, width: 20, height: 3);

        // item4+ must not appear
        Assert.DoesNotContain("item4",  descriptor.Content);
        Assert.DoesNotContain("item10", descriptor.Content);
    }

    [Fact]
    public void Render_SelectedItem_AppearsInOutput()
    {
        var list = new List(["first", "second", "third"], selectedIndex: 1);
        var descriptor = ViewDescriptor.From(list, width: 20, height: 10);
        Assert.Contains("second", TestHelpers.StripAnsi(descriptor.Content));
    }

    // ── Scroll offset past the end ────────────────────────────────────────────

    [Fact]
    public void ScrollOffsetPastTheEnd_ShowsTheLastPage()
    {
        // A list filtered down under its offset drew no rows at all.
        var list = new List(["a", "b", "c", "d", "e"], scrollOffset: 9) { Height = SizeConstraint.Fixed(3) };
        var sim = new ConsoleForge.Tests.Rendering.TerminalSim(6, 3);
        sim.Apply(new Renderer().Render(list, 6, 3, Theme.Dark, ColorProfile.TrueColor).Content);
        Assert.Equal([" c", " d", " e"], sim.Lines.Select(l => l.TrimEnd()));
    }
}