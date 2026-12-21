namespace ConsoleForge.Styling;

/// <summary>
/// A run of text drawn in one <see cref="Styling.Style"/>: one piece of a
/// <see cref="StyledText"/>.
/// </summary>
/// <remarks>
/// A <c>\n</c> in <see cref="Text"/> starts a new line, as it does in a plain
/// <c>TextBlock</c>. An unset property of <see cref="Style"/> is taken from the widget
/// drawing the text, and then from the theme, so a span that only sets
/// <c>Bold(true)</c> stays in the widget's colours. Padding and margins of a span's style
/// are ignored: they belong to the widget.
/// </remarks>
/// <param name="Text">The text.</param>
/// <param name="Style">How it is drawn.</param>
public readonly record struct StyledSpan(string Text, Style Style)
{
    /// <summary>A span of <paramref name="text"/> in the default style, which inherits everything.</summary>
    /// <param name="text">The text.</param>
    public StyledSpan(string text) : this(text, Style.Default) { }

    /// <summary>The text, if null was given; spans never hold null.</summary>
    public string Text { get; init; } = Text ?? "";

    /// <summary>Plain text in the default style.</summary>
    /// <param name="text">The text.</param>
    public static implicit operator StyledSpan(string text) => new(text);
}

/// <summary>
/// Immutable text made of <see cref="StyledSpan"/>s, each in its own style: a sentence with
/// one bold word, a log line with a coloured level. <c>TextBlock</c> draws it through
/// <c>TextBlock.Styled</c>, wrapping, measuring and truncating across span boundaries as
/// it does plain text.
/// </summary>
/// <remarks>
/// <para>
/// Wrapping and width are those of <see cref="PlainText"/>, the spans' text joined, so a
/// grapheme cluster that straddles two spans — <c>e</c> in one, a combining accent in the
/// next — is still one cell; it takes the style of the span its first character is in.
/// </para>
/// <code>
/// var bold = Style.Default.Bold(true);
/// var line = StyledText.Of("Saved ", new StyledSpan("3 files", bold), " to disk");
/// new TextBlock(line);
///
/// // Or grown a span at a time, as a log view might:
/// var entry = StyledText.Empty + new StyledSpan("ERROR", red) + " disk full";
/// </code>
/// <para>
/// Equality is by value, span by span, so a <c>TextBlock</c> holding equal text is equal
/// and the render cache can reuse it.
/// </para>
/// </remarks>
public sealed class StyledText : IEquatable<StyledText>
{
    private readonly StyledSpan[] _spans;
    // _ends[i] is the index in PlainText just past span i: the spans' text laid end to end.
    private readonly int[] _ends;

    /// <summary>No spans: draws as an empty line.</summary>
    public static StyledText Empty { get; } = new([]);

    /// <summary>Text made of <paramref name="spans"/>, in order.</summary>
    /// <param name="spans">The spans. Copied, so changing the array later changes nothing.</param>
    public StyledText(IEnumerable<StyledSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        _spans = [.. spans];
        _ends = new int[_spans.Length];
        int end = 0;
        for (int i = 0; i < _spans.Length; i++)
        {
            end += _spans[i].Text.Length;
            _ends[i] = end;
        }
        PlainText = _spans.Length switch
        {
            0 => "",
            1 => _spans[0].Text,
            _ => string.Concat(_spans.Select(s => s.Text)),
        };
    }

    /// <summary>Text made of <paramref name="spans"/>, in order. A plain string is a span in the default style.</summary>
    /// <param name="spans">The spans.</param>
    public static StyledText Of(params StyledSpan[] spans) => new(spans);

    /// <summary>The spans, in order.</summary>
    public IReadOnlyList<StyledSpan> Spans => _spans;

    /// <summary>The spans' text joined, without styles: what is measured and wrapped.</summary>
    public string PlainText { get; }

    /// <summary>This text with <paramref name="span"/> added at the end.</summary>
    /// <param name="span">The span to add.</param>
    public StyledText Append(StyledSpan span) => new([.. _spans, span]);

    /// <summary>This text with <paramref name="text"/> added at the end in <paramref name="style"/>.</summary>
    /// <param name="text">The text to add.</param>
    /// <param name="style">Its style.</param>
    public StyledText Append(string text, Style style) => Append(new StyledSpan(text, style));

