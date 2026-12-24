using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A widget that renders text, wrapping at region width or, with <see cref="Wrap"/> off,
/// cutting each line with an ellipsis: a plain string in one style
/// (<see cref="Text"/>), or <see cref="StyledText"/> whose spans each have their own
/// (<see cref="Styled"/>). Inherits style from the active theme's BaseStyle when widget
/// style has no properties set.
/// </summary>
public sealed record TextBlock : IWidget, IMeasurable
{
    /// <summary>Positional constructor for inline usage.</summary>
    public TextBlock(string text, Style? style = null)
    {
        Text = text;
        if (style is not null) Style = style.Value;
    }

    /// <summary>Positional constructor for styled text.</summary>
    /// <param name="styled">The text, span by span. See <see cref="Styled"/>.</param>
    /// <param name="style">The block's style, which spans inherit what they leave unset from.</param>
    public TextBlock(StyledText styled, Style? style = null)
    {
        ArgumentNullException.ThrowIfNull(styled);
        Styled = styled;
        if (style is not null) Style = style.Value;
    }

    /// <summary>Object-initializer constructor.</summary>
    public TextBlock() { }

    /// <summary>
    /// The text content to display, wrapped at the region width. Ignored when
    /// <see cref="Styled"/> is set.
    /// </summary>
    public string Text { get; init; } = "";

    /// <summary>
    /// Text whose spans each have a style, drawn in place of <see cref="Text"/> when set.
    /// It wraps and measures as its <see cref="StyledText.PlainText"/> would, and a span
    /// takes what its style leaves unset from <see cref="Style"/>, then the theme.
    /// </summary>
    public StyledText? Styled { get; init; }
    /// <summary>
    /// Whether lines longer than the region wrap onto the next row. When <c>false</c>, each
    /// line (split only at <c>'\n'</c>) stays on one row and one too wide is cut, ending
    /// in <see cref="Ellipsis"/>. Defaults to <c>true</c>.
    /// </summary>
    public bool Wrap { get; init; } = true;
    /// <summary>
    /// With <see cref="Wrap"/> on, break lines at spaces instead of wherever the width
    /// runs out. The run of spaces at a break is dropped; a word wider than the whole line is
    /// still broken between characters, and a line break in the text always breaks. Ignored
    /// when <see cref="Wrap"/> is <c>false</c>. Defaults to <c>false</c>, which breaks at the
    /// width (mid-word) as before.
    /// </summary>
    public bool WordWrap { get; init; }
    /// <summary>
    /// Marks a line cut short when <see cref="Wrap"/> is <c>false</c>. Defaults to <c>"…"</c>;
    /// empty cuts without a mark.
    /// </summary>
    public string Ellipsis { get; init; } = "…";
    /// <summary>Visual style applied to the rendered text. Inherits <see cref="Theme.BaseStyle"/> when no properties are set.</summary>
    public Style Style { get; init; } = Style.Default;
    /// <inheritdoc/>
    public SizeConstraint Width { get; init; } = SizeConstraint.Auto;
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Auto;

    /// <inheritdoc/>
    public void Render(IRenderContext ctx)
    {
        var effectiveStyle = Style.Inherit(ctx.Theme.BaseStyle);
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        // Apply widget's own padding (not inherited — padding is a local property)
        int padT = Style.HasPadding ? Style.PaddingTop    : 0;
        int padR = Style.HasPadding ? Style.PaddingRight  : 0;
        int padB = Style.HasPadding ? Style.PaddingBottom : 0;
        int padL = Style.HasPadding ? Style.PaddingLeft   : 0;

        int textCol   = region.Col  + padL;
        int textRow   = region.Row  + padT;
        int textWidth = Math.Max(0, region.Width  - padL - padR);
        int textHeight= Math.Max(0, region.Height - padT - padB);
        if (textWidth <= 0 || textHeight <= 0) return;

        // The usual label: one line of plain text that fits. Wrapped or cut, it comes out
        // as it stands, so it is written directly rather than through a list of lines (or a
        // StyledText and its line ranges) built for it every frame.
        if (Styled is null && !Text.Contains('\n') && TextUtils.VisualWidth(Text) <= textWidth)
        {
            ctx.Write(textCol, textRow, Text, effectiveStyle);
            return;
        }

        if (!Wrap)
        {
            // One copy of the cut-and-ellipsis rule: plain text goes through it as a
            // single unstyled span, which inherits the block style unchanged.
            RenderUnwrapped(ctx, Styled ?? StyledText.Of(Text), textCol, textRow, textWidth, textHeight, effectiveStyle);
            return;
        }

        if (WordWrap)
        {
            RenderWords(ctx, Styled?.PlainText ?? Text, textCol, textRow, textWidth, textHeight, effectiveStyle, Styled);
            return;
        }

        if (Styled is { } styled)
        {
            RenderStyled(ctx, styled, textCol, textRow, textWidth, textHeight, effectiveStyle);
            return;
        }

        // Only the rows that fit are wrapped: the rest would be built and thrown away.
        var lines = TextUtils.WrapToWidth(Text, textWidth, textHeight);
        for (var i = 0; i < lines.Count; i++)
            ctx.Write(textCol, textRow + i, lines[i], effectiveStyle);
    }

