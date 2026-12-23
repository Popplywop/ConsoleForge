using System.Globalization;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Rendering.Fuzz;

/// <summary>
/// A sequence of frames for one renderer: what is on screen first, then one change per
/// step. Plain data rather than widgets, so FsCheck can shrink a failing one and print it.
/// </summary>
/// <param name="Theme">Indexes <see cref="Themes"/>.</param>
/// <param name="Panels">
/// Views the model keeps between frames, as an app stores a widget it does not want rebuilt.
/// Each is built once per run, which is what lets the widget cache serve it; everything
/// else is built again for every frame.
/// </param>
/// <remarks>
/// <see cref="ToString"/> is the C# that builds the program, so a counterexample can be
/// pasted into a regression test.
/// </remarks>
internal sealed record RenderProgram(int Width, int Height, int Theme, Node[] Panels, Node First, Step[] Steps)
{
    /// <summary>
    /// The default theme has no background, so a container fills nothing and what is drawn
    /// beneath it shows through; under the built-in ones it covers its whole region.
    /// </summary>
    public static readonly Theme[] Themes = [ConsoleForge.Styling.Theme.Default, .. ConsoleForge.Styling.Theme.BuiltIn];

    public override string ToString() =>
        $"new RenderProgram({Width}, {Height}, {Theme}, {Code.Array(Panels)},\n    {First},\n    " +
        $"[{string.Concat(Steps.Select(s => $"\n        {s},"))}\n    ])";
}

// ── Steps ─────────────────────────────────────────────────────────────────────

/// <summary>One change between two frames. A frame is drawn after every step.</summary>
internal abstract record Step;

/// <summary>Swap the whole view, as changing page does.</summary>
internal sealed record Show(Node View) : Step
{
    public override string ToString() => $"new Show({View})";
}

/// <summary>
/// Swap one node of the view, as most updates do: the rest of the screen stays, so the
/// diff has unchanged cells to get wrong. <paramref name="At"/> counts nodes depth first
/// and wraps around, so it names some node whatever the view has been shrunk to.
/// </summary>
internal sealed record Replace(int At, Node With) : Step
{
    public override string ToString() => $"new Replace({At}, {With})";
}

/// <summary>Draw something over the view, as opening a dialog does. The view itself stays.</summary>
internal sealed record Cover(Node Top) : Step
{
    public override string ToString() => $"new Cover({Top})";
}

/// <summary>Take the topmost layer off again; nothing if there is none.</summary>
internal sealed record Uncover : Step
{
    public override string ToString() => "new Uncover()";
}

internal sealed record Resize(int Width, int Height) : Step
{
    public override string ToString() => $"new Resize({Width}, {Height})";
}

/// <param name="Index">Indexes <see cref="RenderProgram.Themes"/>.</param>
internal sealed record UseTheme(int Index) : Step
{
    public override string ToString() => $"new UseTheme({Index})";
}

internal sealed record UseProfile(ColorProfile Profile) : Step
{
    public override string ToString() => $"new UseProfile(ColorProfile.{Profile})";
}

/// <summary>
/// Tell the renderer what the terminal's background is, as <c>App</c> does once at the start;
/// null is unknown. The renderer sees a new value as a change of every colour.
/// </summary>
internal sealed record UseBackground(bool? Dark) : Step
{
    public override string ToString() => $"new UseBackground({(Dark is null ? "null" : Code.Bool(Dark.Value))})";
}

/// <summary>Draw the same view again: built anew, except for the panels.</summary>
internal sealed record Redraw : Step
{
    public override string ToString() => "new Redraw()";
}

/// <summary>Discard the previous frame, as <c>App</c> does on a resize or after <c>Cmd.Exec</c>.</summary>
internal sealed record Invalidate : Step
{
    public override string ToString() => "new Invalidate()";
}

// ── Views ─────────────────────────────────────────────────────────────────────

