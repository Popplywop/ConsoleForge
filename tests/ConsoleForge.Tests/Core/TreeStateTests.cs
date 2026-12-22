using ConsoleForge.Core;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

public class TreeStateTests
{
    private static KeyMsg Key(ConsoleKey k, char? c = null) => new(k, c);
    private static readonly KeyMsg Up = Key(ConsoleKey.UpArrow), Down = Key(ConsoleKey.DownArrow),
        Left = Key(ConsoleKey.LeftArrow), Right = Key(ConsoleKey.RightArrow),
        Enter = Key(ConsoleKey.Enter), Space = Key(ConsoleKey.Spacebar, ' '),
        PageUp = Key(ConsoleKey.PageUp), PageDown = Key(ConsoleKey.PageDown),
        Home = Key(ConsoleKey.Home), End = Key(ConsoleKey.End);

    private static TreeNode Leaf(string id) => new(id, id);
    private static TreeNode Branch(string id, params TreeNode[] kids) => new(id, id) { Children = kids };
    private static TreeNode Lazy(string id) => new(id, id) { HasChildren = true };

    // srv
    //   db1
    //     t1
    //     t2
    //   db2 (children not loaded)
    // srv2
    private static IReadOnlyList<TreeNode> Sample() =>
    [
        Branch("srv", Branch("db1", Leaf("t1"), Leaf("t2")), Lazy("db2")),
        Leaf("srv2"),
    ];

    private static string[] Ids(TreeState s, IReadOnlyList<TreeNode> roots)
    {
        var rows = s.Rows(roots);
        return [.. Enumerable.Range(0, rows.Count).Select(i => rows[i].Node?.Id ?? "…")];
    }

    private static TreeState Press(TreeState s, IReadOnlyList<TreeNode> roots, params KeyMsg[] keys)
    {
        foreach (var k in keys) s = s.HandleKey(k, roots).State;
        return s;
    }

    // ── Rows ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Collapsed_tree_shows_only_roots()
        => Assert.Equal(["srv", "srv2"], Ids(new TreeState(), Sample()));

    [Fact]
    public void Open_nodes_show_their_children_depth_first()
    {
        var s = new TreeState(["srv", "db1"]);
        Assert.Equal(["srv", "db1", "t1", "t2", "db2", "srv2"], Ids(s, Sample()));
    }

    [Fact]
    public void Rows_carry_depth_parent_and_last_flags()
    {
        var roots = Sample();
        var rows = new TreeState(["srv", "db1"]).Rows(roots);
        Assert.Equal(new TreeRow(roots[0].Children![0], 1, 0, false, true), rows[1]);
        Assert.Equal(2, rows[2].Depth);
        Assert.Equal(1, rows[2].Parent);
        Assert.True(rows[3].IsLast);
        Assert.True(rows[5].IsLast);
        Assert.Equal(-1, rows[5].Parent);
    }

    [Fact]
    public void Rows_are_reused_until_the_open_set_or_roots_change()
    {
        var roots = Sample();
        var s = new TreeState(["srv"]);
        var rows = s.Rows(roots);

        Assert.Same(rows, s.Rows(roots));
        // Moving the selection leaves the rows alone.
        var moved = s.HandleKey(Down, roots).State;
        Assert.Same(rows, moved.Rows(roots));
        // Opening a node does not.
        Assert.NotSame(rows, s.Expand("db1", roots).State.Rows(roots));
        Assert.NotSame(rows, s.Rows(Sample()));
    }

    [Fact]
    public void A_closed_subtree_is_never_entered()
    {
        var hidden = new ThrowingList();
        var roots = new[] { new TreeNode("a", "a") { Children = hidden }, Leaf("b") };
        // Not expanded: reading the children would throw.
        Assert.Equal(["a", "b"], Ids(new TreeState(), roots));
    }