    /// <summary><paramref name="text"/> with <paramref name="span"/> added at the end.</summary>
    public static StyledText operator +(StyledText text, StyledSpan span)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Append(span);
    }

    /// <summary>The spans of <paramref name="left"/> followed by those of <paramref name="right"/>.</summary>
    public static StyledText operator +(StyledText left, StyledText right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return new([.. left._spans, .. right._spans]);
    }

    /// <summary>
    /// Cuts <paramref name="text"/> into lines and styles each by the absolute-offset
    /// <paramref name="spans"/> over the whole text: the list a model keeps for
    /// <c>TextArea.StyledLines</c> after tokenizing in <c>Update</c>. A span that crosses a
    /// line break is split at it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Lines end at <c>\n</c>, <c>\r\n</c> or <c>\r</c>, as <see cref="Core.TextAreaState"/> splits
    /// text, so line <c>i</c>'s <see cref="PlainText"/> equals line <c>i</c> of the text and
    /// the result is the right length for <c>TextArea.Lines</c> built from the same text.
    /// Text no span covers is a span in the default style. Offsets and lengths count UTF-16
    /// characters, as <c>string</c> indexes do.
    /// </para>
    /// <para>
    /// Spans need not be sorted. One that is empty, or lies outside the text, is dropped or
    /// clipped to it; where spans overlap, the one that starts first keeps the overlap and
    /// the other loses it. Line breaks themselves are never styled.
    /// </para>
    /// </remarks>
    /// <param name="text">The whole text.</param>
    /// <param name="spans">Start, length and style of each styled run in <paramref name="text"/>.</param>
    /// <returns>One <see cref="StyledText"/> per line; at least one, empty for empty text.</returns>
    public static IReadOnlyList<StyledText> Lines(
        string text, IReadOnlyList<(int Start, int Length, Style Style)> spans)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(spans);

        // Sorted, clipped and made disjoint, so one pass over the lines can consume them.
        var runs = new List<(int Start, int End, Style Style)>(spans.Count);
        foreach (var (start, length, style) in spans.OrderBy(s => s.Start))
        {
            long end = Math.Min((long)start + Math.Max(0, length), text.Length);
            int from = Math.Max(Math.Max(0, start), runs.Count > 0 ? runs[^1].End : 0);
            if (end > from) runs.Add((from, (int)end, style));
        }

        var lines = new List<StyledText>();
        int lineStart = 0, next = 0;
        while (true)
        {
            int lineEnd = lineStart;
            while (lineEnd < text.Length && text[lineEnd] is not ('\n' or '\r')) lineEnd++;

            while (next < runs.Count && runs[next].End <= lineStart) next++;
            var pieces = new List<StyledSpan>();
            int at = lineStart;
            for (int r = next; r < runs.Count && runs[r].Start < lineEnd; r++)
            {
                int from = Math.Max(runs[r].Start, lineStart), to = Math.Min(runs[r].End, lineEnd);
                if (from > at) pieces.Add(new StyledSpan(text[at..from]));
                pieces.Add(new StyledSpan(text[from..to], runs[r].Style));
                at = to;
            }
            if (at < lineEnd) pieces.Add(new StyledSpan(text[at..lineEnd]));
            lines.Add(pieces.Count == 0 ? Empty : new StyledText(pieces));

            if (lineEnd >= text.Length) return lines;
            lineStart = lineEnd + (text[lineEnd] == '\r' && lineEnd + 1 < text.Length && text[lineEnd + 1] == '\n' ? 2 : 1);
            if (lineStart >= text.Length)
            {
                lines.Add(Empty); // text ends in a break: a last, empty line
                return lines;
            }
        }
    }

    /// <summary>
    /// The span that the character at <paramref name="index"/> of <see cref="PlainText"/>
    /// belongs to, searching forward from <paramref name="from"/>: callers walk text left to
    /// right, so each lookup starts where the last one ended.
    /// </summary>
    internal int SpanAt(int index, int from = 0)
    {
        int i = Math.Max(0, from);
        while (i < _ends.Length - 1 && _ends[i] <= index) i++;
        return i;
    }

    /// <summary>
    /// The index in <see cref="PlainText"/> just past span <paramref name="index"/>.
    /// </summary>
    internal int SpanEnd(int index) => _ends[index];

    /// <summary>The style of span <paramref name="index"/>.</summary>
    internal Style StyleOf(int index) => _spans[index].Style;

    /// <inheritdoc/>
    public bool Equals(StyledText? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || other._spans.Length != _spans.Length) return false;
        for (int i = 0; i < _spans.Length; i++)
            if (!_spans[i].Equals(other._spans[i])) return false;
        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as StyledText);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var span in _spans) hash.Add(span);
        return hash.ToHashCode();
    }

    /// <summary>The plain text, for debugging.</summary>
    public override string ToString() => PlainText;
}
