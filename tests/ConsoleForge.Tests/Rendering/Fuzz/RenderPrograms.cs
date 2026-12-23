using System.Globalization;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Rendering.Fuzz;

/// <summary>Generates and shrinks <see cref="RenderProgram"/>s.</summary>
internal static class RenderPrograms
{
    // Small screens and short texts on purpose: edges, overlaps and wide glyphs meeting are
    // what go wrong, and on a large screen random content seldom touches.

    private static readonly string[] Wide =
    [
        "界",                                     // CJK
        "ＡＢ",                               // fullwidth letters
        "\U0001F600",                                 // emoji
        "\U0001F44D\U0001F3FD",                       // emoji with a skin tone
        "❤️",                               // narrow base widened by VS16
        "1️⃣",                              // keycap
        "\U0001F468‍\U0001F469‍\U0001F467", // ZWJ family
        "\U0001F1EF\U0001F1F5",                       // flag
    ];

    private static readonly string[] Odd =
    [
        "é", "é", "ｱ", "☀", "\t", "\n", "\r", "\u001B", "\u009B",
    ];

    /// <summary>Programs of every kind of step.</summary>
    public static Arbitrary<RenderProgram> Fullscreen { get; } =
        Arb.From(ProgramOf(AnyStep, Gen.Choose(1, 24), Gen.Choose(1, 8)), Shrink);

    /// <summary>
    /// Programs for an inline viewport, without resizes: how the rows around it re-wrap is
    /// up to the terminal, so there is no one right screen to compare with.
    /// </summary>
    public static Arbitrary<RenderProgram> Inline { get; } =
        Arb.From(ProgramOf(StepInPlace, Gen.Choose(8, 24), Gen.Choose(2, 8)), Shrink);

    // ── Generating ────────────────────────────────────────────────────────────

    private static Gen<string> TextOf(int maxPieces) =>
        from count in Gen.Choose(0, maxPieces)
        from pieces in Gen.ListOf(Gen.Frequency(
            (6, Gen.Elements("a", "b", "x", " ", "ab", "xyz ")),
            (4, Gen.Elements(Wide)),
            (1, Gen.Elements(Odd))), count)
        select string.Concat(pieces);

    private static Gen<int> Look() =>
        Gen.Frequency((3, Gen.Constant(0)), (4, Gen.Choose(0, Node.Looks.Length - 1)));

    private static Gen<Axis> Direction() => Gen.Elements(Axis.Horizontal, Axis.Vertical);

    private static Gen<bool> OneIn(int n) => Gen.Choose(1, n).Select(i => i == 1);

