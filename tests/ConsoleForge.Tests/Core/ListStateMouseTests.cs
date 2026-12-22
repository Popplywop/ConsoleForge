using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

/// <summary><see cref="ListState.HandleMouse"/> and <see cref="ListState.RowAt"/>.</summary>
public class ListStateMouseTests
{
    private static readonly Region Where = new(5, 2, 20, 4);

    private static MouseMsg Press(int col, int row) => new(MouseButton.Left, MouseAction.Press, col, row);

    [Fact]
    public void A_click_selects_the_row_it_lands_on()
    {
        var s = new ListState(10, viewportHeight: 4).HandleMouse(Press(6, 4), Where);
        Assert.Equal(2, s.SelectedIndex);
    }

    [Fact]
    public void A_click_counts_from_the_scroll_offset()
    {
        var s = new ListState(10, selectedIndex: 5, scrollOffset: 3, viewportHeight: 4);
        Assert.Equal(3, s.ScrollOffset);
        Assert.Equal(3 + 1, s.HandleMouse(Press(5, 3), Where).SelectedIndex);
        Assert.Equal(3, s.RowAt(Press(5, 2), Where));
    }

    [Fact]
    public void A_click_below_the_last_item_or_outside_the_region_changes_nothing()
    {
        var s = new ListState(2, viewportHeight: 4);
        Assert.Same(s, s.HandleMouse(Press(6, 5), Where));   // row 3 of a 2-item list
        Assert.Same(s, s.HandleMouse(Press(4, 2), Where));   // left of the region
        Assert.Same(s, s.HandleMouse(Press(25, 2), Where));  // right of it
        Assert.Same(s, s.HandleMouse(Press(6, 1), Where));   // above it
        Assert.Same(s, s.HandleMouse(Press(6, 6), Where));   // below it
        Assert.Null(s.RowAt(Press(6, 5), Where));
    }

    [Fact]
    public void Only_a_left_press_picks()
    {
        var s = new ListState(10, viewportHeight: 4);
        Assert.Same(s, s.HandleMouse(new MouseMsg(MouseButton.Left, MouseAction.Release, 6, 4), Where));
        Assert.Same(s, s.HandleMouse(new MouseMsg(MouseButton.Right, MouseAction.Press, 6, 4), Where));
        Assert.Same(s, s.HandleMouse(new MouseMsg(MouseButton.None, MouseAction.Move, 6, 4), Where));
        Assert.Null(s.RowAt(new MouseMsg(MouseButton.Right, MouseAction.Press, 6, 4), Where));
    }

    [Fact]
    public void Clicking_the_selected_row_returns_the_same_state_but_RowAt_still_reports_it()
    {
        var s = new ListState(10, selectedIndex: 2, viewportHeight: 4);
        Assert.Same(s, s.HandleMouse(Press(6, 4), Where));
        Assert.Equal(2, s.RowAt(Press(6, 4), Where));
    }

    [Fact]
    public void The_wheel_moves_the_selection_and_the_view_follows()
    {
        var s = new ListState(20, viewportHeight: 4);
        var down = s.HandleMouse(new MouseMsg(MouseButton.ScrollDown, MouseAction.Press, 6, 3), Where);
        Assert.Equal(ListState.WheelRows, down.SelectedIndex);
        Assert.Equal(0, down.ScrollOffset);

        var further = down.HandleMouse(new MouseMsg(MouseButton.ScrollDown, MouseAction.Press, 6, 3), Where);
        Assert.Equal(6, further.SelectedIndex);
        Assert.Equal(3, further.ScrollOffset);

        var back = further.HandleMouse(new MouseMsg(MouseButton.ScrollUp, MouseAction.Press, 6, 3), Where);
        Assert.Equal(3, back.SelectedIndex);
    }

    [Fact]
    public void The_wheel_stops_at_the_ends_and_is_ignored_off_the_list()
    {
        var s = new ListState(5, viewportHeight: 4);
        Assert.Same(s, s.HandleMouse(new MouseMsg(MouseButton.ScrollUp, MouseAction.Press, 6, 3), Where));
        Assert.Equal(4, s.HandleMouse(new MouseMsg(MouseButton.ScrollDown, MouseAction.Press, 6, 3), Where)
            .HandleMouse(new MouseMsg(MouseButton.ScrollDown, MouseAction.Press, 6, 3), Where).SelectedIndex);
        Assert.Same(s, s.HandleMouse(new MouseMsg(MouseButton.ScrollDown, MouseAction.Press, 40, 3), Where));
    }

    [Fact]
    public void A_list_in_a_popup_is_hit_and_reported_where_it_is_drawn()
    {
        var list = new List(["alpha", "beta", "gamma", "delta"]) { FocusKey = "completions" };
        var editor = new TextArea { FocusKey = "editor" };
        var popup = new Popup(list) { ChildWidth = 10, ChildHeight = 4 };
        var root = new ZStack([editor, popup]);
        var layout = LayoutEngine.Resolve(root, 40, 12);

        var region = layout.GetRegion(list)!.Value;
        // Each row of the popup resolves to the list rather than the editor beneath it,
        // and a point outside the popup still reaches the editor.
        for (int row = 0; row < region.Height; row++)
            Assert.Same(list, FocusManager.FindFocusableAt(root, layout, region.Col + 1, region.Row + row));
        Assert.Same(editor, FocusManager.FindFocusableAt(root, layout, region.Col + 20, region.Row));

        var reports = new List<IMsg>();
        new RegionReporter().Report(root, layout, reports.Add);
        var reported = Assert.Single(reports.OfType<RegionChangedMsg>(), m => m.FocusKey == "completions");
        Assert.Equal(region, reported.Region);

        var picked = new ListState(4, viewportHeight: region.Height)
            .HandleMouse(Press(region.Col + 1, region.Row + 2), reported.Region);
        Assert.Equal(2, picked.SelectedIndex);
    }
}