/// <summary>A widget, described. <c>Look</c> in its subtypes indexes <see cref="Looks"/>.</summary>
internal abstract record Node
{
    public static readonly Style[] Looks =
    [
        Style.Default,
        Style.Default.Bold().Foreground(Color.Red),
        Style.Default.Background(Color.FromHex("#203040")),
        Style.Default.Underline().Strikethrough(),
        Style.Default.Reverse(),
        Style.Default.Padding(1),
        Style.Default.Margin(0, 1).Background(Color.Blue),
        // Settled by the renderer from the background a step names, so the diff has to
        // notice that the same style draws differently once that changes.
        Style.Default.Foreground(Color.Adaptive(Color.Red, Color.Cyan)).Background(Color.Adaptive(Color.FromHex("#EEEEEE"), Color.FromHex("#111111"))),
        // Two targets, one beside a colour: a run must end where the target changes, whatever
        // its colour does, and a link must never reach a cell it was not drawn on.
        Style.Default.Link("https://example.com/a"),
        Style.Default.Link("https://example.com/b").Foreground(Color.Green),
    ];

    public virtual IReadOnlyList<Node> Children => [];

    public virtual Node WithChildren(Node[] children) => this;

    /// <param name="panels">The panels already built; a <see cref="Panel"/> is looked up here.</param>
    public abstract IWidget Build(IReadOnlyList<IWidget> panels);

    protected IWidget[] BuildAll(IReadOnlyList<IWidget> panels) => [.. Children.Select(c => c.Build(panels))];

    /// <summary>This view with the node numbered <paramref name="at"/>, depth first, replaced.</summary>
    public Node Replaced(int at, Node with)
    {
        at %= Count();
        return Go(this, ref at, with);

        static Node Go(Node node, ref int at, Node with)
        {
            if (at-- == 0) return with;
            var children = node.Children.ToArray();
            for (var i = 0; i < children.Length && at >= 0; i++) children[i] = Go(children[i], ref at, with);
            return node.WithChildren(children);
        }
    }

    private int Count() => 1 + Children.Sum(c => c.Count());
}

internal sealed record Text(string Value, int Look = 0, bool Wrap = true, bool Words = false) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        new TextBlock(Value, Looks[Look]) { Wrap = Wrap, WordWrap = Words };

    public override string ToString() => $"new Text({Code.String(Value)}, {Look}, {Code.Bool(Wrap)}, {Code.Bool(Words)})";
}

/// <summary>
/// Text written straight to the render context at an offset inside the widget's region,
/// which may put it across either edge. Where a wide glyph lands on, or is cut by, another
/// one is the part of the renderer stock widgets seldom reach.
/// </summary>
internal sealed record Stamp(string Value, int Col, int Row, int Look = 0) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels) => new StampWidget(this);

    public override string ToString() => $"new Stamp({Code.String(Value)}, {Col}, {Row}, {Look})";

    private sealed class StampWidget(Stamp spec) : IWidget
    {
        public SizeConstraint Width => SizeConstraint.Flex(1);
        public SizeConstraint Height => SizeConstraint.Flex(1);
        public Style Style => Style.Default;

        public void Render(IRenderContext ctx) =>
            ctx.Write(ctx.Region.Col + spec.Col, ctx.Region.Row + spec.Row, spec.Value, Looks[spec.Look]);
    }
}

internal sealed record Items(string[] Values, int Selected = 0, int Scroll = 0, int Look = 0) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        new List(Values, Selected, Looks[Look], scrollOffset: Scroll);

    public override string ToString() =>
        $"new Items([{string.Join(", ", Values.Select(Code.String))}], {Selected}, {Scroll}, {Look})";
}