    /// <summary>
    /// Word-wraps as far as the region has rows, then writes each line from the original
    /// string, span by span when there are spans.
    /// </summary>
    private static void RenderWords(
        IRenderContext ctx, string plain, int col, int row, int width, int height, Style blockStyle,
        StyledText? styled = null)
    {
        var lines = new List<(int Start, int Length)>();
        TextUtils.WrapWords(plain, width, height, lines, out _);
        for (int r = 0; r < lines.Count; r++)
        {
            var (start, length) = lines[r];
            if (styled is null) SubRenderContext.Write(ctx, col, row + r, plain, start, start + length, blockStyle);
            else StyledWriter.WriteLine(ctx, col, row + r, styled, start, start + length, width, blockStyle, out _);
        }
    }

    /// <summary>
    /// Wraps the plain text as far as the region has rows, then writes each line as runs of
    /// the spans it covers.
    /// </summary>
    private static void RenderStyled(
        IRenderContext ctx, StyledText styled, int col, int row, int width, int height, Style blockStyle)
    {
        var lines = TextUtils.WrapRanges(styled.PlainText, width, height);
        int rows = lines.Count;
        for (int r = 0; r < rows; r++)
        {
            var (start, length) = lines[r];
            StyledWriter.WriteLine(ctx, col, row + r, styled, start, start + length, width, blockStyle, out _);
        }
    }

    /// <summary>
    /// Writes each line as it stands, cutting one too wide for the region and ending it
    /// with <see cref="Ellipsis"/> in the style of the span the cut falls in.
    /// </summary>
    private void RenderUnwrapped(
        IRenderContext ctx, StyledText styled, int col, int row, int width, int height, Style blockStyle)
    {
        string plain = styled.PlainText;
        var lines = TextUtils.WrapRanges(plain, int.MaxValue, height);
        int rows = lines.Count;
        int ellipsisWidth = TextUtils.VisualWidth(Ellipsis);

        for (int r = 0; r < rows; r++)
        {
            var (start, length) = lines[r];
            int end = start + length;
            if (TextUtils.VisualWidth(plain.AsSpan(start, length)) <= width)
            {
                StyledWriter.WriteLine(ctx, col, row + r, styled, start, end, width, blockStyle, out _);
                continue;
            }

            int written = StyledWriter.WriteLine(
                ctx, col, row + r, styled, start, end, Math.Max(0, width - ellipsisWidth), blockStyle, out int stop);
            var ellipsisStyle = styled.Spans.Count == 0
                ? blockStyle
                : styled.StyleOf(styled.SpanAt(stop)).Inherit(blockStyle);
            ctx.Write(col + written, row + r, TextUtils.TruncateToWidth(Ellipsis, width - written), ellipsisStyle);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Wraps the text at the offered width and reports the longest resulting line and the
    /// number of lines. This is the same wrap <see cref="Render"/> performs, so an
    /// <c>Auto</c> TextBlock is allocated exactly the rows its text occupies.
    /// </remarks>
    public Size Measure(int availableWidth, int availableHeight)
    {
        int padH = Style.HasPadding ? Style.PaddingLeft + Style.PaddingRight  : 0;
        int padV = Style.HasPadding ? Style.PaddingTop  + Style.PaddingBottom : 0;

        int textWidth = Math.Max(0, availableWidth - padH);
        if (textWidth == 0)
            return new Size(Math.Min(availableWidth, padH), Math.Min(availableHeight, padV));

        // The shape of the same wrap Render performs — including for empty text, which
        // wraps to a single empty line, so a blank TextBlock is a one-row spacer rather
        // than a zero-row one. Measured without building the lines: this runs every frame
        // and Render rebuilds them anyway.
        // Unwrapped, each line is as wide as it is, up to the offer; Render cuts the rest.
        int lineCount = Wrap && WordWrap
            ? TextUtils.WrapWords(Styled?.PlainText ?? Text, textWidth, int.MaxValue, null, out int widest)
            : TextUtils.MeasureWrapped(Styled?.PlainText ?? Text, Wrap ? textWidth : int.MaxValue, out widest);
        widest = Math.Min(widest, textWidth);

        return new Size(
            Math.Min(availableWidth,  widest + padH),
            Math.Min(availableHeight, lineCount + padV));
    }
}
