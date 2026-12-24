using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ConsoleForge.Layout;

/// <summary>
/// Terminal-aware text utilities: visual column width, truncation, and padding
/// that correctly handle multi-byte Unicode characters and wide glyphs
/// (CJK ideographs, full-width forms, emoji) which occupy 2 terminal columns.
/// </summary>
/// <remarks>
/// <b>Grapheme clusters</b> — Text is measured one extended grapheme cluster at a time,
/// as a terminal with grapheme clustering (mode 2027, Ghostty's default) draws it: a
/// cluster is one cell, 1 or 2 columns wide, never split by truncation or wrapping. A ZWJ
/// sequence, an emoji with a skin-tone modifier and a flag are each 2 columns, not the
/// sum of their parts. Segmentation is .NET's, corrected where it differs from ghostty's
/// (Unicode 18, tailored): a virama joins the consonant after it, so a conjunct such as
/// क्षि is one cluster, and a skin-tone modifier joins only an emoji that takes one, so
/// a🏽 is two.
/// <para>
/// <b>Performance</b> — All methods use <see cref="Ascii"/>.<c>IsValid</c> (SIMD-vectorized in
/// .NET 8) as the primary fast-path gate. For pure-ASCII strings (the common case for
/// widget labels and UI text) the hot path degenerates to a single vectorized scan plus
/// O(1) arithmetic — no Rune enumeration, no <see cref="StringBuilder"/> allocation.
/// </para>
/// </remarks>
public static class TextUtils
{
    // ── Grapheme clusters ─────────────────────────────────────────────────────

    /// <summary>
    /// Length in chars of the grapheme cluster at the start of <paramref name="text"/>,
    /// with its width in <paramref name="width"/>. The one cluster rule: VisualWidth,
    /// truncation, wrapping and <c>RenderContext.Write</c> all step through text with it.
    /// </summary>
    /// <remarks>
    /// <see cref="StringInfo.GetNextTextElementLength(ReadOnlySpan{char})"/> is the span
    /// overload: allocation-free, unlike the string-based enumerators. Control characters
    /// are clusters of their own (UAX #29 GB4/GB5), so a mark after one starts a new,
    /// zero-width cluster — which draws nothing, as it did when marks were joined per rune.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int NextCluster(ReadOnlySpan<char> text, out int width)
    {
        if (IsSingleCharCluster(text))
        {
            width = RuneDisplayWidth(new Rune(text[0]));
            return 1;
        }
        return NextMultiCharCluster(text, out width);
    }

    // Kept out of line so the single-char path above inlines into the walkers.
    private static int NextMultiCharCluster(ReadOnlySpan<char> text, out int width)
    {
        // .NET's segmentation, then ghostty's two differences from it: a stray emoji
        // modifier splits off, and a virama joins the consonant after it.
        int length = GraphemeTailoring.SplitAtStrayModifier(text[..StringInfo.GetNextTextElementLength(text)]);
        while (length < text.Length && GraphemeTailoring.JoinsNext(text[..length], text[length..]))
        {
            var rest = text[length..];
            length += GraphemeTailoring.SplitAtStrayModifier(rest[..StringInfo.GetNextTextElementLength(rest)]);
        }
        width = ClusterWidth(text[..length]);
        return length;
    }

