using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A widget that renders a bordered box with an optional title and a body child widget.
/// Default border style is <see cref="Borders.Normal"/> unless overridden by the widget
/// style or theme.
/// </summary>
/// <remarks>
/// <b>Edge text.</b> The top edge carries a left <see cref="Title"/> and a right
/// <see cref="TitleRight"/>; the bottom edge a left <see cref="Footer"/> and a right
/// <see cref="FooterRight"/>. Each has a <c>Styled</c> twin taking <see cref="StyledText"/>,
/// which wins when it is non-empty. All four draw in <see cref="TitleStyle"/> laid over the
/// border style, so with neither a styled twin nor a title style they look exactly as the
/// title always has. <see cref="TitlePadding"/> puts blanks around each piece of text.
/// <para>
/// Text sits between the corners with one border cell kept on either side of it. When an
/// edge is too short the left text wins: it is cut to fit, and the right text gets what
/// is left after it (and one border cell between them), cut or dropped entirely when
/// less than a cell remains. The framework has no ellipsis, so cut text just ends.
/// </para>
/// </remarks>
public sealed record BorderBox : IWidget, ISingleBodyWidget, IMeasurable
{
    /// <summary>Positional/named constructor for inline usage.</summary>
    public BorderBox(string title = "", IWidget? body = null, Style? style = null)
    {
        Title = title;
        Body = body;
        if (style is not null) Style = style.Value;
    }

    /// <summary>Optional title text rendered in the top border edge.</summary>
    public string Title { get; init; } = "";
    /// <summary>
    /// Styled version of <see cref="Title"/>. When non-null and not empty it is drawn instead
    /// of <see cref="Title"/>; each span inherits what it leaves unset from
    /// <see cref="TitleStyle"/>, which inherits from the border style.
    /// </summary>
    public StyledText? StyledTitle { get; init; }
    /// <summary>
    /// Optional text right-aligned in the top edge, e.g. a database name or "50 rows".
    /// Yields to the left title when the edge is too short; see the type remarks.
    /// </summary>
    public string TitleRight { get; init; } = "";
    /// <summary>Styled version of <see cref="TitleRight"/>; wins when non-null and not empty.</summary>
    public StyledText? StyledTitleRight { get; init; }
    /// <summary>
    /// Optional text at the left of the bottom edge. Drawn like <see cref="Title"/>, in
    /// <see cref="TitleStyle"/>.
    /// </summary>
    public string Footer { get; init; } = "";
    /// <summary>Styled version of <see cref="Footer"/>; wins when non-null and not empty.</summary>
    public StyledText? StyledFooter { get; init; }
    /// <summary>
    /// Optional text right-aligned in the bottom edge, e.g. "Ln 3, Col 5". Yields to
    /// <see cref="Footer"/> when the edge is too short.
    /// </summary>
    public string FooterRight { get; init; } = "";
    /// <summary>Styled version of <see cref="FooterRight"/>; wins when non-null and not empty.</summary>
    public StyledText? StyledFooterRight { get; init; }
    /// <summary>
    /// Style of every piece of edge text, laid over the border style: whatever it leaves
    /// unset (usually the colours) is the border's. Null, the default, draws the text in
    /// the border style exactly. Use it for a bold or accent title on a dim border.
    /// </summary>
    public Style? TitleStyle { get; init; }
    /// <summary>
    /// Blank cells on each side of every piece of edge text, drawn in the title style so a
    /// background on <see cref="TitleStyle"/> forms a chip. Default 0: the text sits right
    /// against the border, as it always has. Counts toward the width the text needs, and
    /// is dropped with the text. Negative values count as 0.
    /// </summary>
    public int TitlePadding { get; init; }
    /// <summary>Optional child widget rendered inside the border, in the inner region.</summary>
    public IWidget? Body { get; init; }
    /// <summary>Visual style for the border and title. Defaults to <see cref="Borders.Normal"/>.</summary>
    public Style Style { get; init; } = DefaultStyle;
    // One for all: a style with a border holds an object, and a view builds its boxes anew on every update.
    private static readonly Style DefaultStyle = Style.Default.Border(Borders.Normal);
    /// <inheritdoc/>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    /// <inheritdoc/>
    /// <remarks>
    /// The body's desired size plus whatever <see cref="ISingleBodyWidget.ComputeBodyRegion"/>
    /// insets — border and padding — with a floor of the width the title needs between the
    /// corners, so an <c>Auto</c> box never clips its own title.
    /// </remarks>
    public Size Measure(int availableWidth, int availableHeight)
    {
        // ComputeBodyRegion is a default interface method, so it needs the interface here.
        var inner  = ((ISingleBodyWidget)this).ComputeBodyRegion(
            new Region(0, 0, availableWidth, availableHeight));
        int insetW = availableWidth  - inner.Width;
        int insetH = availableHeight - inner.Height;

        int bodyW = 0, bodyH = 0;
        if (Body is not null)
        {
            var desired = LayoutSolver.DesiredSize(
                Body, inner.Width, inner.Height,
                flexWidth: inner.Width, flexHeight: inner.Height);
            bodyW = desired.Width;
            bodyH = desired.Height;
        }

        // An edge needs Width - 4 at least: two corners and a border cell either side.
        int titleWidth = Math.Max(EdgeNeed(Title, StyledTitle, TitleRight, StyledTitleRight),
                                  EdgeNeed(Footer, StyledFooter, FooterRight, StyledFooterRight));

        return new Size(
            Math.Min(availableWidth,  Math.Max(bodyW + insetW, titleWidth)),
            Math.Min(availableHeight, bodyH + insetH));
    }