    private static Gen<Node> Leaf(int panels)
    {
        var text = from value in TextOf(12)
                   from look in Look()
                   from unwrapped in OneIn(4)
                   from words in OneIn(3)
                   select (Node)new Text(value, look, !unwrapped, words);
        var stamp = from value in TextOf(6)
                    from col in Gen.Choose(-3, 12)
                    from row in Gen.Choose(0, 4)
                    from look in Look()
                    select (Node)new Stamp(value, col, row, look);
        var items = from count in Gen.Choose(0, 6)
                    from values in Gen.ListOf(TextOf(4), count)
                    from selected in Gen.Choose(-1, 6)
                    from scroll in Gen.Choose(0, 3)
                    from look in Look()
                    select (Node)new Items([.. values], selected, scroll, look);
        var grid = from columns in Gen.Choose(1, 6)
                   from widths in Gen.ListOf(Gen.Elements(-1, 0, 3, 4, 5, 8), columns)
                   from rows in Gen.Choose(0, 5)
                   from cells in Gen.ListOf(TextOf(5), rows * columns)
                   from selected in Gen.Choose(-1, 5)
                   from selectedColumn in Gen.Choose(-1, 6)
                   from offset in Gen.Choose(0, 6)
                   from scroll in Gen.Choose(0, 3)
                   from separator in OneIn(3)
                   from look in Look()
                   from focused in OneIn(3)
                   select (Node)new Grid([.. widths], [.. cells], selected, selectedColumn, offset, scroll, separator, look, focused);
        var outline = from count in Gen.Choose(0, 8)
                      from entries in Gen.ListOf(
                          from depth in Gen.Choose(0, 4)
                          from label in TextOf(5)
                          from detail in TextOf(2)
                          select new Entry(depth, label, detail), count)
                      from selected in Gen.Choose(0, 8)
                      from scroll in Gen.Choose(0, 4)
                      from guides in OneIn(2)
                      from focused in OneIn(3)
                      from look in Look()
                      select (Node)new Outline([.. entries], selected, scroll, guides, focused, look);
        var input = from value in TextOf(8)
                    from cursor in Gen.Choose(0, 12)
                    from selects in OneIn(2)
                    from anchor in Gen.Choose(0, 12)
                    from masked in OneIn(3)
                    select (Node)new Input(value, cursor, selects ? anchor : null, masked);
        var editor = from value in TextOf(10)
                     from cursor in Gen.Choose(0, 12)
                     from selects in OneIn(2)
                     from anchor in Gen.Choose(0, 12)
                     from highlight in OneIn(2)
                     from gutter in Gen.Choose(0, 3)
                     from scroll in Gen.Choose(0, 4)
                     from ends in OneIn(3)
                     from end in Gen.Choose(0, 12)
                     from matches in Gen.Choose(0, 4)
                     from current in Gen.Choose(-1, 6)
                     from cursorLine in OneIn(3)
                     from marks in Gen.Frequency((2, Gen.Constant(0)), (1, Gen.Choose(1, 4)))
                     select (Node)new Editor(value, cursor, selects ? anchor : null, highlight, gutter, scroll, ends ? end : null,
                         matches, current, cursorLine, marks);
        var press = from label in TextOf(4)
                    from focused in OneIn(2)
                    from look in Look()
                    from fill in OneIn(3)
                    select (Node)new Press(label, focused, look, !fill);

        var leaves = new List<(int, Gen<Node>)> { (4, text), (3, stamp), (2, items), (2, grid), (2, outline), (1, input), (1, editor), (1, press) };
        if (panels > 0) leaves.Add((5, Gen.Choose(0, panels - 1).Select(i => (Node)new Panel(i))));
        return Gen.Frequency(leaves);
    }

    private static Gen<Node> View(int depth, int panels)
    {
        var leaf = Leaf(panels);
        if (depth == 0) return leaf;

        var child = View(depth - 1, panels);
        var children = from count in Gen.Choose(1, 3)
                       from nodes in Gen.ListOf(child, count)
                       select nodes.ToArray();
        var box = from title in TextOf(3)
                  from body in child
                  from look in Look()
                  from fit in OneIn(3)
                  from right in Gen.Frequency((2, Gen.Constant("")), (1, TextOf(3)))
                  from footer in Gen.Frequency((2, Gen.Constant("")), (1, TextOf(3)))
                  from footerRight in Gen.Frequency((3, Gen.Constant("")), (1, TextOf(3)))
                  from titleLook in Gen.Frequency((2, Gen.Constant(-1)), (1, Gen.Choose(0, Node.Looks.Length - 1)))
                  from padding in Gen.Frequency((3, Gen.Constant(0)), (1, Gen.Choose(1, 2)))
                  from styled in OneIn(4)
                  select (Node)new Box(title, body, look, fit, right, footer, footerRight, titleLook, padding, styled);
        var tabs = from labels in Gen.ListOf(TextOf(4), 1).SelectMany(first => Gen.Choose(0, 3).SelectMany(n => Gen.ListOf(TextOf(4), n).Select(rest => first.Concat(rest).ToArray())))
                   from body in child
                   from active in Gen.Choose(0, 4)
                   from focused in OneIn(3)
                   select (Node)new TabBar(labels, body, active, focused);
        var stack = from direction in Direction()
                    from nodes in children
                    from look in Look()
                    from scrollable in OneIn(3)
                    from scroll in Gen.Choose(0, 4)
                    from gap in Gen.Frequency((2, Gen.Constant(0)), (1, Gen.Choose(1, 2)))
                    from justify in Gen.Frequency((2, Gen.Constant(0)), (1, Gen.Choose(1, 4)))
                    select (Node)new Stack(direction, nodes, look, scrollable, scrollable ? scroll : 0, gap, justify);
        var layers = children.Select(nodes => (Node)new Layers(nodes));
        var dialog = from body in child
                     from width in Gen.Choose(0, 12)
                     from height in Gen.Choose(0, 5)
                     from backdrop in OneIn(4)
                     from dim in OneIn(2)
                     select (Node)new Dialog(body, width, height, backdrop, dim);
        var hover = from body in child
                    from anchor in Gen.Frequency((3, Gen.Constant(0)), (2, Gen.Constant(1)), (2, Gen.Constant(2)), (4, Gen.Constant(3)), (1, Gen.Constant(4)))
                    from col in Gen.Choose(-1, 14)
                    from row in Gen.Choose(-1, 8)
                    from width in Gen.Choose(0, 10)
                    from height in Gen.Choose(0, 6)
                    from above in OneIn(3)
                    from max in Gen.Frequency((3, Gen.Constant(0)), (1, Gen.Choose(1, 3)))
                    select (Node)new Hover(body, anchor, col, row, width, height, above, max);
        return Gen.Frequency((2, leaf), (2, box), (2, tabs), (4, stack), (3, layers), (1, dialog), (2, hover));
    }