/// <summary>
/// A table whose columns may be fixed, flexible or sized to content, scrolled sideways with
/// a cell cursor. Cells run row by row, <c>Widths.Length</c> to a row. Where a cell is cut at
/// the right edge, or a wide glyph meets a column boundary, is what this reaches.
/// </summary>
internal sealed record Grid(int[] Widths, string[] Cells, int Selected, int SelectedColumn,
    int ColumnOffset, int Scroll, bool Separator, int Look = 0, bool Focused = false) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels)
    {
        var columns = Widths.Select((w, i) => new TableColumn($"h{i}", w) { MaxWidth = 6 }).ToArray();
        var rows = Enumerable.Range(0, Cells.Length / Math.Max(1, Widths.Length))
            .Select(r => (IReadOnlyList<string>)Cells.Skip(r * Widths.Length).Take(Widths.Length).ToArray())
            .ToArray();
        return new Table(columns, rows, Selected, rowStyle: Looks[Look], scrollOffset: Scroll)
        {
            SelectedColumn = SelectedColumn,
            ColumnOffset = ColumnOffset,
            Separator = Separator ? '|' : '\0',
            // A key is what makes HasFocus mean anything to a Table.
            FocusKey = Focused ? "grid" : null,
            HasFocus = Focused,
        };
    }

    public override string ToString() =>
        $"new Grid([{string.Join(", ", Widths)}], [{string.Join(", ", Cells.Select(Code.String))}], " +
        $"{Selected}, {SelectedColumn}, {ColumnOffset}, {Scroll}, {Code.Bool(Separator)}, {Look}, {Code.Bool(Focused)})";
}

/// <param name="Depth">Levels below the row before it, at most one more; clamped when built.</param>
internal sealed record Entry(int Depth, string Label, string Detail)
{
    public override string ToString() => $"new Entry({Depth}, {Code.String(Label)}, {Code.String(Detail)})";
}

/// <summary>
/// A tree with every branch open, given as rows in display order. Where a label is cut for a
/// detail, a guide meets the edge, or a wide glyph meets the padding is what this reaches.
/// </summary>
internal sealed record Outline(Entry[] Entries, int Selected, int Scroll, bool Guides, bool Focused, int Look = 0) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels)
    {
        var nodes = new List<(int Depth, string Label, string Detail)>();
        int previous = -1;
        foreach (var e in Entries)
        {
            int depth = Math.Clamp(e.Depth, 0, previous + 1);
            nodes.Add((depth, e.Label, e.Detail));
            previous = depth;
        }

        // Each row's children are the following rows deeper than it, up to the next at its level.
        TreeNode Make(int at, out int next)
        {
            var kids = new List<TreeNode>();
            int i = at + 1;
            while (i < nodes.Count && nodes[i].Depth > nodes[at].Depth)
            {
                kids.Add(Make(i, out i));
            }
            next = i;
            var detail = nodes[at].Detail;
            // Alternate rows draw their detail styled, so the cut-with-ellipsis rule runs over spans too.
            var styled = nodes[at].Depth % 2 == 0 && detail.Length > 1
                ? StyledText.Of(detail[..1], new StyledSpan(detail[1..], Style.Default.Bold(true)))
                : null;
            return new TreeNode($"n{at}", nodes[at].Label)
            {
                Detail = detail.Length == 0 ? null : detail,
                StyledDetail = styled,
                Children = kids,
            };
        }

        var roots = new List<TreeNode>();
        for (int i = 0; i < nodes.Count;) roots.Add(Make(i, out i));

        var state = new TreeState(Enumerable.Range(0, nodes.Count).Select(i => $"n{i}"),
            nodes.Count == 0 ? null : $"n{Math.Clamp(Selected, 0, nodes.Count - 1)}")
        { ScrollOffset = Scroll };
        return new Tree(roots, state)
        {
            Style = Looks[Look],
            Guides = Guides,
            FocusKey = Focused ? "outline" : null,
            HasFocus = Focused,
        };
    }

    public override string ToString() =>
        $"new Outline([{string.Join(", ", Entries.Select(e => e.ToString()))}], {Selected}, {Scroll}, {Code.Bool(Guides)}, {Code.Bool(Focused)}, {Look})";
}

/// <summary>A focused text input, which places the terminal cursor, with a selection when <paramref name="Anchor"/> is set.</summary>
/// <param name="Masked">Drawn as one <c>*</c> per grapheme, as a password field is.</param>
internal sealed record Input(string Value, int Cursor, int? Anchor = null, bool Masked = false) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        // Flex: only fixed rows in too small a container are a LayoutConstraintException.
        new TextInput(Value, "type", Cursor) { HasFocus = true, SelectionAnchor = Anchor, Height = SizeConstraint.Flex(1), MaskChar = Masked ? '*' : null };

    public override string ToString() =>
        $"new Input({Code.String(Value)}, {Cursor}, {(Anchor is { } a ? a.ToString() : "null")}, {Code.Bool(Masked)})";
}

