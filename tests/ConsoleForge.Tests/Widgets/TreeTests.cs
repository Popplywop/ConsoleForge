using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

public class TreeTests
{
    private static TreeNode Leaf(string id, string? detail = null) => new(id, id) { Detail = detail };
    private static TreeNode Branch(string id, params TreeNode[] kids) => new(id, id) { Children = kids };

    private static ScreenSnapshot Draw(IWidget widget, int width, int height)
    {
        var terminal = new VirtualTerminal(width, height);
        var renderer = new Renderer();
        renderer.Render(widget, width, height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return terminal.Snapshot();
    }

    private static string Row(ScreenSnapshot s, int row, int width) =>
        string.Concat(Enumerable.Range(0, width).Select(c => s[row, c].Grapheme ?? " ")).TrimEnd();

    private static string[] Lines(IWidget w, int width, int height) =>
        [.. Enumerable.Range(0, height).Select(r => Row(Draw(w, width, height), r, width))];

    private static readonly IReadOnlyList<TreeNode> Sample =
    [
        Branch("srv", Branch("db1", Leaf("t1"), Leaf("t2")), new TreeNode("db2", "db2") { HasChildren = true }),
        Leaf("srv2"),
    ];

    [Fact]
    public void Draws_glyphs_and_guides()
    {
        var state = new TreeState(["srv", "db1"]);
        Assert.Equal(
        [
            " ▾ srv",
            " ├─▾ db1",
            " │ ├─  t1",
            " │ └─  t2",
            " └─▸ db2",
            "   srv2",
        ], Lines(new Tree(Sample, state), 20, 6));
    }

    [Fact]
    public void Closed_nodes_show_the_collapsed_glyph_and_hide_children()
        => Assert.Equal(new[] { " ▸ srv", "   srv2", "", "" }, Lines(new Tree(Sample), 12, 4));

    [Fact]
    public void Guides_can_be_replaced_by_indentation()
    {
        var state = new TreeState(["srv", "db1"]);
        Assert.Equal(
        [
            " ▾ srv",
            "   ▾ db1",
            "       t1",
        ], Lines(new Tree(Sample, state) { Guides = false }, 20, 3));
    }

    [Fact]
    public void Icon_is_drawn_between_glyph_and_label()
    {
        IReadOnlyList<TreeNode> roots = [new TreeNode("a", "tables") { Icon = "▤", Children = [new TreeNode("b", "dbo.Orders") { Icon = "#" }] }];
        Assert.Equal([" ▾ ▤ tables", " └─  # dbo.Orders"], Lines(new Tree(roots, new TreeState(["a"])), 24, 2));
    }

    [Fact]
    public void Detail_is_right_aligned()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("scan", "34.2%"), Leaf("seek", "1%")];
        var lines = Lines(new Tree(roots), 20, 2);
        Assert.Equal(20 - 1, lines[0].Length);                 // flush with the right padding
        Assert.EndsWith("34.2%", lines[0]);
        Assert.EndsWith("1%", lines[1]);
        Assert.Equal(19, lines[1].Length);
    }

    [Fact]
    public void Long_label_is_cut_with_an_ellipsis_and_the_detail_survives()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("a-very-long-node-name", "99%")];
        var line = Lines(new Tree(roots), 16, 1)[0];
        Assert.Contains("…", line);
        Assert.EndsWith(" 99%", line);
        Assert.True(TextUtils.VisualWidth(line) <= 16);
    }

    [Fact]
    public void Long_label_without_detail_is_cut_at_the_padding()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("abcdefghijklmnop")];
        Assert.Equal("   abcdefgh…", Lines(new Tree(roots), 13, 1)[0]);
    }

    [Fact]
    public void An_oversized_detail_leaves_the_label_what_it_needs_up_to_the_minimum()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("name", "a detail far wider than the row itself")];
        var line = Lines(new Tree(roots), 20, 1)[0];
        Assert.StartsWith("   name ", line);
        Assert.EndsWith("…", line);
        Assert.Equal(19, TextUtils.VisualWidth(line));
    }

    [Fact]
    public void A_narrow_row_cuts_the_label_before_the_detail()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("a-rather-long-operator-name", "121,317")];
        var line = Lines(new Tree(roots), 20, 1)[0];
        Assert.EndsWith(" 121,317", line);   // whole, not "121,3…"
        Assert.Contains("…", line);
        Assert.Equal(19, TextUtils.VisualWidth(line));
    }

    [Fact]
    public void The_detail_is_cut_only_once_the_label_is_down_to_its_minimum()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("a-rather-long-operator-name", "121,317,000,000")];
        var line = Lines(new Tree(roots), 20, 1)[0];
        // 3 columns of padding and glyph, 8 for the label and a gap leave 7 for the detail.
        Assert.Equal("   a-rathe… 121,31…", line);
        Assert.Equal(line.Length, TextUtils.VisualWidth(line));
    }

    [Fact]
    public void MinLabelWidth_is_the_label_floor()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("a-rather-long-operator-name", "121,317,000,000")];
        var line = Lines(new Tree(roots) { MinLabelWidth = 4 }, 20, 1)[0];
        Assert.Equal("   a-r… 121,317,00…", line);
    }

    [Fact]
    public void StyledDetail_colours_its_spans_over_the_detail_style()
    {
        var warn = Style.Default.Foreground(Color.Red);
        IReadOnlyList<TreeNode> roots =
        [
            new TreeNode("a", "scan") { StyledDetail = StyledText.Of("cost ", new StyledSpan("87%", warn)) },
        ];
        var ctx = new WriteRecorder(30, 1);
        new Tree(roots).Render(ctx);

        var span = ctx.Writes.Single(w => w.Text == "87%");
        Assert.Equal(warn.Inherit(Style.Default.Faint(true).Inherit(Theme.Default.BaseStyle)), span.Style);
        Assert.EndsWith("cost 87%", string.Concat(ctx.Writes.OrderBy(w => w.Col).Select(w => w.Text)).TrimEnd());
        Assert.Equal(30 - 1, ctx.Writes.Where(w => w.Text.Trim().Length > 0).Max(w => w.Col + TextUtils.VisualWidth(w.Text)));
    }

    [Fact]
    public void StyledDetail_is_cut_with_an_ellipsis_when_it_cannot_fit()
    {
        IReadOnlyList<TreeNode> roots =
        [
            new TreeNode("a", "a-long-label-name") { StyledDetail = StyledText.Of("121,", new StyledSpan("317,000", Style.Default.Bold(true))) },
        ];
        var line = Lines(new Tree(roots), 20, 1)[0];
        Assert.Equal("   a-long-… 121,31…", line);
    }

    [Fact]
    public void Wide_characters_are_measured_in_columns()
    {
        IReadOnlyList<TreeNode> roots = [Leaf("表表表表表表表表", "表")];
        var line = Lines(new Tree(roots), 18, 1)[0];
        Assert.True(TextUtils.VisualWidth(line) <= 17, line);
        Assert.Contains("…", line);
        Assert.EndsWith("表", line);
    }

    [Fact]
    public void Styled_label_keeps_its_spans_and_is_cut_like_plain()
    {
        var bold = Style.Default.Bold(true);
        IReadOnlyList<TreeNode> roots = [new TreeNode("a", "x") { StyledLabel = StyledText.Of("ab", new StyledSpan("cdefghijkl", bold)) }];
        var screen = Draw(new Tree(roots), 10, 1);
        Assert.Equal("   abcde…", Row(screen, 0, 10));
        Assert.False(screen[0, 4].Style.Attributes.HasFlag(CellAttributes.Bold));   // "b" of the plain span
        Assert.True(screen[0, 5].Style.Attributes.HasFlag(CellAttributes.Bold));
    }

    [Fact]
    public void Selected_row_has_a_background_and_focus_changes_its_colours()
    {
        var state = new TreeState(["srv"], "db1");
        var plain = Draw(new Tree(Sample, state) { FocusKey = "t" }, 14, 3);
        var focused = Draw(new Tree(Sample, state) { FocusKey = "t", HasFocus = true }, 14, 3);
        var keyless = Draw(new Tree(Sample, state), 14, 3); // no focus to lack: full strength

        var inactive = CellColor.FromRgb(0x2A, 0x2A, 0x2A);
        var active = CellColor.FromRgb(0x2E, 0x3B, 0x52);
        Assert.NotEqual(inactive, plain[0, 5].Style.Background);
        Assert.False(plain[1, 5].Style.Attributes.HasFlag(CellAttributes.Inverse));
        Assert.Equal(inactive, plain[1, 5].Style.Background);
        Assert.Equal(inactive, plain[1, 13].Style.Background); // fills edge to edge
        Assert.Equal(active, focused[1, 5].Style.Background);
        Assert.Equal(active, keyless[1, 5].Style.Background);
    }

    [Fact]
    public void Loading_row_shows_under_the_node_being_fetched()
    {
        var (state, load) = new TreeState(["srv"], "db2").HandleKey(new KeyMsg(ConsoleKey.RightArrow, null), Sample);
        Assert.Equal("db2", load);
        var lines = Lines(new Tree(Sample, state), 22, 5);
        Assert.Equal(" ├─▸ db1", lines[1]);
        Assert.Equal(" └─▾ db2", lines[2]);
        Assert.Equal("   └─  loading…", lines[3]);
    }

    [Fact]
    public void Only_the_viewport_is_drawn_from_the_scroll_offset()
    {
        IReadOnlyList<TreeNode> roots = [.. Enumerable.Range(0, 50).Select(i => Leaf($"n{i}"))];
        var state = new TreeState([], "n30").WithViewport(5, roots);
        var lines = Lines(new Tree(roots, state), 10, 5);
        Assert.Equal("   n26", lines[0]);
        Assert.Equal("   n30", lines[4]);
    }

    [Fact]
    public void Selection_is_scrolled_into_view_when_the_state_has_no_viewport()
    {
        IReadOnlyList<TreeNode> roots = [.. Enumerable.Range(0, 50).Select(i => Leaf($"n{i}"))];
        var lines = Lines(new Tree(roots, new TreeState([], "n20")), 10, 5);
        Assert.Equal("   n20", lines[4]);
    }

    [Fact]
    public void Scroll_past_the_end_is_clamped()
    {
        IReadOnlyList<TreeNode> roots = [.. Enumerable.Range(0, 8).Select(i => Leaf($"n{i}"))];
        var state = new TreeState() with { ScrollOffset = 99 };
        Assert.Equal("   n3", Lines(new Tree(roots, state), 10, 5)[0]);
    }

    [Fact]
    public void Deep_nodes_clip_at_the_edge()
    {
        TreeNode node = Leaf("leaf");
        for (int i = 0; i < 30; i++) node = Branch($"b{i}", node);
        var state = new TreeState(Enumerable.Range(0, 30).Select(i => $"b{i}"));
        var lines = Lines(new Tree([node], state), 12, 31);
        Assert.All(lines, l => Assert.True(TextUtils.VisualWidth(l) <= 12));
    }

    [Fact]
    public void Empty_tree_draws_blank_rows()
        => Assert.All(Lines(new Tree([]), 10, 3), l => Assert.Equal("", l));

    [Fact]
    public void Tiny_regions_do_not_throw()
    {
        foreach (var (w, h) in new[] { (1, 1), (2, 1), (3, 2), (4, 4) })
            Draw(new Tree(Sample, new TreeState(["srv", "db1"], "t1")) { HasFocus = true }, w, h);
    }

    // ── Focus and keys ────────────────────────────────────────────────────────

    [Fact]
    public void WithFocus_sets_key_and_focus_and_returns_this_when_unchanged()
    {
        var tree = new Tree(Sample);
        var focused = (Tree)tree.WithFocus("t", true);
        Assert.True(focused.HasFocus);
        Assert.Equal("t", focused.FocusKey);
        Assert.Same(focused, focused.WithFocus("t", true));
    }

    [Fact]
    public void Update_delegates_to_the_state()
    {
        var tree = new Tree(Sample, new TreeState([], "srv"));
        var (next, cmd) = tree.Update(new KeyMsg(ConsoleKey.RightArrow, null));
        Assert.Null(cmd);
        Assert.True(((Tree)next).State.IsExpanded("srv"));

        var (same, none) = tree.Update(new KeyMsg(ConsoleKey.A, 'a'));
        Assert.Same(tree, same);
        Assert.Null(none);
    }

    [Fact]
    public async Task Update_returns_a_command_for_a_lazy_load()
    {
        var tree = new Tree(Sample, new TreeState(["srv"], "db2"));
        var (next, cmd) = tree.Update(new KeyMsg(ConsoleKey.Enter, null));
        Assert.True(((Tree)next).State.IsLoading("db2"));
        Assert.Equal(new TreeLoadRequestedMsg("db2"), await cmd!());
    }

    [Fact]
    public void A_keyed_tree_is_reported_its_region_and_an_unkeyed_one_is_not()
    {
        IWidget Screen(string? key) => new Container(Axis.Vertical,
        [
            new TextBlock("header") { Height = SizeConstraint.Fixed(2) },
            new Tree(Sample) { FocusKey = key },
        ]);

        List<RegionChangedMsg> Report(IWidget w)
        {
            var posted = new List<IMsg>();
            new RegionReporter().Report(w, LayoutEngine.Resolve(w, 30, 10), posted.Add);
            return [.. posted.OfType<RegionChangedMsg>()];
        }

        Assert.Equal(new RegionChangedMsg("explorer", new Region(0, 2, 30, 8)), Assert.Single(Report(Screen("explorer"))));
        Assert.Empty(Report(Screen(null)));
    }

    [Fact]
    public void A_keyed_tree_joins_the_focus_order()
    {
        var keys = FocusManager.CollectFocusKeys(new Container(Axis.Vertical, [new Tree(Sample) { FocusKey = "t" }, new Tree(Sample)]));
        Assert.Equal(["t"], keys);
    }
}