    // A panel is a container of something: the cache only serves composites.
    private static Gen<Node> PanelView(int panelsBefore) =>
        from direction in Direction()
        from count in Gen.Choose(1, 2)
        from nodes in Gen.ListOf(View(1, panelsBefore), count)
        from look in Look()
        select (Node)new Stack(direction, [.. nodes], look);

    private static Gen<int> Theme() =>
        Gen.Frequency((1, Gen.Constant(0)), (1, Gen.Choose(1, RenderProgram.Themes.Length - 1)));

    private static Gen<Step> StepInPlace(int panels) => Gen.Frequency(
        (3, View(2, panels).Select(v => (Step)new Show(v))),
        (8, from at in Gen.Choose(0, 20) from with in View(1, panels) select (Step)new Replace(at, with)),
        (2, View(1, panels).Select(v => (Step)new Cover(v))),
        (2, Gen.Constant((Step)new Uncover())),
        (2, Gen.Constant((Step)new Redraw())),
        (1, Theme().Select(i => (Step)new UseTheme(i))),
        (1, Gen.Elements(Enum.GetValues<ColorProfile>()).Select(p => (Step)new UseProfile(p))),
        (1, Gen.Elements<bool?>(null, true, false).Select(d => (Step)new UseBackground(d))));

    private static Gen<Step> AnyStep(int panels) => Gen.Frequency(
        (18, StepInPlace(panels)),
        (2, from width in Gen.Choose(1, 24) from height in Gen.Choose(1, 8) select (Step)new Resize(width, height)),
        (1, Gen.Constant((Step)new Invalidate())));

    private static Gen<RenderProgram> ProgramOf(Func<int, Gen<Step>> step, Gen<int> width, Gen<int> height) =>
        from w in width
        from h in height
        from theme in Theme()
        from count in Gen.Choose(0, 3)
        from panels in Gen.CollectToArray(Enumerable.Range(0, count), PanelView)
        from first in View(2, count)
        from length in Gen.Choose(1, 8)
        from steps in Gen.ListOf(step(count), length)
        select new RenderProgram(w, h, theme, panels, first, [.. steps]);

    // ── Shrinking ─────────────────────────────────────────────────────────────

    // Every candidate is strictly simpler than what it came from, so shrinking ends. Big
    // cuts come first: dropping a step saves every attempt to simplify it.

    private static IEnumerable<RenderProgram> Shrink(RenderProgram p)
    {
        foreach (var steps in Without(p.Steps)) yield return p with { Steps = steps };

        // Start later: what the first step shows can be the first view instead.
        if (p.Steps is [Show show, ..]) yield return p with { First = show.View, Steps = p.Steps[1..] };

        // Only from the end: panels are named by index.
        if (p.Panels.Length > 0) yield return p with { Panels = p.Panels[..^1] };

        foreach (var first in Shrink(p.First)) yield return p with { First = first };
        foreach (var steps in Each(p.Steps, Shrink)) yield return p with { Steps = steps };
        foreach (var panels in Each(p.Panels, Shrink)) yield return p with { Panels = panels };
        foreach (int theme in Lower(p.Theme)) yield return p with { Theme = theme };
        foreach (int width in Lower(p.Width - 1)) yield return p with { Width = width + 1 };
        foreach (int height in Lower(p.Height - 1)) yield return p with { Height = height + 1 };
    }