/// <summary>
/// A focused text area over <paramref name="Value"/>, split into lines as <c>StyledText.Lines</c>
/// does, with a selection when <paramref name="Anchor"/> is set and, when <paramref name="Highlight"/>
/// is, every few characters in another look.
/// </summary>
/// <param name="Gutter">0 none; 1 line numbers; 2 numbers and markers; 3 markers only.</param>
/// <param name="Scroll">First line drawn, so a gutter numbers lines scrolled off the top.</param>
/// <param name="End">When set, where the selection ends instead of at the cursor (<c>SelectionEnd</c>).</param>
/// <param name="Matches">0 none; otherwise a two-character search match every <c>Matches + 3</c> characters of every line.</param>
/// <param name="Current">Index of the current match; out of range, as the model may leave it, marks none.</param>
/// <param name="CursorLine">Tint the cursor's row.</param>
/// <param name="Marks">0 none; otherwise a three-character mark from column <c>Marks - 1</c> of every line, and on odd lines a second one from five further on to the right edge.</param>
internal sealed record Editor(string Value, int Cursor, int? Anchor = null, bool Highlight = false, int Gutter = 0, int Scroll = 0, int? End = null,
    int Matches = 0, int Current = -1, bool CursorLine = false, int Marks = 0) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels)
    {
        var spans = new List<(int, int, Style)>();
        for (int at = 0, i = 0; at < Value.Length; at += 3, i++)
            spans.Add((at, 3, Looks[i % Looks.Length]));
        var styled = StyledText.Lines(Value, spans);
        var lines = styled.Select(l => l.PlainText).ToArray();
        int row = Math.Min(Cursor, lines.Length - 1);
        return new TextArea(lines, row, Cursor)
        {
            HasFocus = true,
            SelectionAnchor = Anchor is { } a ? (Math.Min(a, lines.Length - 1), a) : null,
            // A highlight that ends somewhere other than the cursor, as Vim's Visual mode draws one.
            SelectionEnd = End is { } e ? (Math.Min(e, lines.Length - 1), e) : null,
            StyledLines = Highlight ? styled : null,
            ScrollRow = Math.Min(Scroll, lines.Length - 1),
            LineNumbers = Gutter is 1 or 2,
            GutterMarkers = Gutter >= 2
                ? Enumerable.Range(0, lines.Length).Where(i => i % 2 == 0)
                    .ToDictionary(i => i, i => StyledText.Of(new StyledSpan("!", Looks[i % Looks.Length])))
                : null,
            Highlights = Matches > 0 ? Found(lines) : null,
            CurrentHighlight = Current,
            HighlightCursorLine = CursorLine,
            Marks = Marks > 0 ? Marked(lines) : null,
            // Flex: only fixed rows in too small a container are a LayoutConstraintException.
            Height = SizeConstraint.Flex(1),
            // A key for a popup to hang off; the focus manager is not in play here.
            FocusKey = "editor",
        };
    }

    // Ordered by row and column and not overlapping, as a search leaves them.
    private List<TextHighlight> Found(string[] lines)
    {
        var found = new List<TextHighlight>();
        for (int row = 0; row < lines.Length; row++)
            for (int col = 0; col < lines[row].Length; col += Matches + 3)
                found.Add(new TextHighlight(row, col, Math.Min(col + 2, lines[row].Length)));
        return found;
    }

    // Ordered and not overlapping one another; they overlap the matches freely.
    private List<TextMark> Marked(string[] lines)
    {
        var marks = new List<TextMark>();
        for (int row = 0; row < lines.Length; row++)
        {
            marks.Add(new TextMark(row, Marks - 1, Marks + 2, Looks[(row + 1) % Looks.Length].Background(Color.FromHex("#303018"))));
            if (row % 2 == 1) marks.Add(new TextMark(row, Marks + 7, TextMark.ToEnd, Style.Default.Background(Color.Blue)));
        }
        return marks;
    }

    public override string ToString() =>
        $"new Editor({Code.String(Value)}, {Cursor}, {(Anchor is { } a ? a.ToString() : "null")}, {(Highlight ? "true" : "false")}, {Gutter}, {Scroll}, {(End is { } e ? e.ToString() : "null")}, {Matches}, {Current}, {Code.Bool(CursorLine)}, {Marks})";
}

