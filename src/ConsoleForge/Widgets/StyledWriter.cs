using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// Writes one line of a <see cref="StyledText"/> as runs of its spans. The one copy of the
/// rule every widget that draws styled text uses: runs cut at cluster boundaries, a cluster
/// straddling two spans takes the style of the span it starts in, and a span inherits what
/// it leaves unset from the widget's style.
/// </summary>
internal static class StyledWriter
{
    /// <summary>
    /// Writes characters <c>[start, end)</c> of <paramref name="styled"/>'s plain text at
    /// (<paramref name="col"/>, <paramref name="row"/>), stopping before the first cluster
    /// that would take it past <paramref name="maxWidth"/> columns. Breaking lines is the
    /// caller's: a <c>'\n'</c> in the range draws nothing, as in any
    /// <see cref="IRenderContext.Write"/>.
    /// </summary>
    /// <param name="ctx">Where to write.</param>
    /// <param name="col">Column of the first cell.</param>
    /// <param name="row">Row to write on.</param>
    /// <param name="styled">The text.</param>
    /// <param name="start">First character of the line in the plain text.</param>
    /// <param name="end">Index just past the line's last character.</param>
    /// <param name="maxWidth">Columns available.</param>
    /// <param name="baseStyle">The widget's style, which each span inherits from.</param>
    /// <param name="stop">The index the write stopped at: <paramref name="end"/> when it all fit.</param>
    /// <returns>The columns written.</returns>
    public static int WriteLine(
        IRenderContext ctx, int col, int row, StyledText styled,
        int start, int end, int maxWidth, Style baseStyle, out int stop) =>
        WriteLine(ctx, col, row, styled, start, end, maxWidth, baseStyle, default, out stop);

    /// <summary>
    /// As the overload without one, with <paramref name="overlay"/> laid over every run: what
    /// it sets wins over the span's own style and the base (a selection's background beats a
    /// span's), and what it leaves unset stays the span's (its foreground). A default overlay
    /// changes nothing.
    /// </summary>
    public static int WriteLine(
        IRenderContext ctx, int col, int row, StyledText styled,
        int start, int end, int maxWidth, Style baseStyle, Style overlay, out int stop)
    {
        stop = start;
        if (end <= start || maxWidth <= 0) return 0;

        string plain = styled.PlainText;
        int span = styled.SpanAt(start);

        // Printable ASCII is one column per char and every char its own cluster, so the
        // runs are exactly the spans' pieces of the line and need no cluster walk.
        if (TextUtils.IsPrintableAscii(plain.AsSpan(start, end - start)))
        {
            int last = Math.Min(end, start + maxWidth);
            int x = col;
            for (int from = start; from < last; span++)
            {
                int to = Math.Min(last, styled.SpanEnd(span));
                if (to <= from) continue;
                SubRenderContext.Write(ctx, x, row, plain, from, to, Lay(overlay, styled.StyleOf(span).Inherit(baseStyle)));
                x += to - from;
                from = to;
            }
            stop = last;
            return last - start;
        }

        int runCol = col, runStart = start, runWidth = 0, runSpan = span, written = 0, i = start;
        while (i < end)
        {
            int length = TextUtils.NextCluster(plain.AsSpan(i, end - i), out int cw);
            if (written + cw > maxWidth) break;

            span = styled.SpanAt(i, span);
            if (span != runSpan)
            {
                Flush(i);
                runSpan = span;
            }
            runWidth += cw;
            written  += cw;
            i        += length;
        }
        Flush(i);
        stop = i;
        return written;

        void Flush(int to)
        {
            if (to > runStart)
                SubRenderContext.Write(ctx, runCol, row, plain, runStart, to, Lay(overlay, styled.StyleOf(runSpan).Inherit(baseStyle)));
            runCol  += runWidth;
            runWidth = 0;
            runStart = to;
        }
    }

    /// <summary><paramref name="style"/> with <paramref name="overlay"/> over it; itself when there is none.</summary>
    internal static Style Lay(Style overlay, Style style) => overlay.IsEmpty ? style : overlay.Inherit(style);
}