    private static IEnumerable<Step> Shrink(Step step) => step switch
    {
        Show s => Shrink(s.View).Select(v => new Show(v)),
        Cover c => Shrink(c.Top).Select(t => new Cover(t)),
        Replace r => [.. Shrink(r.With).Select(w => r with { With = w }), .. Lower(r.At).Select(at => r with { At = at })],
        Resize r => [.. Lower(r.Width - 1).Select(w => r with { Width = w + 1 }),
                     .. Lower(r.Height - 1).Select(h => r with { Height = h + 1 })],
        UseTheme t => Lower(t.Index).Select(i => new UseTheme(i)),
        _ => [],
    };

    private static IEnumerable<Node> Shrink(Node node)
    {
        // Nothing at all, then one of its parts, then itself with something simpler in it.
        if (node is not Text) yield return new Text("");
        foreach (var child in node.Children) yield return child;

        IEnumerable<Node> simpler = node switch
        {
            Text t => [.. Shorter(t.Value).Select(v => t with { Value = v }),
                       .. Lower(t.Look).Select(l => t with { Look = l })],
            Stamp s => [.. Shorter(s.Value).Select(v => s with { Value = v }),
                        .. Lower(s.Look).Select(l => s with { Look = l }),
                        .. Lower(s.Row).Select(r => s with { Row = r }),
                        .. Lower(s.Col).Select(c => s with { Col = c })],
            Items i => [.. Without(i.Values).Select(v => i with { Values = v }),
                        .. Each(i.Values, Shorter).Select(v => i with { Values = v }),
                        .. Lower(i.Selected).Select(s => i with { Selected = s }),
                        .. Lower(i.Scroll).Select(s => i with { Scroll = s }),
                        .. Lower(i.Look).Select(l => i with { Look = l })],
            Grid g => [.. Without(g.Cells).Select(c => g with { Cells = c }),
                       .. Each(g.Cells, Shorter).Select(c => g with { Cells = c }),
                       .. Lower(g.Selected).Select(x => g with { Selected = x }),
                       .. Lower(g.SelectedColumn).Select(x => g with { SelectedColumn = x }),
                       .. Lower(g.ColumnOffset).Select(x => g with { ColumnOffset = x }),
                       .. Lower(g.Scroll).Select(x => g with { Scroll = x }),
                       .. (g.Separator ? [g with { Separator = false }] : Array.Empty<Node>()),
                       .. (g.Focused ? [g with { Focused = false }] : Array.Empty<Node>()),
                       .. Lower(g.Look).Select(l => g with { Look = l })],
            Outline o => [.. Without(o.Entries).Select(e => o with { Entries = e }),
                          .. Each(o.Entries, e => [.. Shorter(e.Label).Select(l => e with { Label = l }),
                                                   .. Shorter(e.Detail).Select(d => e with { Detail = d }),
                                                   .. Lower(e.Depth).Select(d => e with { Depth = d })]).Select(e => o with { Entries = e }),
                          .. Lower(o.Selected).Select(x => o with { Selected = x }),
                          .. Lower(o.Scroll).Select(x => o with { Scroll = x }),
                          .. (o.Focused ? [o with { Focused = false }] : Array.Empty<Node>()),
                          .. (o.Guides ? Array.Empty<Node>() : [o with { Guides = true }]),
                          .. Lower(o.Look).Select(l => o with { Look = l })],
            Press b => [.. Shorter(b.Label).Select(l => b with { Label = l }),
                         .. Lower(b.Look).Select(l => b with { Look = l }),
                         .. (b.Focused ? [b with { Focused = false }] : Array.Empty<Node>()),
                         .. (b.Fit ? Array.Empty<Node>() : [b with { Fit = true }])],
            Input i => [.. Shorter(i.Value).Select(v => i with { Value = v }),
                        .. Lower(i.Cursor).Select(c => i with { Cursor = c }),
                        .. (i.Masked ? [i with { Masked = false }] : Array.Empty<Node>()),
                        .. (i.Anchor is { } a ? [i with { Anchor = null }, .. Lower(a).Select(x => i with { Anchor = x })] : Array.Empty<Node>())],
            Editor e => [.. Shorter(e.Value).Select(v => e with { Value = v }),
                         .. Lower(e.Cursor).Select(c => e with { Cursor = c }),
                         .. (e.Highlight ? [e with { Highlight = false }] : Array.Empty<Node>()),
                         .. Lower(e.Gutter).Select(g => e with { Gutter = g }),
                         .. Lower(e.Scroll).Select(o => e with { Scroll = o }),
                         .. Lower(e.Matches).Select(m => e with { Matches = m }),
                         .. (e.Current >= 0 ? [e with { Current = -1 }] : Array.Empty<Node>()),
                         .. (e.CursorLine ? [e with { CursorLine = false }] : Array.Empty<Node>()),
                         .. (e.End is { } en ? [e with { End = null }, .. Lower(en).Select(x => e with { End = x })] : Array.Empty<Node>()),
                         .. (e.Anchor is { } a ? [e with { Anchor = null }, .. Lower(a).Select(x => e with { Anchor = x })] : Array.Empty<Node>())],
            Box b => [.. Shorter(b.Title).Select(t => b with { Title = t }),
                      .. Lower(b.Look).Select(l => b with { Look = l })],
            TabBar t => [.. Lower(t.Active).Select(a => t with { Active = a }),
                         .. (t.Focused ? [t with { Focused = false }] : Array.Empty<Node>())],
            Stack s => [.. Without(s.Nodes).Select(n => s with { Nodes = n }),
                        .. Lower(s.Look).Select(l => s with { Look = l }),
                        .. Lower(s.Scroll).Select(o => s with { Scroll = o }),
                        .. Lower(s.Gap).Select(g => s with { Gap = g }),
                        .. Lower(s.Justify).Select(j => s with { Justify = j })],
            Layers l => Without(l.Nodes).Select(n => l with { Nodes = n }),
            Hover h => [.. Lower(h.Anchor).Select(a => h with { Anchor = a }),
                        .. Lower(h.Col + 1).Select(c => h with { Col = c - 1 }),
                        .. Lower(h.Row + 1).Select(r => h with { Row = r - 1 }),
                        .. Lower(h.Width).Select(w => h with { Width = w }),
                        .. Lower(h.Height).Select(x => h with { Height = x }),
                        .. (h.Above ? [h with { Above = false }] : Array.Empty<Node>()),
                        .. Lower(h.MaxHeight).Select(m => h with { MaxHeight = m })],
            Dialog d => [.. Lower(d.Width).Select(w => d with { Width = w }),
                         .. Lower(d.Height).Select(h => d with { Height = h })],
            _ => [],
        };
        foreach (var s in simpler) yield return s;
        foreach (var children in Each([.. node.Children], Shrink)) yield return node.WithChildren(children);
    }