    private sealed class ThrowingList : IReadOnlyList<TreeNode>
    {
        public TreeNode this[int index] => throw new InvalidOperationException("walked a collapsed subtree");
        public int Count => 1; // HasChildren may ask for this; nothing past it
        public IEnumerator<TreeNode> GetEnumerator() => throw new InvalidOperationException("walked a collapsed subtree");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Empty_tree_ignores_every_key()
    {
        IReadOnlyList<TreeNode> none = [];
        var s = new TreeState();
        foreach (var k in new[] { Up, Down, Left, Right, Enter, Space, PageUp, PageDown, Home, End })
            Assert.Same(s, s.HandleKey(k, none).State);
        Assert.Null(s.SelectedNode(none));
    }

    // ── Navigation ────────────────────────────────────────────────────────────

    [Fact]
    public void First_down_selects_the_first_row_and_up_stops_at_it()
    {
        var roots = Sample();
        var s = Press(new TreeState(), roots, Down);
        Assert.Equal("srv", s.SelectedId);
        Assert.Equal("srv", Press(s, roots, Up, Up).SelectedId);
    }

    [Fact]
    public void Up_and_down_walk_the_visible_rows()
    {
        var roots = Sample();
        var s = new TreeState(["srv", "db1"], "srv");
        string[] seen = [.. Enumerable.Range(0, 7).Select(_ => (s = Press(s, roots, Down)).SelectedId!)];
        Assert.Equal(["db1", "t1", "t2", "db2", "srv2", "srv2", "srv2"], seen);
        Assert.Equal("db2", Press(s, roots, Up).SelectedId);
    }

    [Fact]
    public void Home_and_end_go_to_the_first_and_last_visible_row()
    {
        var roots = Sample();
        var s = new TreeState(["srv"], "db1");
        Assert.Equal("srv", Press(s, roots, Home).SelectedId);
        Assert.Equal("srv2", Press(s, roots, End).SelectedId);
    }

    [Fact]
    public void Paging_moves_a_viewport_and_does_nothing_without_one()
    {
        var roots = Sample();
        var s = new TreeState(["srv", "db1"], "srv");
        Assert.Same(s, s.HandleKey(PageDown, roots).State);

        s = s.WithViewport(3, roots);
        s = Press(s, roots, PageDown);
        Assert.Equal("t2", s.SelectedId);
        Assert.Equal("srv", Press(s, roots, PageUp, PageUp).SelectedId);
    }

    [Fact]
    public void Right_opens_a_closed_node_then_enters_it()
    {
        var roots = Sample();
        var s = new TreeState([], "srv");
        s = Press(s, roots, Right);
        Assert.True(s.IsExpanded("srv"));
        Assert.Equal("srv", s.SelectedId);
        Assert.Equal("db1", Press(s, roots, Right).SelectedId);
    }

    [Fact]
    public void Right_on_a_leaf_does_nothing()
    {
        var roots = Sample();
        var s = new TreeState([], "srv2");
        Assert.Same(s, s.HandleKey(Right, roots).State);
    }

    [Fact]
    public void Left_closes_an_open_node_then_goes_to_the_parent()
    {
        var roots = Sample();
        var s = new TreeState(["srv", "db1"], "db1");
        s = Press(s, roots, Left);
        Assert.False(s.IsExpanded("db1"));
        Assert.Equal("db1", s.SelectedId);
        Assert.Equal("srv", Press(s, roots, Left).SelectedId);
        // A root with nothing to close stays put.
        var root = new TreeState([], "srv2");
        Assert.Same(root, root.HandleKey(Left, roots).State);
    }

    [Fact]
    public void Left_on_a_leaf_goes_to_its_parent()
    {
        var roots = Sample();
        var s = new TreeState(["srv", "db1"], "t2");
        Assert.Equal("db1", Press(s, roots, Left).SelectedId);
    }

    [Theory]
    [InlineData(ConsoleKey.Enter, null)]
    [InlineData(ConsoleKey.Spacebar, ' ')]
    [InlineData(ConsoleKey.NoName, ' ')]
    public void Enter_and_space_toggle(ConsoleKey key, char? ch)
    {
        var roots = Sample();
        var s = new TreeState([], "srv");
        s = s.HandleKey(Key(key, ch), roots).State;
        Assert.True(s.IsExpanded("srv"));
        s = s.HandleKey(Key(key, ch), roots).State;
        Assert.False(s.IsExpanded("srv"));
    }