    /// <summary>
    /// True when the cluster at the start of <paramref name="text"/> is its first char
    /// alone, decided from the two chars without the full segmentation.
    /// </summary>
    /// <remarks>
    /// Most non-ASCII text — box drawing, CJK, accented Latin — is one char per cluster,
    /// and <see cref="StringInfo.GetNextTextElementLength(ReadOnlySpan{char})"/> costs
    /// over twice the old per-rune walk on it (its own fast path covers ASCII pairs only).
    /// A lone char is its own cluster. Otherwise the break is certain when the second
    /// char's Grapheme_Cluster_Break is Other or Control and the first is not one that
    /// joins whatever follows (CR before LF, a Prepend). Anything less certain takes the full rule. Pinned against .NET for every
    /// BMP char by <c>TextUtilsTests</c>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsSingleCharCluster(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty) return false;
        char first = text[0];
        if (char.IsSurrogate(first)) return false;
        if (text.Length == 1) return true; // a border glyph, a lone CJK character
        // CR and a Prepend join what follows; so may a virama, when a consonant follows.
        if (first == '\r' || IsPrepend(first) || GraphemeTailoring.IsLinker(first)) return false;
        char next = text[1];
        return next < 0x300 || NeverExtends(next);
    }

    /// <summary>
    /// Grapheme_Cluster_Break=Prepend in the BMP, as the runtime's segmentation has it
    /// (the same on .NET 8 and 10; the all-BMP test against <c>StringInfo</c> pins it):
    /// these join whatever follows (GB9b). The rest are astral, so surrogates.
    /// </summary>
    private static bool IsPrepend(char c) =>
        c is (>= '\u0600' and <= '\u0605') or '\u06DD' or '\u070F'
            or '\u0890' or '\u0891' or '\u08E2' or '\u0D4E';

    /// <summary>
    /// Whether a grapheme cluster always breaks before <paramref name="c"/>, given the
    /// char before it is not CR or a Prepend: Grapheme_Cluster_Break Other or Control.
    /// </summary>
    private static bool NeverExtends(char c)
    {
        // Below U+0300 everything is a letter, digit, symbol or control: Other or Control.
        if (c < 0x300) return true;

        // Arrows through miscellaneous symbols (box drawing, blocks, shapes, dingbats)
        // and the CJK ideograph blocks hold no marks, joiners or Hangul: all Other.
        if (c is (>= '\u2190' and <= '\u2BFF') or (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF'))
            return true;
        if (char.IsSurrogate(c)) return false;

        switch (CharUnicodeInfo.GetUnicodeCategory(c))
        {
            case UnicodeCategory.UppercaseLetter:
            case UnicodeCategory.LowercaseLetter:
            case UnicodeCategory.TitlecaseLetter:
            case UnicodeCategory.DecimalDigitNumber:
            case UnicodeCategory.LetterNumber:
            case UnicodeCategory.OtherNumber:
            case UnicodeCategory.ConnectorPunctuation:
            case UnicodeCategory.DashPunctuation:
            case UnicodeCategory.OpenPunctuation:
            case UnicodeCategory.ClosePunctuation:
            case UnicodeCategory.InitialQuotePunctuation:
            case UnicodeCategory.FinalQuotePunctuation:
            case UnicodeCategory.OtherPunctuation:
            case UnicodeCategory.MathSymbol:
            case UnicodeCategory.CurrencySymbol:
            case UnicodeCategory.OtherSymbol:
            case UnicodeCategory.SpaceSeparator:
            case UnicodeCategory.LineSeparator:
            case UnicodeCategory.ParagraphSeparator:
            case UnicodeCategory.Control:
                return true;
            case UnicodeCategory.OtherLetter:
                // Hangul jamo and syllables join each other (GB6–GB8); Thai and Lao SARA
                // AM are SpacingMarks; U+0D4E is a Prepend.
                return c is not (>= '\u1100' and <= '\u11FF')
                    and not (>= '\uA960' and <= '\uA97F')
                    and not (>= '\uAC00' and <= '\uD7FF')
                    and not '\u0E33' and not '\u0EB3' and not '\u0D4E';
            default:
                return false; // marks, modifiers, format characters: the full rule decides
        }
    }

    /// <summary>
    /// Columns one grapheme cluster occupies: 0, 1 or 2.
    /// </summary>
    /// <remarks>
    /// Ghostty's rule with mode 2027 on: the cluster starts at its first code point's
    /// width and becomes 2 when anything after it would take a column of its own — a
    /// spacing mark, a pictograph joined by ZWJ, an emoji modifier. VS16 makes it 2 and
    /// VS15 makes it 1, but only straight after a code point listed in
    /// emoji-variation-sequences.txt. A cell is never wider than 2, so the parts never
    /// add beyond that. A regional indicator is 2 alone or paired: terminals draw a lone
    /// one as a wide letter and a pair as one flag.
    /// </remarks>
    internal static int ClusterWidth(ReadOnlySpan<char> cluster)
    {
        if (cluster.IsEmpty) return 0;
        Rune.DecodeFromUtf16(cluster, out Rune first, out int consumed);

        int width = IsRegionalIndicator(first) ? 2 : RuneDisplayWidth(first);

        // A lone rune, the overwhelmingly common case outside emoji.
        if (consumed == cluster.Length) return width;

        // Ghostty's graphemeWidthEffect, applied rune by rune. A variation selector acts
        // only on a code point that has variation sequences: VS16 makes the cell wide,
        // VS15 narrow (⌚︎ is 1), and either one after any other code point — 'a', 'é',
        // or another selector — is ignored and does not become the new predecessor.
        Rune prev = first;
        foreach (Rune r in cluster[consumed..].EnumerateRunes())
        {
            if (r.Value is VariationSelector16 or VariationSelector15)
            {
                if (!IsEmojiVariationBase(prev)) continue;
                width = r.Value == VariationSelector16 ? 2 : 1;
            }
            else if (RuneDisplayWidth(r) > 0)
            {
                // Takes a column of its own outside a cluster — a spacing mark, a
                // ZWJ-joined pictograph, an emoji modifier — so the cell goes wide.
                width = 2;
            }
            prev = r;
        }
        return width;
    }

    /// <summary>
    /// The first rune of <paramref name="cluster"/> when it is narrow on its own and the
    /// cluster is wide only because of what follows it — the glyph a renderer can still
    /// draw in one column when the cluster's right half has no room.
    /// </summary>
    internal static bool TryGetNarrowBase(ReadOnlySpan<char> cluster, out int baseLength)
    {
        Rune.DecodeFromUtf16(cluster, out Rune first, out baseLength);
        return RuneDisplayWidth(first) == 1 && !IsRegionalIndicator(first);
    }

    private static bool IsRegionalIndicator(Rune rune) => rune.Value is >= 0x1F1E6 and <= 0x1F1FF;

    /// <summary>
    /// Width of <paramref name="text"/> from <paramref name="start"/>, which must begin a
    /// grapheme cluster.
    /// </summary>
    private static int ClusterWidthFrom(ReadOnlySpan<char> text, int start)
    {
        int width = 0;
        for (int i = start; i < text.Length;)
        {
            i += NextCluster(text[i..], out int w);
            width += w;
        }
        return width;
    }

    /// <summary>
    /// Where cluster walking starts after a printable-ASCII prefix of
    /// <paramref name="asciiLength"/> chars: on the prefix's last char, which may be the
    /// base the non-ASCII text extends (a keycap's digit, a letter with a combining mark).
    /// Printable ASCII never extends what precedes it, so earlier chars are one column each.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClusterStart(int asciiLength) => asciiLength > 0 ? asciiLength - 1 : 0;

    // ── Blanks ────────────────────────────────────────────────────────────────

    private const int MaxCachedSpaces = 512;
    private static readonly string?[] SpaceStrings = new string?[MaxCachedSpaces + 1];

    /// <summary>
    /// A string of <paramref name="count"/> spaces, shared rather than allocated: widgets
    /// fill their background a row at a time on every frame they render.
    /// </summary>
    /// <remarks>
    /// Cached per length up to 512 columns, which is wider than any real terminal row; a
    /// longer request allocates. The cache only ever holds immutable strings, so a race
    /// that builds the same one twice is harmless.
    /// </remarks>
    public static string Spaces(int count)
    {
        if (count <= 0) return string.Empty;
        if (count > MaxCachedSpaces) return new string(' ', count);
        return SpaceStrings[count] ??= new string(' ', count);
    }

    /// <summary>
    /// Whether <paramref name="text"/> is one of the strings <see cref="Spaces"/> shares, told by
    /// its identity: a renderer can then fill cells without reading it. False for other blanks.
    /// </summary>
    internal static bool IsSharedSpaces(string text) =>
        text.Length is > 0 and <= MaxCachedSpaces && ReferenceEquals(text, SpaceStrings[text.Length]);

    // ── Visual width ──────────────────────────────────────────────────────────

    // The fast paths below count one column per char, which holds for printable ASCII
    // only. A control character occupies no column (a tab, one), so text holding any
    // takes the rune path, where RuneDisplayWidth says so — otherwise "ab\r" measures
    // three columns here and draws two.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPrintableAscii(char c) => c is >= ' ' and < '\x7F';

    // A plain loop, not IndexOfAnyExceptInRange: that generic API's type tests box its
    // arguments until the JIT tiers it up, which made Measure allocate 96 bytes a call in
    // a cold process.
    internal static bool IsPrintableAscii(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
            if (!IsPrintableAscii(c)) return false;
        return true;
    }


    /// <summary>
    /// Returns the number of terminal columns occupied by <paramref name="text"/>.
    /// Printable ASCII strings return <c>text.Length</c> via a single SIMD scan.
    /// Otherwise each grapheme cluster counts as one cell of 1 or 2 columns: wide
    /// characters (CJK, full-width, emoji) and multi-rune emoji (ZWJ sequences, skin
    /// tones, flags, VS16 or keycap sequences) are 2, combining marks add nothing, and
    /// control characters count 0 except a tab, which counts 1.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int VisualWidth(string text)
    {
        if (IsPrintableAscii(text)) return text.Length;
        return VisualWidth(text.AsSpan());
    }

    /// <summary>
    /// Returns the number of terminal columns occupied by the span, measured as
    /// <see cref="VisualWidth(string)"/> does.
    /// </summary>
    public static int VisualWidth(ReadOnlySpan<char> text)
    {
        // Span overload: manual ASCII scan (no string.IsAscii overload for spans in net8).
        int i = 0;
        while (i < text.Length && IsPrintableAscii(text[i])) i++;
        if (i == text.Length) return text.Length;

        int start = ClusterStart(i);
        return start + ClusterWidthFrom(text, start);
    }

    // ── Truncation ───────────────────────────────────────────────────────────

    /// <summary>
    /// Truncates <paramref name="text"/> so its visual width does not exceed
    /// <paramref name="maxWidth"/> terminal columns.
    /// Returns the original string reference unchanged when it already fits.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string TruncateToWidth(string text, int maxWidth)
    {
        if (maxWidth <= 0) return string.Empty;

        if (IsPrintableAscii(text))
            return text.Length <= maxWidth ? text : text[..maxWidth];

        // Non-ASCII: scan the ASCII prefix char-by-char, then walk clusters. Reaching
        // maxWidth on an ASCII char means the cluster before it has ended: ASCII never
        // extends one.
        int i = 0;
        while (i < text.Length && IsPrintableAscii(text[i]))
        {
            if (i >= maxWidth) return text[..maxWidth];
            i++;
        }
        if (i == text.Length) return text;

        var span  = text.AsSpan();
        int chars = ClusterStart(i);
        int width = chars;
        while (chars < span.Length)
        {
            int length = NextCluster(span[chars..], out int cw);
            if (width + cw > maxWidth) break;
            width += cw;
            chars += length;
        }
        return chars >= text.Length ? text : text[..chars];
    }

    // ── Padding ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Right-pads or truncates <paramref name="text"/> so its visual width equals exactly
    /// <paramref name="targetWidth"/> terminal columns.
    /// Wide characters that would overflow by exactly 1 column have a space substituted.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string FitToWidth(string text, int targetWidth)
    {
        if (targetWidth <= 0) return string.Empty;

        if (IsPrintableAscii(text))
        {
            if (text.Length == targetWidth) return text;
            if (text.Length  > targetWidth) return text[..targetWidth];
            return text.PadRight(targetWidth);
        }

        // Non-ASCII general path, a grapheme cluster at a time.
        var sb    = new StringBuilder(targetWidth + 4);
        var span  = text.AsSpan();
        int width = 0;

        for (int i = 0; i < span.Length;)
        {
            int length = NextCluster(span[i..], out int cw);
            if (width + cw > targetWidth)
            {
                if (cw == 2 && width + 1 == targetWidth)
                {
                    sb.Append(' ');
                    width++;
                }
                break;
            }
            sb.Append(span.Slice(i, length));
            width += cw;
            i     += length;
        }

        while (width < targetWidth) { sb.Append(' '); width++; }
        return sb.ToString();
    }

    // ── Wrap ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Splits <paramref name="text"/> into lines of at most <paramref name="width"/>
    /// terminal columns. Hard newlines in the source always produce a line break.
    /// </summary>
    public static List<string> WrapToWidth(string text, int width) =>
        WrapToWidth(text, width, int.MaxValue);

    /// <summary>
    /// <see cref="WrapToWidth(string, int)"/> that stops once it has
    /// <paramref name="maxLines"/> lines, so a widget that draws only some of them does not
    /// wrap the rest. The lines it returns are the first ones of the unlimited wrap: the
    /// limit never changes where an earlier line breaks.
    /// </summary>
    internal static List<string> WrapToWidth(string text, int width, int maxLines)
    {
        var result = new List<string>();
        if (width <= 0 || maxLines <= 0) return result;

        // Walks the text with IndexOf rather than Split('\n'), which would build every
        // source line up front, the very work the limit exists to skip.
        int lineStart = 0;
        while (true)
        {
            int newline = text.IndexOf('\n', lineStart);
            int lineEnd = newline < 0 ? text.Length : newline;
            var rawLine = text.AsSpan(lineStart, lineEnd - lineStart);

            if (rawLine.Length == 0)
            {
                result.Add("");
                if (result.Count >= maxLines) return result;
            }
            else if (IsPrintableAscii(rawLine))
            {
                // Pure ASCII fast path.
                var rem = rawLine;
                while (rem.Length > width)
                {
                    result.Add(rem[..width].ToString());
                    if (result.Count >= maxLines) return result;
                    rem = rem[width..];
                }
                result.Add(rem.ToString());
                if (result.Count >= maxLines) return result;
            }
            else
            {
                // General path: wrap between grapheme clusters, never inside one.
                var sb   = new StringBuilder(width + 4);
                int col  = 0;
                for (int i = 0; i < rawLine.Length;)
                {
                    int length = NextCluster(rawLine[i..], out int cw);
                    if (col + cw > width)
                    {
                        result.Add(sb.ToString());
                        if (result.Count >= maxLines) return result;
                        sb.Clear();
                        col = 0;
                    }
                    sb.Append(rawLine.Slice(i, length));
                    col += cw;
                    i   += length;
                }
                if (sb.Length > 0 || col == 0)
                {
                    result.Add(sb.ToString());
                    if (result.Count >= maxLines) return result;
                }
            }

            if (newline < 0) break;
            lineStart = newline + 1;
        }
        return result;
    }

    /// <summary>
    /// Where <see cref="WrapToWidth(string, int)"/> would break <paramref name="text"/>: each line as a
    /// start index and length into <paramref name="text"/>, line breaks excluded. Styled
    /// text wraps with it, so the lines can be drawn span by span from the original string.
    /// </summary>
    /// <remarks>
    /// The same rule as <see cref="WrapToWidth(string, int)"/>, which stays a separate copy because it
    /// is the plain <c>TextBlock</c>'s per-frame path; the two are pinned together by a
    /// property test over arbitrary strings and widths. <paramref name="maxLines"/> stops
    /// it early, as in <see cref="WrapToWidth(string, int, int)"/>.
    /// </remarks>
    internal static List<(int Start, int Length)> WrapRanges(string text, int width, int maxLines = int.MaxValue)
    {
        var result = new List<(int Start, int Length)>();
        if (width <= 0 || maxLines <= 0) return result;

        int lineStart = 0;
        while (true)
        {
            int newline = text.IndexOf('\n', lineStart);
            int lineEnd = newline < 0 ? text.Length : newline;
            var line = text.AsSpan(lineStart, lineEnd - lineStart);

            if (line.Length == 0)
            {
                result.Add((lineStart, 0));
            }
            else if (IsPrintableAscii(line))
            {
                // Every char a one-column cluster: fixed-width chunks, as WrapToWidth cuts them.
                for (int start = 0; start < line.Length; start += width)
                {
                    result.Add((lineStart + start, Math.Min(width, line.Length - start)));
                    if (result.Count >= maxLines) return result;
                }
            }
            else
            {
                // Between grapheme clusters, never inside one; for ASCII every char is a
                // one-column cluster, which is WrapToWidth's fixed-width chunking.
                int start = 0, col = 0;
                for (int i = 0; i < line.Length;)
                {
                    int length = NextCluster(line[i..], out int cw);
                    if (col + cw > width)
                    {
                        result.Add((lineStart + start, i - start));
                        if (result.Count >= maxLines) return result;
                        start = i;
                        col = 0;
                    }
                    col += cw;
                    i   += length;
                }
                if (start < line.Length || col == 0) result.Add((lineStart + start, line.Length - start));
            }

            if (result.Count >= maxLines) return result;

            if (newline < 0) break;
            lineStart = newline + 1;
        }
        return result;
    }

    /// <summary>
    /// How many lines <see cref="WrapToWidth(string, int)"/> would produce, and how wide the widest of
    /// them would be, without building any of them.
    /// </summary>
    /// <remarks>
    /// This exists for <c>IMeasurable.Measure</c>, which runs during layout on every frame
    /// and only needs the shape of the wrap, not its text. Materialising the lines there
    /// cost 320 bytes per <c>TextBlock</c> per frame for strings that were discarded and
    /// rebuilt by <c>Render</c> moments later.
    /// <para>
    /// It must stay in agreement with <see cref="WrapToWidth(string, int)"/>; the two are pinned
    /// together by tests over a corpus of strings and widths.
    /// </para>
    /// </remarks>
    /// <param name="text">The text that would be wrapped.</param>
    /// <param name="width">Column budget per line.</param>
    /// <param name="widestLine">Receives the visual width of the widest wrapped line.</param>
    /// <returns>The number of wrapped lines.</returns>
    public static int MeasureWrapped(string text, int width, out int widestLine)
    {
        widestLine = 0;
        if (width <= 0) return 0;

        int lines = 0;
        var remaining = text.AsSpan();

        while (true)
        {
            int newline = remaining.IndexOf('\n');
            var rawLine = newline < 0 ? remaining : remaining[..newline];

            if (rawLine.Length == 0)
            {
                // An empty source line still occupies a row.
                lines++;
            }
            else if (IsPrintableAscii(rawLine))
            {
                // ASCII is one column per char, so the chunk count is arithmetic:
                // WrapToWidth emits a chunk per full width, then the remainder.
                lines += ((rawLine.Length - 1) / width) + 1;
                widestLine = Math.Max(widestLine, Math.Min(rawLine.Length, width));
            }
            else
            {
                int col = 0, pending = 0;
                for (int i = 0; i < rawLine.Length;)
                {
                    i += NextCluster(rawLine[i..], out int clusterWidth);
                    if (col + clusterWidth > width)
                    {
                        lines++;
                        widestLine = Math.Max(widestLine, col);
                        col = 0;
                    }
                    col     += clusterWidth;
                    pending += 1;
                }
                if (pending > 0 || col == 0)
                {
                    lines++;
                    widestLine = Math.Max(widestLine, col);
                }
            }

            if (newline < 0) break;
            remaining = remaining[(newline + 1)..];
        }

        return lines;
    }

    /// <summary>
    /// Word-wraps <paramref name="text"/> to <paramref name="width"/> columns: a line breaks
    /// at the last run of spaces that lets it fit, the run is dropped, and a word wider than
    /// the whole line is broken between grapheme clusters instead. Hard newlines always
    /// break. Indentation at the start of a source line is kept; a continuation line
    /// starts at its first word.
    /// </summary>
    /// <remarks>
    /// The one copy of the rule: <c>TextBlock</c> draws from the ranges it fills and
    /// measures from the count and widest line it returns, so the two cannot disagree.
    /// Pass <c>null</c> for <paramref name="ranges"/> to measure without building the lines.
    /// <paramref name="maxLines"/> stops it early; the lines it gives are the first ones of
    /// the unlimited wrap.
    /// </remarks>
    /// <returns>The number of lines (at most <paramref name="maxLines"/>).</returns>
    internal static int WrapWords(
        string text, int width, int maxLines, List<(int Start, int Length)>? ranges, out int widestLine)
    {
        widestLine = 0;
        if (width <= 0 || maxLines <= 0) return 0;
        int count = 0, widest = 0;

        bool Emit(int start, int end, int cols)
        {
            ranges?.Add((start, end - start));
            if (cols > widest) widest = cols;
            return ++count >= maxLines;
        }

        int lineStart = 0;
        while (true)
        {
            int newline = text.IndexOf('\n', lineStart);
            int lineEnd = newline < 0 ? text.Length : newline;
            var line = text.AsSpan(lineStart, lineEnd - lineStart);

            if (line.Length == 0)
            {
                if (Emit(lineStart, lineStart, 0)) { widestLine = widest; return count; }
            }
            else
            {
                int start = 0, col = 0;
                // The last run of spaces on this line: where it began and how wide the text
                // before it is. -1 when there is none, or only an indent before it.
                int runStart = -1, colAtRun = 0, runEnd = 0, colAtRunEnd = 0;
                bool inRun = false;
                for (int i = 0; i < line.Length;)
                {
                    int length = NextCluster(line[i..], out int cw);
                    if (length == 1 && line[i] == ' ')
                    {
                        // Spaces never overflow: a run at the end of a line is dropped.
                        if (!inRun)
                        {
                            inRun = true;
                            runStart = i > start ? i : -1;
                            colAtRun = col;
                        }
                        col += cw;
                        i += length;
                        continue;
                    }
                    if (inRun)
                    {
                        inRun = false;
                        runEnd = i;
                        colAtRunEnd = col;
                    }

                    if (col + cw > width)
                    {
                        if (runStart >= 0)
                        {
                            if (Emit(lineStart + start, lineStart + runStart, colAtRun)) { widestLine = widest; return count; }
                            // The word after the run opens the next line.
                            start = runEnd;
                            col -= colAtRunEnd;
                            runStart = -1;
                            col += cw;
                            i += length;
                            continue;
                        }
                        else if (i > start && !AllSpaces(line[start..i]))
                        {
                            if (Emit(lineStart + start, lineStart + i, col)) { widestLine = widest; return count; }
                        }
                        // Otherwise only an indent precedes the word; it is dropped to give the word room.
                        start = i;
                        col = 0;
                        runStart = -1;
                    }
                    col += cw;
                    i += length;
                }

                int end = line.Length;
                if (inRun && runStart >= 0 && col > width) { end = runStart; col = colAtRun; }
                // Nothing but spaces from start to the end of the line: keep what fits. A space
                // is one column, so the first `width` of them are exactly the row.
                else if (inRun && runStart < 0 && col > width) { end = start + width; col = width; }
                if (Emit(lineStart + start, lineStart + end, Math.Min(col, width))) { widestLine = widest; return count; }
            }

            if (newline < 0) break;
            lineStart = newline + 1;
        }

        widestLine = widest;
        return count;
    }

    private static bool AllSpaces(ReadOnlySpan<char> s)
    {
        foreach (var c in s) if (c != ' ') return false;
        return true;
    }

    // ── Rune width ────────────────────────────────────────────────────────────

    /// <summary>
    /// U+FE0F VARIATION SELECTOR-16. Occupies no column of its own, but forces the
    /// grapheme cluster it ends into emoji presentation, which terminals render 2 columns
    /// wide. See <see cref="VisualWidth(string)"/>.
    /// </summary>
    public const int VariationSelector16 = 0xFE0F;

    /// <summary>
    /// U+FE0E VARIATION SELECTOR-15. Asks for text presentation, so a code point that
    /// defaults to emoji (⌚, U+231A) draws in one column. See <see cref="VisualWidth(string)"/>.
    /// </summary>
    internal const int VariationSelector15 = 0xFE0E;

    /// <summary>
    /// Code points that take variation selectors — the bases of
    /// emoji-variation-sequences.txt — as flat <c>[start, end]</c> pairs, sorted and
    /// non-overlapping. Unicode 18.0.0, the version libghostty-vt 1.0.2 is built from
    /// (its uucode dependency's <c>ucd/emoji</c>), so selector widths agree with the
    /// differential tests. Generated by <c>tools/unicode/emoji-vs-bases.py</c>; do not
    /// hand-edit.
    /// </summary>
    private static readonly int[] EmojiVariationBases =
    [
    // emoji-variation-sequences.txt, Unicode 18.0.0: 371 bases, 183 ranges.
        0x00023, 0x00023, 0x0002A, 0x0002A, 0x00030, 0x00039, 0x000A9, 0x000A9, 0x000AE, 0x000AE, 0x0203C, 0x0203C,
        0x02049, 0x02049, 0x02122, 0x02122, 0x02139, 0x02139, 0x02194, 0x02199, 0x021A9, 0x021AA, 0x0231A, 0x0231B,
        0x02328, 0x02328, 0x023CF, 0x023CF, 0x023E9, 0x023F3, 0x023F8, 0x023FA, 0x024C2, 0x024C2, 0x025AA, 0x025AB,
        0x025B6, 0x025B6, 0x025C0, 0x025C0, 0x025FB, 0x025FE, 0x02600, 0x02604, 0x0260E, 0x0260E, 0x02611, 0x02611,
        0x02614, 0x02615, 0x02618, 0x02618, 0x0261D, 0x0261D, 0x02620, 0x02620, 0x02622, 0x02623, 0x02626, 0x02626,
        0x0262A, 0x0262A, 0x0262E, 0x0262F, 0x02638, 0x0263A, 0x02640, 0x02640, 0x02642, 0x02642, 0x02648, 0x02653,
        0x0265F, 0x02660, 0x02663, 0x02663, 0x02665, 0x02666, 0x02668, 0x02668, 0x0267B, 0x0267B, 0x0267E, 0x0267F,
        0x02692, 0x02697, 0x02699, 0x02699, 0x0269B, 0x0269C, 0x026A0, 0x026A1, 0x026A7, 0x026A7, 0x026AA, 0x026AB,
        0x026B0, 0x026B1, 0x026BD, 0x026BE, 0x026C4, 0x026C5, 0x026C8, 0x026C8, 0x026CE, 0x026CF, 0x026D1, 0x026D1,
        0x026D3, 0x026D4, 0x026E9, 0x026EA, 0x026F0, 0x026F5, 0x026F7, 0x026FA, 0x026FD, 0x026FD, 0x02702, 0x02702,
        0x02705, 0x02705, 0x02708, 0x0270D, 0x0270F, 0x0270F, 0x02712, 0x02712, 0x02714, 0x02714, 0x02716, 0x02716,
        0x0271D, 0x0271D, 0x02721, 0x02721, 0x02728, 0x02728, 0x02733, 0x02734, 0x02744, 0x02744, 0x02747, 0x02747,
        0x0274C, 0x0274C, 0x0274E, 0x0274E, 0x02753, 0x02755, 0x02757, 0x02757, 0x02763, 0x02764, 0x02795, 0x02797,
        0x027A1, 0x027A1, 0x027B0, 0x027B0, 0x027BF, 0x027BF, 0x02934, 0x02935, 0x02B05, 0x02B07, 0x02B1B, 0x02B1C,
        0x02B50, 0x02B50, 0x02B55, 0x02B55, 0x03030, 0x03030, 0x0303D, 0x0303D, 0x03297, 0x03297, 0x03299, 0x03299,
        0x1F004, 0x1F004, 0x1F170, 0x1F171, 0x1F17E, 0x1F17F, 0x1F202, 0x1F202, 0x1F21A, 0x1F21A, 0x1F22F, 0x1F22F,
        0x1F237, 0x1F237, 0x1F30D, 0x1F30F, 0x1F315, 0x1F315, 0x1F31C, 0x1F31C, 0x1F321, 0x1F321, 0x1F324, 0x1F32C,
        0x1F336, 0x1F336, 0x1F378, 0x1F378, 0x1F37D, 0x1F37D, 0x1F393, 0x1F393, 0x1F396, 0x1F397, 0x1F399, 0x1F39B,
        0x1F39E, 0x1F39F, 0x1F3A7, 0x1F3A7, 0x1F3AC, 0x1F3AE, 0x1F3C2, 0x1F3C2, 0x1F3C4, 0x1F3C4, 0x1F3C6, 0x1F3C6,
        0x1F3CA, 0x1F3CE, 0x1F3D4, 0x1F3E0, 0x1F3ED, 0x1F3ED, 0x1F3F3, 0x1F3F3, 0x1F3F5, 0x1F3F5, 0x1F3F7, 0x1F3F7,
        0x1F408, 0x1F408, 0x1F415, 0x1F415, 0x1F41F, 0x1F41F, 0x1F426, 0x1F426, 0x1F43F, 0x1F43F, 0x1F441, 0x1F442,
        0x1F446, 0x1F449, 0x1F44D, 0x1F44E, 0x1F453, 0x1F453, 0x1F46A, 0x1F46A, 0x1F47D, 0x1F47D, 0x1F4A3, 0x1F4A3,
        0x1F4B0, 0x1F4B0, 0x1F4B3, 0x1F4B3, 0x1F4BB, 0x1F4BB, 0x1F4BF, 0x1F4BF, 0x1F4CB, 0x1F4CB, 0x1F4DA, 0x1F4DA,
        0x1F4DF, 0x1F4DF, 0x1F4E4, 0x1F4E6, 0x1F4EA, 0x1F4ED, 0x1F4F7, 0x1F4F7, 0x1F4F9, 0x1F4FB, 0x1F4FD, 0x1F4FD,
        0x1F508, 0x1F508, 0x1F50D, 0x1F50D, 0x1F512, 0x1F513, 0x1F549, 0x1F54A, 0x1F550, 0x1F567, 0x1F56F, 0x1F570,
        0x1F573, 0x1F579, 0x1F587, 0x1F587, 0x1F58A, 0x1F58D, 0x1F590, 0x1F590, 0x1F5A5, 0x1F5A5, 0x1F5A8, 0x1F5A8,
        0x1F5B1, 0x1F5B2, 0x1F5BC, 0x1F5BC, 0x1F5C2, 0x1F5C4, 0x1F5D1, 0x1F5D3, 0x1F5DC, 0x1F5DE, 0x1F5E1, 0x1F5E1,
        0x1F5E3, 0x1F5E3, 0x1F5E8, 0x1F5E8, 0x1F5EF, 0x1F5EF, 0x1F5F3, 0x1F5F3, 0x1F5FA, 0x1F5FA, 0x1F610, 0x1F610,
        0x1F687, 0x1F687, 0x1F68D, 0x1F68D, 0x1F691, 0x1F691, 0x1F694, 0x1F694, 0x1F698, 0x1F698, 0x1F6AD, 0x1F6AD,
        0x1F6B2, 0x1F6B2, 0x1F6B9, 0x1F6BA, 0x1F6BC, 0x1F6BC, 0x1F6CB, 0x1F6CB, 0x1F6CD, 0x1F6CF, 0x1F6E0, 0x1F6E5,
        0x1F6E9, 0x1F6E9, 0x1F6F0, 0x1F6F0, 0x1F6F3, 0x1F6F3,
    ];

    internal static bool IsEmojiVariationBase(Rune rune)
    {
        int v = rune.Value;
        var ranges = EmojiVariationBases;
        int lo = 0, hi = (ranges.Length / 2) - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int i   = mid * 2;
            if (v < ranges[i])          hi = mid - 1;
            else if (v > ranges[i + 1]) lo = mid + 1;
            else return true;
        }
        return false;
    }

    /// <summary>
    /// Codepoint ranges whose display width is not 1, as flat
    /// <c>[start, end, width]</c> triples sorted by <c>start</c> and non-overlapping.
    /// Width is <c>0</c> for combining marks and control/format characters, <c>2</c>
    /// for East_Asian_Width Wide and Fullwidth.
    /// <para>
    /// Generated from the Unicode Character Database (UnicodeData.txt +
    /// EastAsianWidth.txt, Unicode 16.0). Ranges below U+0300 are handled by the
    /// early-outs in <see cref="RuneDisplayWidth"/> and omitted here.
    /// Do not hand-edit: regenerate from the UCD when bumping Unicode versions.
    /// </para>
    /// </summary>
    private static readonly int[] NonNarrowRanges =
    [
        0x00300, 0x0036F, 0, 0x00483, 0x00489, 0, 0x00591, 0x005BD, 0,
        0x005BF, 0x005BF, 0, 0x005C1, 0x005C2, 0, 0x005C4, 0x005C5, 0,
        0x005C7, 0x005C7, 0, 0x00600, 0x00605, 0, 0x00610, 0x0061A, 0,
        0x0061C, 0x0061C, 0, 0x0064B, 0x0065F, 0, 0x00670, 0x00670, 0,
        0x006D6, 0x006DD, 0, 0x006DF, 0x006E4, 0, 0x006E7, 0x006E8, 0,
        0x006EA, 0x006ED, 0, 0x0070F, 0x0070F, 0, 0x00711, 0x00711, 0,
        0x00730, 0x0074A, 0, 0x007A6, 0x007B0, 0, 0x007EB, 0x007F3, 0,
        0x007FD, 0x007FD, 0, 0x00816, 0x00819, 0, 0x0081B, 0x00823, 0,
        0x00825, 0x00827, 0, 0x00829, 0x0082D, 0, 0x00859, 0x0085B, 0,
        0x00890, 0x00891, 0, 0x00897, 0x0089F, 0, 0x008CA, 0x00902, 0,
        0x0093A, 0x0093A, 0, 0x0093C, 0x0093C, 0, 0x00941, 0x00948, 0,
        0x0094D, 0x0094D, 0, 0x00951, 0x00957, 0, 0x00962, 0x00963, 0,
        0x00981, 0x00981, 0, 0x009BC, 0x009BC, 0, 0x009C1, 0x009C4, 0,
        0x009CD, 0x009CD, 0, 0x009E2, 0x009E3, 0, 0x009FE, 0x009FE, 0,
        0x00A01, 0x00A02, 0, 0x00A3C, 0x00A3C, 0, 0x00A41, 0x00A42, 0,
        0x00A47, 0x00A48, 0, 0x00A4B, 0x00A4D, 0, 0x00A51, 0x00A51, 0,
        0x00A70, 0x00A71, 0, 0x00A75, 0x00A75, 0, 0x00A81, 0x00A82, 0,
        0x00ABC, 0x00ABC, 0, 0x00AC1, 0x00AC5, 0, 0x00AC7, 0x00AC8, 0,
        0x00ACD, 0x00ACD, 0, 0x00AE2, 0x00AE3, 0, 0x00AFA, 0x00AFF, 0,
        0x00B01, 0x00B01, 0, 0x00B3C, 0x00B3C, 0, 0x00B3F, 0x00B3F, 0,
        0x00B41, 0x00B44, 0, 0x00B4D, 0x00B4D, 0, 0x00B55, 0x00B56, 0,
        0x00B62, 0x00B63, 0, 0x00B82, 0x00B82, 0, 0x00BC0, 0x00BC0, 0,
        0x00BCD, 0x00BCD, 0, 0x00C00, 0x00C00, 0, 0x00C04, 0x00C04, 0,
        0x00C3C, 0x00C3C, 0, 0x00C3E, 0x00C40, 0, 0x00C46, 0x00C48, 0,
        0x00C4A, 0x00C4D, 0, 0x00C55, 0x00C56, 0, 0x00C62, 0x00C63, 0,
        0x00C81, 0x00C81, 0, 0x00CBC, 0x00CBC, 0, 0x00CBF, 0x00CBF, 0,
        0x00CC6, 0x00CC6, 0, 0x00CCC, 0x00CCD, 0, 0x00CE2, 0x00CE3, 0,
        0x00D00, 0x00D01, 0, 0x00D3B, 0x00D3C, 0, 0x00D41, 0x00D44, 0,
        0x00D4D, 0x00D4D, 0, 0x00D62, 0x00D63, 0, 0x00D81, 0x00D81, 0,
        0x00DCA, 0x00DCA, 0, 0x00DD2, 0x00DD4, 0, 0x00DD6, 0x00DD6, 0,
        0x00E31, 0x00E31, 0, 0x00E34, 0x00E3A, 0, 0x00E47, 0x00E4E, 0,
        0x00EB1, 0x00EB1, 0, 0x00EB4, 0x00EBC, 0, 0x00EC8, 0x00ECE, 0,
        0x00F18, 0x00F19, 0, 0x00F35, 0x00F35, 0, 0x00F37, 0x00F37, 0,
        0x00F39, 0x00F39, 0, 0x00F71, 0x00F7E, 0, 0x00F80, 0x00F84, 0,
        0x00F86, 0x00F87, 0, 0x00F8D, 0x00F97, 0, 0x00F99, 0x00FBC, 0,
        0x00FC6, 0x00FC6, 0, 0x0102D, 0x01030, 0, 0x01032, 0x01037, 0,
        0x01039, 0x0103A, 0, 0x0103D, 0x0103E, 0, 0x01058, 0x01059, 0,
        0x0105E, 0x01060, 0, 0x01071, 0x01074, 0, 0x01082, 0x01082, 0,
        0x01085, 0x01086, 0, 0x0108D, 0x0108D, 0, 0x0109D, 0x0109D, 0,
        0x01100, 0x0115F, 2, 0x0135D, 0x0135F, 0, 0x01712, 0x01714, 0,
        0x01732, 0x01733, 0, 0x01752, 0x01753, 0, 0x01772, 0x01773, 0,
        0x017B4, 0x017B5, 0, 0x017B7, 0x017BD, 0, 0x017C6, 0x017C6, 0,
        0x017C9, 0x017D3, 0, 0x017DD, 0x017DD, 0, 0x0180B, 0x0180F, 0,
        0x01885, 0x01886, 0, 0x018A9, 0x018A9, 0, 0x01920, 0x01922, 0,
        0x01927, 0x01928, 0, 0x01932, 0x01932, 0, 0x01939, 0x0193B, 0,
        0x01A17, 0x01A18, 0, 0x01A1B, 0x01A1B, 0, 0x01A56, 0x01A56, 0,
        0x01A58, 0x01A5E, 0, 0x01A60, 0x01A60, 0, 0x01A62, 0x01A62, 0,
        0x01A65, 0x01A6C, 0, 0x01A73, 0x01A7C, 0, 0x01A7F, 0x01A7F, 0,
        0x01AB0, 0x01ACE, 0, 0x01B00, 0x01B03, 0, 0x01B34, 0x01B34, 0,
        0x01B36, 0x01B3A, 0, 0x01B3C, 0x01B3C, 0, 0x01B42, 0x01B42, 0,
        0x01B6B, 0x01B73, 0, 0x01B80, 0x01B81, 0, 0x01BA2, 0x01BA5, 0,
        0x01BA8, 0x01BA9, 0, 0x01BAB, 0x01BAD, 0, 0x01BE6, 0x01BE6, 0,
        0x01BE8, 0x01BE9, 0, 0x01BED, 0x01BED, 0, 0x01BEF, 0x01BF1, 0,
        0x01C2C, 0x01C33, 0, 0x01C36, 0x01C37, 0, 0x01CD0, 0x01CD2, 0,
        0x01CD4, 0x01CE0, 0, 0x01CE2, 0x01CE8, 0, 0x01CED, 0x01CED, 0,
        0x01CF4, 0x01CF4, 0, 0x01CF8, 0x01CF9, 0, 0x01DC0, 0x01DFF, 0,
        0x0200B, 0x0200F, 0, 0x0202A, 0x0202E, 0, 0x02060, 0x02064, 0,
        0x02066, 0x0206F, 0, 0x020D0, 0x020F0, 0, 0x0231A, 0x0231B, 2,
        0x02329, 0x0232A, 2, 0x023E9, 0x023EC, 2, 0x023F0, 0x023F0, 2,
        0x023F3, 0x023F3, 2, 0x025FD, 0x025FE, 2, 0x02614, 0x02615, 2,
        0x02630, 0x02637, 2, 0x02648, 0x02653, 2, 0x0267F, 0x0267F, 2,
        0x0268A, 0x0268F, 2, 0x02693, 0x02693, 2, 0x026A1, 0x026A1, 2,
        0x026AA, 0x026AB, 2, 0x026BD, 0x026BE, 2, 0x026C4, 0x026C5, 2,
        0x026CE, 0x026CE, 2, 0x026D4, 0x026D4, 2, 0x026EA, 0x026EA, 2,
        0x026F2, 0x026F3, 2, 0x026F5, 0x026F5, 2, 0x026FA, 0x026FA, 2,
        0x026FD, 0x026FD, 2, 0x02705, 0x02705, 2, 0x0270A, 0x0270B, 2,
        0x02728, 0x02728, 2, 0x0274C, 0x0274C, 2, 0x0274E, 0x0274E, 2,
        0x02753, 0x02755, 2, 0x02757, 0x02757, 2, 0x02795, 0x02797, 2,
        0x027B0, 0x027B0, 2, 0x027BF, 0x027BF, 2, 0x02B1B, 0x02B1C, 2,
        0x02B50, 0x02B50, 2, 0x02B55, 0x02B55, 2, 0x02CEF, 0x02CF1, 0,
        0x02D7F, 0x02D7F, 0, 0x02DE0, 0x02DFF, 0, 0x02E80, 0x02E99, 2,
        0x02E9B, 0x02EF3, 2, 0x02F00, 0x02FD5, 2, 0x02FF0, 0x03029, 2,
        0x0302A, 0x0302D, 0, 0x0302E, 0x0303E, 2, 0x03041, 0x03096, 2,
        0x03099, 0x0309A, 0, 0x0309B, 0x030FF, 2, 0x03105, 0x0312F, 2,
        0x03131, 0x0318E, 2, 0x03190, 0x031E5, 2, 0x031EF, 0x0321E, 2,
        0x03220, 0x03247, 2, 0x03250, 0x0A48C, 2, 0x0A490, 0x0A4C6, 2,
        0x0A66F, 0x0A672, 0, 0x0A674, 0x0A67D, 0, 0x0A69E, 0x0A69F, 0,
        0x0A6F0, 0x0A6F1, 0, 0x0A802, 0x0A802, 0, 0x0A806, 0x0A806, 0,
        0x0A80B, 0x0A80B, 0, 0x0A825, 0x0A826, 0, 0x0A82C, 0x0A82C, 0,
        0x0A8C4, 0x0A8C5, 0, 0x0A8E0, 0x0A8F1, 0, 0x0A8FF, 0x0A8FF, 0,
        0x0A926, 0x0A92D, 0, 0x0A947, 0x0A951, 0, 0x0A960, 0x0A97C, 2,
        0x0A980, 0x0A982, 0, 0x0A9B3, 0x0A9B3, 0, 0x0A9B6, 0x0A9B9, 0,
        0x0A9BC, 0x0A9BD, 0, 0x0A9E5, 0x0A9E5, 0, 0x0AA29, 0x0AA2E, 0,
        0x0AA31, 0x0AA32, 0, 0x0AA35, 0x0AA36, 0, 0x0AA43, 0x0AA43, 0,
        0x0AA4C, 0x0AA4C, 0, 0x0AA7C, 0x0AA7C, 0, 0x0AAB0, 0x0AAB0, 0,
        0x0AAB2, 0x0AAB4, 0, 0x0AAB7, 0x0AAB8, 0, 0x0AABE, 0x0AABF, 0,
        0x0AAC1, 0x0AAC1, 0, 0x0AAEC, 0x0AAED, 0, 0x0AAF6, 0x0AAF6, 0,
        0x0ABE5, 0x0ABE5, 0, 0x0ABE8, 0x0ABE8, 0, 0x0ABED, 0x0ABED, 0,
        0x0AC00, 0x0D7A3, 2, 0x0F900, 0x0FAFF, 2, 0x0FB1E, 0x0FB1E, 0,
        0x0FE00, 0x0FE0F, 0, 0x0FE10, 0x0FE19, 2, 0x0FE20, 0x0FE2F, 0,
        0x0FE30, 0x0FE52, 2, 0x0FE54, 0x0FE66, 2, 0x0FE68, 0x0FE6B, 2,
        0x0FEFF, 0x0FEFF, 0, 0x0FF01, 0x0FF60, 2, 0x0FFE0, 0x0FFE6, 2,
        0x0FFF9, 0x0FFFB, 0, 0x101FD, 0x101FD, 0, 0x102E0, 0x102E0, 0,
        0x10376, 0x1037A, 0, 0x10A01, 0x10A03, 0, 0x10A05, 0x10A06, 0,
        0x10A0C, 0x10A0F, 0, 0x10A38, 0x10A3A, 0, 0x10A3F, 0x10A3F, 0,
        0x10AE5, 0x10AE6, 0, 0x10D24, 0x10D27, 0, 0x10D69, 0x10D6D, 0,
        0x10EAB, 0x10EAC, 0, 0x10EFC, 0x10EFF, 0, 0x10F46, 0x10F50, 0,
        0x10F82, 0x10F85, 0, 0x11001, 0x11001, 0, 0x11038, 0x11046, 0,
        0x11070, 0x11070, 0, 0x11073, 0x11074, 0, 0x1107F, 0x11081, 0,
        0x110B3, 0x110B6, 0, 0x110B9, 0x110BA, 0, 0x110BD, 0x110BD, 0,
        0x110C2, 0x110C2, 0, 0x110CD, 0x110CD, 0, 0x11100, 0x11102, 0,
        0x11127, 0x1112B, 0, 0x1112D, 0x11134, 0, 0x11173, 0x11173, 0,
        0x11180, 0x11181, 0, 0x111B6, 0x111BE, 0, 0x111C9, 0x111CC, 0,
        0x111CF, 0x111CF, 0, 0x1122F, 0x11231, 0, 0x11234, 0x11234, 0,
        0x11236, 0x11237, 0, 0x1123E, 0x1123E, 0, 0x11241, 0x11241, 0,
        0x112DF, 0x112DF, 0, 0x112E3, 0x112EA, 0, 0x11300, 0x11301, 0,
        0x1133B, 0x1133C, 0, 0x11340, 0x11340, 0, 0x11366, 0x1136C, 0,
        0x11370, 0x11374, 0, 0x113BB, 0x113C0, 0, 0x113CE, 0x113CE, 0,
        0x113D0, 0x113D0, 0, 0x113D2, 0x113D2, 0, 0x113E1, 0x113E2, 0,
        0x11438, 0x1143F, 0, 0x11442, 0x11444, 0, 0x11446, 0x11446, 0,
        0x1145E, 0x1145E, 0, 0x114B3, 0x114B8, 0, 0x114BA, 0x114BA, 0,
        0x114BF, 0x114C0, 0, 0x114C2, 0x114C3, 0, 0x115B2, 0x115B5, 0,
        0x115BC, 0x115BD, 0, 0x115BF, 0x115C0, 0, 0x115DC, 0x115DD, 0,
        0x11633, 0x1163A, 0, 0x1163D, 0x1163D, 0, 0x1163F, 0x11640, 0,
        0x116AB, 0x116AB, 0, 0x116AD, 0x116AD, 0, 0x116B0, 0x116B5, 0,
        0x116B7, 0x116B7, 0, 0x1171D, 0x1171D, 0, 0x1171F, 0x1171F, 0,
        0x11722, 0x11725, 0, 0x11727, 0x1172B, 0, 0x1182F, 0x11837, 0,
        0x11839, 0x1183A, 0, 0x1193B, 0x1193C, 0, 0x1193E, 0x1193E, 0,
        0x11943, 0x11943, 0, 0x119D4, 0x119D7, 0, 0x119DA, 0x119DB, 0,
        0x119E0, 0x119E0, 0, 0x11A01, 0x11A0A, 0, 0x11A33, 0x11A38, 0,
        0x11A3B, 0x11A3E, 0, 0x11A47, 0x11A47, 0, 0x11A51, 0x11A56, 0,
        0x11A59, 0x11A5B, 0, 0x11A8A, 0x11A96, 0, 0x11A98, 0x11A99, 0,
        0x11C30, 0x11C36, 0, 0x11C38, 0x11C3D, 0, 0x11C3F, 0x11C3F, 0,
        0x11C92, 0x11CA7, 0, 0x11CAA, 0x11CB0, 0, 0x11CB2, 0x11CB3, 0,
        0x11CB5, 0x11CB6, 0, 0x11D31, 0x11D36, 0, 0x11D3A, 0x11D3A, 0,
        0x11D3C, 0x11D3D, 0, 0x11D3F, 0x11D45, 0, 0x11D47, 0x11D47, 0,
        0x11D90, 0x11D91, 0, 0x11D95, 0x11D95, 0, 0x11D97, 0x11D97, 0,
        0x11EF3, 0x11EF4, 0, 0x11F00, 0x11F01, 0, 0x11F36, 0x11F3A, 0,
        0x11F40, 0x11F40, 0, 0x11F42, 0x11F42, 0, 0x11F5A, 0x11F5A, 0,
        0x13430, 0x13440, 0, 0x13447, 0x13455, 0, 0x1611E, 0x16129, 0,
        0x1612D, 0x1612F, 0, 0x16AF0, 0x16AF4, 0, 0x16B30, 0x16B36, 0,
        0x16F4F, 0x16F4F, 0, 0x16F8F, 0x16F92, 0, 0x16FE0, 0x16FE3, 2,
        0x16FE4, 0x16FE4, 0, 0x16FF0, 0x16FF1, 2, 0x17000, 0x187F7, 2,
        0x18800, 0x18CD5, 2, 0x18CFF, 0x18D08, 2, 0x1AFF0, 0x1AFF3, 2,
        0x1AFF5, 0x1AFFB, 2, 0x1AFFD, 0x1AFFE, 2, 0x1B000, 0x1B122, 2,
        0x1B132, 0x1B132, 2, 0x1B150, 0x1B152, 2, 0x1B155, 0x1B155, 2,
        0x1B164, 0x1B167, 2, 0x1B170, 0x1B2FB, 2, 0x1BC9D, 0x1BC9E, 0,
        0x1BCA0, 0x1BCA3, 0, 0x1CF00, 0x1CF2D, 0, 0x1CF30, 0x1CF46, 0,
        0x1D167, 0x1D169, 0, 0x1D173, 0x1D182, 0, 0x1D185, 0x1D18B, 0,
        0x1D1AA, 0x1D1AD, 0, 0x1D242, 0x1D244, 0, 0x1D300, 0x1D356, 2,
        0x1D360, 0x1D376, 2, 0x1DA00, 0x1DA36, 0, 0x1DA3B, 0x1DA6C, 0,
        0x1DA75, 0x1DA75, 0, 0x1DA84, 0x1DA84, 0, 0x1DA9B, 0x1DA9F, 0,
        0x1DAA1, 0x1DAAF, 0, 0x1E000, 0x1E006, 0, 0x1E008, 0x1E018, 0,
        0x1E01B, 0x1E021, 0, 0x1E023, 0x1E024, 0, 0x1E026, 0x1E02A, 0,
        0x1E08F, 0x1E08F, 0, 0x1E130, 0x1E136, 0, 0x1E2AE, 0x1E2AE, 0,
        0x1E2EC, 0x1E2EF, 0, 0x1E4EC, 0x1E4EF, 0, 0x1E5EE, 0x1E5EF, 0,
        0x1E8D0, 0x1E8D6, 0, 0x1E944, 0x1E94A, 0, 0x1F004, 0x1F004, 2,
        0x1F0CF, 0x1F0CF, 2, 0x1F18E, 0x1F18E, 2, 0x1F191, 0x1F19A, 2,
        0x1F200, 0x1F202, 2, 0x1F210, 0x1F23B, 2, 0x1F240, 0x1F248, 2,
        0x1F250, 0x1F251, 2, 0x1F260, 0x1F265, 2, 0x1F300, 0x1F320, 2,
        0x1F32D, 0x1F335, 2, 0x1F337, 0x1F37C, 2, 0x1F37E, 0x1F393, 2,
        0x1F3A0, 0x1F3CA, 2, 0x1F3CF, 0x1F3D3, 2, 0x1F3E0, 0x1F3F0, 2,
        0x1F3F4, 0x1F3F4, 2, 0x1F3F8, 0x1F43E, 2, 0x1F440, 0x1F440, 2,
        0x1F442, 0x1F4FC, 2, 0x1F4FF, 0x1F53D, 2, 0x1F54B, 0x1F54E, 2,
        0x1F550, 0x1F567, 2, 0x1F57A, 0x1F57A, 2, 0x1F595, 0x1F596, 2,
        0x1F5A4, 0x1F5A4, 2, 0x1F5FB, 0x1F64F, 2, 0x1F680, 0x1F6C5, 2,
        0x1F6CC, 0x1F6CC, 2, 0x1F6D0, 0x1F6D2, 2, 0x1F6D5, 0x1F6D7, 2,
        0x1F6DC, 0x1F6DF, 2, 0x1F6EB, 0x1F6EC, 2, 0x1F6F4, 0x1F6FC, 2,
        0x1F7E0, 0x1F7EB, 2, 0x1F7F0, 0x1F7F0, 2, 0x1F90C, 0x1F93A, 2,
        0x1F93C, 0x1F945, 2, 0x1F947, 0x1F9FF, 2, 0x1FA70, 0x1FA7C, 2,
        0x1FA80, 0x1FA89, 2, 0x1FA8F, 0x1FAC6, 2, 0x1FACE, 0x1FADC, 2,
        0x1FADF, 0x1FAE9, 2, 0x1FAF0, 0x1FAF8, 2, 0x20000, 0x2FFFD, 2,
        0x30000, 0x3FFFD, 2, 0xE0001, 0xE0001, 0, 0xE0020, 0xE007F, 0,
        0xE0100, 0xE01EF, 0,
    ];

    /// <summary>
    /// Returns the number of terminal columns a single <see cref="Rune"/> occupies:
    /// <list type="bullet">
    ///   <item><description><c>0</c> — combining marks, control and format characters
    ///   (including ZWJ and the variation selectors). These join the preceding
    ///   character's grapheme cluster rather than advancing the cursor.</description></item>
    ///   <item><description><c>2</c> — East_Asian_Width Wide or Fullwidth: CJK,
    ///   Hangul, fullwidth forms, and emoji that have default emoji presentation.</description></item>
    ///   <item><description><c>1</c> — a tab, which the renderer draws as one blank
    ///   (a tab stop depends on where the text lands, which a widget cannot know).</description></item>
    ///   <item><description><c>1</c> — everything else, including pictographs with
    ///   default *text* presentation such as U+1F39E FILM FRAMES or U+2699 GEAR.
    ///   Those widen to 2 columns only in a grapheme cluster with
    ///   <see cref="VariationSelector16"/> or another rune that takes room (and a
    ///   default-emoji code point narrows to 1 with U+FE0E), which
    ///   <see cref="VisualWidth(string)"/> handles a cluster at a time.</description></item>
    /// </list>
    /// Allocation-free. Printable ASCII and Latin-1 return without touching the table.
    /// </summary>
    public static int RuneDisplayWidth(Rune rune)
    {
        int v = rune.Value;

        // Printable ASCII — the overwhelmingly common case.
        if (v < 0x7F) return v >= 0x20 || v == '\t' ? 1 : 0;

        // Below U+0300 the only non-narrow codepoints are the C1 controls and
        // U+00AD SOFT HYPHEN, so Latin-1 and Latin Extended never reach the table.
        if (v < 0x0300) return v <= 0x9F || v == 0x00AD ? 0 : 1;

        return LookupWidth(v);
    }

    /// <summary>Binary search of <see cref="NonNarrowRanges"/>; 1 when no range matches.</summary>
    private static int LookupWidth(int codepoint)
    {
        var ranges = NonNarrowRanges;
        int lo = 0, hi = (ranges.Length / 3) - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int i   = mid * 3;
            if (codepoint < ranges[i])          hi = mid - 1;
            else if (codepoint > ranges[i + 1]) lo = mid + 1;
            else return ranges[i + 2];
        }
        return 1;
    }

}