    /// <inheritdoc/>
    public void Render(IRenderContext ctx)
    {
        if (!DrawFrame(ctx, Style, out var borderStyle)) return;

        if (HasEdgeText)
            RenderEdges(ctx, ctx.Region, borderStyle);

        RenderBody(ctx, Body);
    }

    /// <summary>
    /// Draws the border into <paramref name="ctx"/>'s region and reports the style it used,
    /// which edge text takes as its base. False when the region is too small for a border.
    /// Shared with <see cref="Modal"/>, which draws its dialog frame without building a
    /// BorderBox for every frame.
    /// </summary>
    internal static bool DrawFrame(IRenderContext ctx, Style style, out Style borderStyle)
    {
        var (border, bfg, bbg) = style.InheritBorder(ctx.Theme.BorderStyle);
        var region = ctx.Region;
        borderStyle = Style.Default;
        if (region.Width < 2 || region.Height < 2) return false;

        if (bfg is not null)
            borderStyle = borderStyle.Foreground(bfg);
        if (bbg is not null)
            borderStyle = borderStyle.Background(bbg);
        else
        {
            // No explicit border bg — inherit theme background so border chars
            // don’t punch holes showing the terminal’s default background.
            var themeBg = ctx.Theme.BaseStyle.Bg;
            if (themeBg is not null)
                borderStyle = borderStyle.Background(themeBg);
        }

        DrawBorder(ctx, region, border ?? Borders.Normal, borderStyle);
        return true;
    }

    /// <summary>Draws a plain left title, as <see cref="Title"/> is drawn without the edge options.</summary>
    internal static void DrawPlainTitle(IRenderContext ctx, string title, Style borderStyle)
    {
        var r = ctx.Region;
        // Title fits between corners: available = width - 2 (corners) - 2 (border cells)
        var available = r.Width - 4;
        if (available <= 0 || title.Length == 0) return;
        ctx.Write(r.Col + 2, r.Row, TextUtils.TruncateToWidth(title, available), borderStyle);
    }

    /// <summary>Renders <paramref name="body"/> in the region inside the border.</summary>
    internal static void RenderBody(IRenderContext ctx, IWidget? body)
    {
        if (body is null) return;
        var region = ctx.Region;
        var innerRegion = new Region(
            region.Col + 1,
            region.Row + 1,
            Math.Max(0, region.Width - 2),
            Math.Max(0, region.Height - 2));

        body.Render(new SubRenderContext(ctx, innerRegion));
    }

    private static void DrawBorder(IRenderContext ctx, Region r, BorderSpec b, Style s)
    {
        int right = r.Col + r.Width - 1;
        int bottom = r.Row + r.Height - 1;

        // Corners
        ctx.Write(r.Col, r.Row, b.TopLeft, s);
        ctx.Write(right, r.Row, b.TopRight, s);
        ctx.Write(r.Col, bottom, b.BottomLeft, s);
        ctx.Write(right, bottom, b.BottomRight, s);

        // Top and bottom edges
        for (var c = r.Col + 1; c < right; c++)
        {
            ctx.Write(c, r.Row, b.Top, s);
            ctx.Write(c, bottom, b.Bottom, s);
        }

        // Left and right edges
        for (var row = r.Row + 1; row < bottom; row++)
        {
            ctx.Write(r.Col, row, b.Left, s);
            ctx.Write(right, row, b.Right, s);
        }
    }