    [Fact]
    public void Enter_on_a_leaf_does_nothing()
    {
        var roots = Sample();
        var s = new TreeState([], "srv2");
        Assert.Same(s, s.HandleKey(Enter, roots).State);
    }

    [Fact]
    public void Modified_and_unknown_keys_are_left_alone()
    {
        var roots = Sample();
        var s = new TreeState([], "srv");
        Assert.Same(s, s.HandleKey(new KeyMsg(ConsoleKey.DownArrow, null, Ctrl: true), roots).State);
        Assert.Same(s, s.HandleKey(new KeyMsg(ConsoleKey.DownArrow, null, Alt: true), roots).State);
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.Tab), roots).State);
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.A, 'a'), roots).State);
    }

    // ── Collapse and selection ────────────────────────────────────────────────

    [Fact]
    public void Collapsing_an_ancestor_of_the_selection_selects_the_ancestor()
    {
        var roots = Sample();
        var s = new TreeState(["srv", "db1"], "t2");
        var closed = s.Collapse("srv", roots);
        Assert.Equal("srv", closed.SelectedId);
        Assert.Equal(["srv", "srv2"], Ids(closed, roots));
    }

    [Fact]
    public void Collapsing_elsewhere_keeps_the_selection()
    {
        var roots = Sample();
        var s = new TreeState(["srv", "db1"], "db2");
        Assert.Equal("db2", s.Collapse("db1", roots).SelectedId);
    }

    [Fact]
    public void Collapsing_a_closed_node_changes_nothing()
    {
        var roots = Sample();
        var s = new TreeState();
        Assert.Same(s, s.Collapse("srv", roots));
    }

    [Fact]
    public void Select_picks_a_visible_node_and_ignores_a_hidden_one()
    {
        var roots = Sample();
        var s = new TreeState();
        Assert.Equal("srv2", s.Select("srv2", roots).SelectedId);
        Assert.Same(s, s.Select("t1", roots));
        Assert.Same(s, s.Select("nope", roots));
    }

    [Fact]
    public void Reveal_opens_the_ancestors_and_selects()
    {
        var roots = Sample();
        var s = new TreeState().Reveal("t2", roots);
        Assert.Equal("t2", s.SelectedId);
        Assert.True(s.IsExpanded("srv") && s.IsExpanded("db1"));
        Assert.Same(s, s.Reveal("nope", roots));
    }

    // ── Lazy loading ──────────────────────────────────────────────────────────

    [Fact]
    public void Expanding_an_unloaded_node_requests_its_children_once()
    {
        var roots = Sample();
        var s = new TreeState(["srv"], "db2");

        var (opened, load) = s.HandleKey(Right, roots);
        Assert.Equal("db2", load);
        Assert.True(opened.IsLoading("db2"));
        Assert.Equal(["srv", "db1", "db2", "…", "srv2"], Ids(opened, roots));

        // Pressing it again while the answer is out asks for nothing more.
        var (again, second) = opened.Expand("db2", roots);
        Assert.Null(second);
        Assert.Same(opened, again);
    }

    [Fact]
    public void Loading_row_cannot_be_selected()
    {
        var roots = Sample();
        var s = new TreeState(["srv"], "db2");
        s = s.HandleKey(Right, roots).State;   // db2 now has a loading row under it

        Assert.Equal("srv2", Press(s, roots, Down).SelectedId);           // stepped over it
        Assert.Equal("db2", Press(s with { SelectedId = "srv2" }, roots, Up).SelectedId);
        Assert.Equal("db2", Press(s, roots, Right).SelectedId);           // nothing to enter yet
        Assert.Equal("srv2", Press(s, roots, End).SelectedId);
    }

    [Fact]
    public void Loading_row_at_the_end_is_never_selected()
    {
        IReadOnlyList<TreeNode> roots = [Lazy("a")];
        var s = new TreeState([], "a").HandleKey(Right, roots).State;
        Assert.Equal("a", Press(s, roots, Down, End, PageDown).SelectedId);
    }

    [Fact]
    public void Delivering_children_replaces_the_loading_row()
    {
        var roots = Sample();
        var (s, load) = new TreeState(["srv"], "db2").HandleKey(Right, roots);
        Assert.Equal("db2", load);

        var next = TreeNode.WithChildren(roots, "db2", [Leaf("a"), Leaf("b")]);
        s = s.Loaded("db2", next);

        Assert.False(s.IsLoading("db2"));
        Assert.Equal(["srv", "db1", "db2", "a", "b", "srv2"], Ids(s, next));
        Assert.Equal("db2", s.SelectedId);
    }

    [Fact]
    public void Delivering_no_children_leaves_a_closed_looking_leaf()
    {
        var roots = Sample();
        var (s, _) = new TreeState(["srv"], "db2").HandleKey(Right, roots);
        var next = TreeNode.WithChildren(roots, "db2", []);
        s = s.Loaded("db2", next);

        Assert.False(TreeNode.Find(next, "db2")!.HasChildren);
        Assert.Equal(["srv", "db1", "db2", "srv2"], Ids(s, next));
        Assert.Same(s, s.HandleKey(Right, next).State); // a leaf now
    }

    [Fact]
    public void A_failed_load_is_undone_by_collapsing()
    {
        var roots = Sample();
        var (s, _) = new TreeState(["srv"], "db2").HandleKey(Right, roots);
        s = s.Collapse("db2", roots);
        Assert.False(s.IsLoading("db2"));
        Assert.False(s.IsExpanded("db2"));
        // And it can be asked for again.
        Assert.Equal("db2", s.Expand("db2", roots).LoadRequested);
    }

    [Fact]
    public void Expanding_a_node_with_no_children_or_an_unknown_id_requests_nothing()
    {
        var roots = Sample();
        var s = new TreeState();
        Assert.Equal(new TreeResult(s, null), s.Expand("srv2", roots));
        Assert.Equal(new TreeResult(s, null), s.Expand("nope", roots));
    }

    [Fact]
    public void Expanding_a_loaded_node_requests_nothing()
        => Assert.Null(new TreeState().Expand("srv", Sample()).LoadRequested);

    // ── TreeNode helpers ──────────────────────────────────────────────────────

    [Fact]
    public void WithChildren_shares_every_untouched_subtree()
    {
        var roots = Sample();
        var next = TreeNode.WithChildren(roots, "db2", [Leaf("a")]);

        Assert.NotSame(roots, next);
        Assert.Same(roots[1], next[1]);                                   // sibling root
        Assert.Same(roots[0].Children![0], next[0].Children![0]);         // sibling branch
        Assert.Single(next[0].Children![1].Children!);
        Assert.Null(roots[0].Children![1].Children);                      // the old tree is untouched
    }

    [Fact]
    public void WithChildren_for_an_unknown_id_returns_the_same_roots()
    {
        var roots = Sample();
        Assert.Same(roots, TreeNode.WithChildren(roots, "nope", [Leaf("a")]));
    }

    [Fact]
    public void HasChildren_follows_the_children_unless_set()
    {
        Assert.False(Leaf("a").HasChildren);
        Assert.True(Branch("a", Leaf("b")).HasChildren);
        Assert.False(new TreeNode("a", "a") { Children = [] }.HasChildren);
        Assert.True(Lazy("a").HasChildren);
        Assert.Equal("styled", new TreeNode("a", "plain") { StyledLabel = new ConsoleForge.Styling.StyledText([new("styled")]) }.Text);
    }

    // ── Replacing the tree ────────────────────────────────────────────────────

    [Fact]
    public void Selection_survives_a_reload_when_the_id_still_exists()
    {
        var s = new TreeState(["srv", "db1"], "t2");
        IReadOnlyList<TreeNode> reloaded =
        [
            Branch("srv", Leaf("zzz"), Branch("db1", Leaf("t0"), Leaf("t1"), Leaf("t2"))),
            Leaf("srv2"),
        ];
        s = s.WithRoots(reloaded);
        Assert.Equal("t2", s.SelectedId);
        Assert.Equal(5, s.SelectedIndex(reloaded));
    }

    [Fact]
    public void Selection_moves_to_the_row_that_took_its_place_when_the_id_disappears()
    {
        var s = new TreeState(["srv", "db1"]).Select("t1", Sample());   // row 2
        IReadOnlyList<TreeNode> reloaded = [Branch("srv", Branch("db1", Leaf("x"), Leaf("y"), Leaf("z")))];
        s = s.WithRoots(reloaded);
        Assert.Equal("x", s.SelectedId);
    }

    [Fact]
    public void Vanished_selection_past_the_new_end_lands_on_the_last_row()
    {
        var s = new TreeState(["srv", "db1"]).Select("srv2", Sample());   // row 5
        IReadOnlyList<TreeNode> reloaded = [Leaf("only"), Leaf("two")];
        Assert.Equal("two", s.WithRoots(reloaded).SelectedId);
    }

    [Fact]
    public void Reload_to_an_empty_tree_clears_the_selection()
    {
        var s = new TreeState(["srv"], "db1") with { ScrollOffset = 3 };
        IReadOnlyList<TreeNode> none = [];
        s = s.WithRoots(none);
        Assert.Null(s.SelectedId);
        Assert.Equal(0, s.ScrollOffset);
    }

    [Fact]
    public void Keys_after_a_silent_reload_still_use_the_new_tree()
    {
        // HandleKey resolves the selection against whatever roots it is given.
        var s = new TreeState([], "srv2");
        IReadOnlyList<TreeNode> reloaded = [Leaf("a"), Leaf("srv2"), Leaf("c")];
        Assert.Equal("c", s.HandleKey(Down, reloaded).State.SelectedId);
    }

    [Fact]
    public void Expansion_survives_a_reload()
    {
        var s = new TreeState(["srv"]);
        Assert.Equal(["srv", "db1", "db2", "srv2"], Ids(s.WithRoots(Sample()), Sample()));
    }

    // ── Scroll and viewport ───────────────────────────────────────────────────

    private static IReadOnlyList<TreeNode> Flat(int n) => [.. Enumerable.Range(0, n).Select(i => Leaf($"n{i}"))];

    [Fact]
    public void Scroll_follows_the_selection_down_and_up()
    {
        var roots = Flat(20);
        var s = new TreeState([], "n0").WithViewport(5, roots);
        s = Press(s, roots, Down, Down, Down, Down, Down, Down);
        Assert.Equal("n6", s.SelectedId);
        Assert.Equal(2, s.ScrollOffset);
        s = Press(s, roots, Home);
        Assert.Equal(0, s.ScrollOffset);
        s = Press(s, roots, End);
        Assert.Equal(15, s.ScrollOffset);
    }

    [Fact]
    public void Viewport_change_rescrolls_to_keep_the_selection_visible()
    {
        var roots = Flat(20);
        var s = new TreeState([], "n10").WithViewport(30, roots);
        Assert.Equal(0, s.ScrollOffset);
        s = s.WithViewport(4, roots);
        Assert.InRange(10 - s.ScrollOffset, 0, 3);
    }

    [Fact]
    public void Viewport_without_roots_leaves_scroll_alone()
    {
        var s = (new TreeState([], "n10") with { ScrollOffset = 7 }).WithViewport(4);
        Assert.Equal(7, s.ScrollOffset);
        Assert.Equal(4, s.ViewportHeight);
    }

    [Fact]
    public void Reloading_a_shorter_tree_pulls_scroll_back()
    {
        var s = new TreeState([], "n19").WithViewport(5, Flat(20));
        Assert.Equal(15, s.ScrollOffset);
        var shorter = Flat(8);
        s = s.WithRoots(shorter);
        Assert.Equal("n7", s.SelectedId);
        Assert.Equal(3, s.ScrollOffset);
    }

    [Fact]
    public void Collapsing_above_the_viewport_keeps_the_selection_visible()
    {
        // 1 open root with 30 children; select the last; collapse the root.
        var kids = Enumerable.Range(0, 30).Select(i => Leaf($"k{i}")).ToArray();
        IReadOnlyList<TreeNode> roots = [Branch("r", kids), Leaf("after")];
        var s = new TreeState(["r"], "k29").WithViewport(5, roots);
        Assert.True(s.ScrollOffset > 0);
        s = s.Collapse("r", roots);
        Assert.Equal("r", s.SelectedId);
        Assert.Equal(0, s.ScrollOffset);
    }

    [Fact]
    public void Visible_range_covers_the_viewport()
    {
        var roots = Flat(20);
        var s = new TreeState([], "n12").WithViewport(5, roots);
        Assert.Equal((8, 5), s.VisibleRange(roots));
        Assert.Equal((0, 20), new TreeState().VisibleRange(roots));
    }

    // ── Deep trees ────────────────────────────────────────────────────────────

    [Fact]
    public void A_deep_chain_flattens_without_recursing()
    {
        const int depth = 20_000;
        TreeNode node = Leaf("n" + depth);
        for (int i = depth - 1; i >= 0; i--) node = Branch("n" + i, node);
        IReadOnlyList<TreeNode> roots = [node];

        var s = new TreeState(Enumerable.Range(0, depth).Select(i => "n" + i));
        var rows = s.Rows(roots);
        Assert.Equal(depth + 1, rows.Count);
        Assert.Equal(depth, rows[depth].Depth);
        Assert.Equal("n" + depth, Press(s, roots, End).SelectedId);
    }

    [Fact]
    public void Deep_trees_navigate_in_and_out()
    {
        var roots = Sample();
        var s = new TreeState([], "srv");
        s = Press(s, roots, Right, Right, Right, Right);   // open srv, enter, open db1, enter t1
        Assert.Equal("t1", s.SelectedId);
        s = Press(s, roots, Left, Left, Left);              // up to db1, close it, up to srv
        Assert.Equal("srv", s.SelectedId);
        Assert.False(s.IsExpanded("db1"));
    }

    // ── Property: the selection is always valid and visible ───────────────────

    [Fact]
    public void Random_key_sequences_keep_the_selection_valid_and_in_view()
    {
        var keys = new[] { Up, Down, Left, Right, Enter, Space, PageUp, PageDown, Home, End };
        var roots = Wide();
        var loadable = new Dictionary<string, IReadOnlyList<TreeNode>>();

        var program = from picks in Gen.Choose(0, keys.Length - 1).ListOf()
                      from viewport in Gen.Choose(0, 9)
                      select (picks: picks.ToArray(), viewport);

        Prop.ForAll(Arb.From(program), p =>
        {
            var tree = roots;
            var s = new TreeState().WithViewport(p.viewport, tree);
            foreach (var i in p.picks)
            {
                var (next, load) = s.HandleKey(keys[i], tree);
                s = next;
                // Answer a load straight away half the time, as a quick server would.
                if (load is not null && (i & 1) == 0)
                {
                    tree = TreeNode.WithChildren(tree, load, [Leaf(load + "/a"), Branch(load + "/b", Leaf(load + "/c"))]);
                    s = s.Loaded(load, tree);
                }

                var rows = s.Rows(tree);
                if (rows.Count == 0) { Assert.Null(s.SelectedNode(tree)); continue; }
                if (s.SelectedId is null) continue; // nothing chosen yet

                int at = s.SelectedIndex(tree);
                Assert.InRange(at, 0, rows.Count - 1);
                Assert.NotNull(rows[at].Node);
                Assert.InRange(s.ScrollOffset, 0, Math.Max(0, rows.Count - 1));
                if (p.viewport > 0)
                    Assert.InRange(at - s.ScrollOffset, 0, p.viewport - 1);
            }
        }).QuickCheckThrowOnFailure();
    }

    private static IReadOnlyList<TreeNode> Wide() =>
    [
        Branch("a", Branch("a1", Leaf("a1x"), Leaf("a1y")), Leaf("a2"), Lazy("a3")),
        Lazy("b"),
        Branch("c", Leaf("c1"), Branch("c2", Leaf("c2x"))),
        Leaf("d"),
    ];
}