/// <summary>A button, focused or not, whose padding past the label takes the base style.</summary>
/// <param name="Fit">Sized to its label, the button's default, instead of sharing the free space.</param>
internal sealed record Press(string Label, bool Focused = false, int Look = 0, bool Fit = true) : Node
{
    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        // Flex height: only fixed rows in too small a container are a LayoutConstraintException.
        new Button(Label, null, Looks[Look])
        {
            HasFocus = Focused,
            Width = Fit ? SizeConstraint.Auto : SizeConstraint.Flex(1),
            Height = SizeConstraint.Flex(1),
        };

    public override string ToString() =>
        $"new Press({Code.String(Label)}, {Code.Bool(Focused)}, {Look}, {Code.Bool(Fit)})";
}

/// <param name="Active">Index of the highlighted label, taken modulo the label count.</param>
internal sealed record TabBar(string[] Labels, Node Body, int Active = 0, bool Focused = false) : Node
{
    public override IReadOnlyList<Node> Children => [Body];

    public override Node WithChildren(Node[] children) => this with { Body = children[0] };

    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        new Tabs(Labels, Labels.Length == 0 ? 0 : Active % Labels.Length, Body.Build(panels)) { HasFocus = Focused };

    public override string ToString() =>
        $"new TabBar([{string.Join(", ", Labels.Select(Code.String))}], {Body}, {Active}, {Code.Bool(Focused)})";
}

/// <param name="Fit">Sized to its content instead of sharing the free space.</param>
/// <param name="Right">Text right-aligned in the top edge.</param>
/// <param name="Footer">Text at the left of the bottom edge.</param>
/// <param name="FooterRight">Text right-aligned in the bottom edge.</param>
/// <param name="TitleLook">Index into <see cref="Node.Looks"/> for the title style, or -1 for none.</param>
/// <param name="Padding">Blanks around each piece of edge text.</param>
/// <param name="Styled">Give the title and right text as spans in two looks instead of plain strings.</param>
internal sealed record Box(
    string Title, Node Body, int Look = 0, bool Fit = false,
    string Right = "", string Footer = "", string FooterRight = "",
    int TitleLook = -1, int Padding = 0, bool Styled = false) : Node
{
    public override IReadOnlyList<Node> Children => [Body];

    public override Node WithChildren(Node[] children) => this with { Body = children[0] };

    private static StyledText Spans(string text, int look) =>
        StyledText.Of(new StyledSpan(text[..(text.Length / 2)], Looks[look]), new StyledSpan(text[(text.Length / 2)..]));

    public override IWidget Build(IReadOnlyList<IWidget> panels)
    {
        var size = Fit ? SizeConstraint.Auto : SizeConstraint.Flex(1);
        return new BorderBox(Title, Body.Build(panels), Looks[Look])
        {
            Width = size,
            Height = size,
            TitleRight = Right,
            Footer = Footer,
            FooterRight = FooterRight,
            TitleStyle = TitleLook < 0 ? null : Looks[TitleLook],
            TitlePadding = Padding,
            StyledTitle = Styled ? Spans(Title, Look) : null,
            StyledTitleRight = Styled ? Spans(Right, Look) : null,
        };
    }

    public override string ToString() =>
        $"new Box({Code.String(Title)}, {Body}, {Look}, {Code.Bool(Fit)}, {Code.String(Right)}, {Code.String(Footer)}, " +
        $"{Code.String(FooterRight)}, {TitleLook}, {Padding}, {Code.Bool(Styled)})";
}

internal sealed record Stack(Axis Direction, Node[] Nodes, int Look = 0, bool Scrollable = false, int Scroll = 0, int Gap = 0, int Justify = 0) : Node
{
    public override IReadOnlyList<Node> Children => Nodes;

