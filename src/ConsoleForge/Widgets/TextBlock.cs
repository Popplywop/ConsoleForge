using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A widget that renders text, wrapping at region width: a plain string in one style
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

        if (Styled is { } styled)
        {
            RenderStyled(ctx, styled, textCol, textRow, textWidth, textHeight, effectiveStyle);
            return;
        }

        var lines = WrapText(Text, textWidth);
        var maxRows = Math.Min(lines.Count, textHeight);
        for (var i = 0; i < maxRows; i++)
            ctx.Write(textCol, textRow + i, lines[i], effectiveStyle);
    }

    /// <summary>
    /// Wraps the plain text, then writes each line as runs of clusters that start in the
    /// same span. Runs are cut at cluster boundaries, never span boundaries: a cluster that
    /// straddles two spans is written whole, in the style of the span it starts in.
    /// </summary>
    private static void RenderStyled(
        IRenderContext ctx, StyledText styled, int col, int row, int width, int height, Style blockStyle)
    {
        string plain = styled.PlainText;
        var lines = TextUtils.WrapRanges(plain, width);
        int rows = Math.Min(lines.Count, height);
        int span = 0;

        for (int r = 0; r < rows; r++)
        {
            var (start, length) = lines[r];
            if (length == 0) continue;
            int end = start + length;
            span = styled.SpanAt(start, span);

            // A line inside one span is one write, and the cluster walk below exists only
            // to place the runs after the first, so it is skipped.
            if (styled.SpanEnd(span) >= end)
            {
                ctx.Write(col, row + r, plain.Substring(start, length), styled.StyleOf(span).Inherit(blockStyle));
                continue;
            }

            int x = col;

            // Printable ASCII is one column per char and every char its own cluster, so
            // runs are exactly the spans' pieces of the line and need no cluster walk.
            if (TextUtils.IsPrintableAscii(plain.AsSpan(start, length)))
            {
                for (int from = start; from < end; span++)
                {
                    int to = Math.Min(end, styled.SpanEnd(span));
                    if (to <= from) continue;
                    ctx.Write(x, row + r, plain[from..to], styled.StyleOf(span).Inherit(blockStyle));
                    x += to - from;
                    from = to;
                }
                span--; // the loop steps past the span the line ends in; the next line may start in it
                continue;
            }

            int runStart = start, runWidth = 0;
            int runSpan = span;

            for (int i = start; i < end;)
            {
                span = styled.SpanAt(i, span);
                if (span != runSpan)
                {
                    WriteRun(runStart, i, runSpan);
                    runStart = i;
                    runSpan = span;
                }
                i += TextUtils.NextCluster(plain.AsSpan(i, end - i), out int cw);
                runWidth += cw;
            }
            WriteRun(runStart, end, runSpan);

            void WriteRun(int from, int to, int spanIndex)
            {
                if (to > from)
                    ctx.Write(x, row + r, plain[from..to], styled.StyleOf(spanIndex).Inherit(blockStyle));
                x += runWidth;
                runWidth = 0;
            }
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
        int lineCount = TextUtils.MeasureWrapped(Styled?.PlainText ?? Text, textWidth, out int widest);

        return new Size(
            Math.Min(availableWidth,  widest + padH),
            Math.Min(availableHeight, lineCount + padV));
    }

    internal static List<string> WrapText(string text, int width) =>
        TextUtils.WrapToWidth(text, width);
}