    private bool HasEdgeText =>
        Title.Length > 0 || TitleRight.Length > 0 || Footer.Length > 0 || FooterRight.Length > 0
        || StyledTitle is not null || StyledTitleRight is not null
        || StyledFooter is not null || StyledFooterRight is not null;

    // The text of one piece: the styled twin when it has any, else the plain string.
    private static string? PlainOf(string plain, StyledText? styled) =>
        styled is { PlainText.Length: > 0 } ? styled.PlainText : plain.Length > 0 ? plain : null;

    private int Pad => Math.Max(0, TitlePadding);

    // Columns an edge needs between its corners for both pieces to show whole: the text
    // and its padding, a border cell either side, and one between the pieces.
    private int EdgeNeed(string left, StyledText? styledLeft, string right, StyledText? styledRight)
    {
        var l = PlainOf(left, styledLeft);
        var r = PlainOf(right, styledRight);
        if (l is null && r is null) return 0;
        int need = 4;
        if (l is not null) need += TextUtils.VisualWidth(l) + 2 * Pad;
        if (r is not null) need += TextUtils.VisualWidth(r) + 2 * Pad;
        if (l is not null && r is not null) need++;
        return need;
    }

    private void RenderEdges(IRenderContext ctx, Region r, Style borderStyle)
    {
        var textStyle = TitleStyle is { } ts ? ts.Inherit(borderStyle) : borderStyle;
        RenderEdge(ctx, r, r.Row, Title, StyledTitle, TitleRight, StyledTitleRight, borderStyle, textStyle);
        RenderEdge(ctx, r, r.Row + r.Height - 1, Footer, StyledFooter, FooterRight, StyledFooterRight,
            borderStyle, textStyle);
    }

    // One edge. The span between the corners, less a border cell each end, is shared: left
    // first, then right in what is left after a border cell between them.
    private void RenderEdge(
        IRenderContext ctx, Region r, int row,
        string left, StyledText? styledLeft, string right, StyledText? styledRight,
        Style borderStyle, Style textStyle)
    {
        int available = r.Width - 4;
        if (available <= 0) return;

        int first = r.Col + 2;
        int used = DrawPiece(ctx, first, row, available, left, styledLeft, borderStyle, textStyle);
        if (used > 0) used++; // a border cell between the pieces

        var rightText = PlainOf(right, styledRight);
        if (rightText is null) return;

        int room = available - used;
        int want = TextUtils.VisualWidth(rightText) + 2 * Pad;
        int width = Math.Min(room, want);
        if (width <= 2 * Pad) return;

        // Right-aligned: flush against the right border cell when it fits whole; once cut
        // it starts where the left piece left off, so it grows from that side.
        DrawPiece(ctx, first + available - width, row, width, right, styledRight, borderStyle, textStyle);
    }

    // Draws padding and text in at most maxWidth columns from col; returns the columns used.
    private int DrawPiece(
        IRenderContext ctx, int col, int row, int maxWidth,
        string plain, StyledText? styled, Style borderStyle, Style textStyle)
    {
        var text = PlainOf(plain, styled);
        if (text is null) return 0;

        int pad = Pad;
        int room = maxWidth - 2 * pad;
        if (room <= 0) return 0;

        if (pad > 0) ctx.Write(col, row, TextUtils.Spaces(pad), textStyle);

        int written;
        if (styled is { PlainText.Length: > 0 })
            written = StyledWriter.WriteLine(ctx, col + pad, row, styled, 0, styled.PlainText.Length,
                room, textStyle, out _);
        else
        {
            var cut = TextUtils.TruncateToWidth(text, room);
            ctx.Write(col + pad, row, cut, textStyle);
            written = TextUtils.VisualWidth(cut);
        }

        if (pad > 0) ctx.Write(col + pad + written, row, TextUtils.Spaces(pad), textStyle);
        return written + 2 * pad;
    }
}