    /// <summary>The array without its first half, its second half, then each single element.</summary>
    private static IEnumerable<T[]> Without<T>(T[] items)
    {
        int half = items.Length / 2;
        if (half > 1)
        {
            yield return items[half..];
            yield return items[..half];
        }
        for (var i = 0; i < items.Length; i++) yield return [.. items[..i], .. items[(i + 1)..]];
    }

    /// <summary>The array with one element replaced by each of its simpler forms.</summary>
    private static IEnumerable<T[]> Each<T>(T[] items, Func<T, IEnumerable<T>> shrink)
    {
        for (var i = 0; i < items.Length; i++)
            foreach (var simpler in shrink(items[i]))
                yield return [.. items[..i], simpler, .. items[(i + 1)..]];
    }

    // By grapheme, so a cluster goes whole instead of leaving half of one behind.
    private static IEnumerable<string> Shorter(string text)
    {
        var parts = new List<string>();
        for (var elements = StringInfo.GetTextElementEnumerator(text); elements.MoveNext();)
            parts.Add(elements.GetTextElement());
        return Without(parts.ToArray()).Select(p => string.Concat(p));
    }

    private static IEnumerable<int> Lower(int value)
    {
        if (value == 0) yield break;
        yield return 0;
        if (Math.Abs(value) > 1) yield return value - Math.Sign(value);
    }
}