    public override Node WithChildren(Node[] children) => this with { Nodes = children };

    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        new Container(Direction, BuildAll(panels), style: Looks[Look], scrollable: Scrollable) { ScrollOffset = Scroll, Gap = Gap, Justify = (ConsoleForge.Layout.Justify)Justify };

    public override string ToString() =>
        $"new Stack(Axis.{Direction}, {Code.Array(Nodes)}, {Look}, {Code.Bool(Scrollable)}, {Scroll}, {Gap}, {Justify})";
}

internal sealed record Layers(Node[] Nodes) : Node
{
    public override IReadOnlyList<Node> Children => Nodes;

    public override Node WithChildren(Node[] children) => this with { Nodes = children };

    public override IWidget Build(IReadOnlyList<IWidget> panels) => new ZStack(BuildAll(panels));

    public override string ToString() => $"new Layers({Code.Array(Nodes)})";
}

internal sealed record Dialog(Node Body, int Width, int Height, bool Backdrop = false, bool Dim = false) : Node
{
    public override IReadOnlyList<Node> Children => [Body];

    public override Node WithChildren(Node[] children) => this with { Body = children[0] };

    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        new Modal("M", Body.Build(panels), Width, Height, Backdrop) { Backdrop = Dim ? ModalBackdrop.Dim : ModalBackdrop.None };

    public override string ToString() => $"new Dialog({Body}, {Width}, {Height}, {Code.Bool(Backdrop)}, {Code.Bool(Dim)})";
}

/// <summary>
/// A popup hanging off a cell: of its own region, or of the widget keyed by <paramref name="Anchor"/>
/// (1 a focused grid, 2 an outline, 3 an editor, at a line and column of its text; 4 a key
/// nothing has). Where it goes, flips, shifts and hides is what this reaches, with the widget
/// cache around it.
/// </summary>
/// <param name="Width">Columns; 0 asks the body.</param>
/// <param name="Height">Rows; 0 asks the body.</param>
internal sealed record Hover(Node Body, int Anchor, int Col, int Row, int Width, int Height, bool Above = false, int MaxHeight = 0) : Node
{
    public override IReadOnlyList<Node> Children => [Body];

    public override Node WithChildren(Node[] children) => this with { Body = children[0] };

    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        new Popup(Body.Build(panels), Anchor switch { 1 => "grid", 2 => "outline", 3 => "editor", 4 => "missing", _ => null })
        {
            AnchorCol = Anchor == 3 ? 0 : Col,
            AnchorRow = Anchor == 3 ? 0 : Row,
            AnchorText = Anchor == 3 ? (Row, Col) : null,
            ChildWidth = Width > 0 ? Width : null,
            ChildHeight = Height > 0 ? Height : null,
            MaxHeight = MaxHeight > 0 ? MaxHeight : null,
            Prefer = Above ? PopupSide.Above : PopupSide.Below,
        };

    public override string ToString() =>
        $"new Hover({Body}, {Anchor}, {Col}, {Row}, {Width}, {Height}, {Code.Bool(Above)}, {MaxHeight})";
}

/// <summary>
/// A panel from <see cref="RenderProgram.Panels"/>: the same widget instance in every frame,
/// and twice in one frame if the view names it twice. A panel may name only those before it.
/// </summary>
internal sealed record Panel(int Index) : Node
{
    // Shrinking can drop a panel that is still named.
    public override IWidget Build(IReadOnlyList<IWidget> panels) =>
        Index < panels.Count ? panels[Index] : new TextBlock("");

    public override string ToString() => $"new Panel({Index})";
}

/// <summary>Values as C# source, anything outside printable ASCII escaped.</summary>
internal static class Code
{
    public static string Array(IEnumerable<Node> nodes) => $"[{string.Join(", ", nodes)}]";

    public static string Bool(bool value) => value ? "true" : "false";

    public static string String(string value)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c is '"' or '\\') sb.Append('\\').Append(c);
            else if (c is >= ' ' and <= '~') sb.Append(c);
            else sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
        }
        return sb.Append('"').ToString();
    }
}
