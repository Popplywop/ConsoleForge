using Pos = (int Row, int Col);

namespace ConsoleForge.Core;

/// <summary>
/// Where Vim's text objects (<c>iw</c>, <c>a(</c>, <c>i"</c>, <c>ip</c>) land, over a list of lines
/// and a position and nothing else. Pure, and it never copies the lines: a bracket search walks
/// them in place. Each function returns a span <c>[Start, End)</c>, or whole rows when linewise.
/// </summary>
internal static class VimTextObject
{
    /// <summary>A span to act on: characters <c>[Start, End)</c>, or rows <c>Start.Row..End.Row</c> when <see cref="Linewise"/>.</summary>
    internal readonly record struct Result(Pos Start, Pos End, bool Linewise)
    {
        internal bool IsEmpty => !Linewise && Start == End;
    }

    /// <summary>The characters that follow <c>i</c> or <c>a</c> to name an object.</summary>
    internal static bool IsObjectChar(char c) => c is 'w' or 'W' or 'p' or '(' or ')' or 'b' or '{' or '}' or 'B'
        or '[' or ']' or '<' or '>' or '"' or '\'' or '`';

    /// <summary>The object <paramref name="obj"/> around <paramref name="cursor"/>; null when there is none there.</summary>
    internal static Result? Find(IReadOnlyList<string> lines, Pos cursor, char obj, bool inner, int count)
    {
        count = Math.Max(1, count);
        switch (obj)
        {
            case 'w': case 'W': return Word(lines[cursor.Row], cursor, obj == 'W', inner, count);
            case 'p': return Paragraph(lines, cursor.Row, inner, count);
            case '(': case ')': case 'b': return Bracket(lines, cursor, '(', ')', inner, count);
            case '{': case '}': case 'B': return Bracket(lines, cursor, '{', '}', inner, count);
            case '[': case ']': return Bracket(lines, cursor, '[', ']', inner, count);
            case '<': case '>': return Bracket(lines, cursor, '<', '>', inner, count);
            case '"': case '\'': case '`': return Quote(lines[cursor.Row], cursor, obj, inner, count);
        }
        return null;
    }

    // ── Words ─────────────────────────────────────────────────────────────────

    private static int RunStart(string line, int col, bool big)
    {
        int cls = VimMotion.Class(line, col, big);
        while (col > 0)
        {
            int before = VimMotion.Prev(line, col);
            if (VimMotion.Class(line, before, big) != cls) break;
            col = before;
        }
        return col;
    }

    private static int RunEnd(string line, int col, bool big)
    {
        int cls = VimMotion.Class(line, col, big);
        while (col < line.Length && VimMotion.Class(line, col, big) == cls) col = VimMotion.Next(line, col);
        return col;
    }

    /// <summary>
    /// <c>iw</c>: the run of same-class characters under the cursor, white space counting as a run, and
    /// <paramref name="count"/> runs when counted. <c>aw</c>: a word and the white space after it, or, with
    /// none after, before it. Within the line: a count that outruns it stops at its end.
    /// </summary>
    private static Result? Word(string line, Pos cursor, bool big, bool inner, int count)
    {
        if (line.Length == 0 || cursor.Col >= line.Length) return null;

        int start = RunStart(line, cursor.Col, big);
        bool startedBlank = VimMotion.Class(line, start, big) == 0;
        int end = start;

        if (inner)
        {
            for (int i = 0; i < count && end < line.Length; i++) end = RunEnd(line, end, big);
            return new((cursor.Row, start), (cursor.Row, end), false);
        }

        bool trailing = false;
        for (int i = 0; i < count && end < line.Length; i++)
        {
            bool blankFirst = VimMotion.Class(line, end, big) == 0;
            end = RunEnd(line, end, big);
            trailing = false;
            if (end >= line.Length) break;

            // A run of blanks takes the word after it; a word takes the blanks after it, if any.
            if (blankFirst) end = RunEnd(line, end, big);
            else if (VimMotion.Class(line, end, big) == 0)
            {
                end = RunEnd(line, end, big);
                trailing = true;
            }
        }

        // With no white space after the last word, take what is before the first, as Vim does for the last word of a line.
        if (!startedBlank && !trailing)
            while (start > 0 && VimMotion.IsBlank(line, VimMotion.Prev(line, start))) start = VimMotion.Prev(line, start);
        return new((cursor.Row, start), (cursor.Row, end), false);
    }

    // ── Paragraphs ────────────────────────────────────────────────────────────

    private static bool BlankLine(string line) => string.IsNullOrWhiteSpace(line);

    /// <summary><c>ip</c>: the run of blank, or of non-blank, lines the cursor is in. <c>ap</c>: a paragraph and the blank lines after it (or before it, when none follow).</summary>
    private static Result? Paragraph(IReadOnlyList<string> lines, int row, bool inner, int count)
    {
        int n = lines.Count;
        bool blank = BlankLine(lines[row]);
        int start = row;
        while (start > 0 && BlankLine(lines[start - 1]) == blank) start--;

        int end = row;
        while (end + 1 < n && BlankLine(lines[end + 1]) == blank) end++;

        bool startedBlank = blank;
        bool trailingBlank = blank;
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                if (end + 1 >= n) break;
                blank = BlankLine(lines[end + 1]);
                end++;
                while (end + 1 < n && BlankLine(lines[end + 1]) == blank) end++;
            }
            if (inner) continue;

            // Around: the run, and the run of the other kind after it.
            if (end + 1 < n)
            {
                bool other = BlankLine(lines[end + 1]);
                end++;
                while (end + 1 < n && BlankLine(lines[end + 1]) == other) end++;
                trailingBlank = other;
            }
            else trailingBlank = false;
            blank = trailingBlank;
        }

        if (!inner && !startedBlank && !trailingBlank)
            while (start > 0 && BlankLine(lines[start - 1])) start--;
        return new((start, 0), (end, lines[end].Length), true);
    }

    // ── Brackets ──────────────────────────────────────────────────────────────

    /// <summary>The unmatched <paramref name="open"/> strictly before <paramref name="from"/>, scanning backwards through the lines in place.</summary>
    internal static Pos? OpenBefore(IReadOnlyList<string> lines, Pos from, char open, char close)
    {
        int depth = 0;
        for (int r = from.Row; r >= 0; r--)
        {
            string line = lines[r];
            for (int c = r == from.Row ? Math.Min(from.Col, line.Length) - 1 : line.Length - 1; c >= 0; c--)
            {
                if (line[c] == close) depth++;
                else if (line[c] == open)
                {
                    if (depth == 0) return (r, c);
                    depth--;
                }
            }
        }
        return null;
    }

    /// <summary>The <paramref name="close"/> that matches the <paramref name="open"/> at <paramref name="at"/>.</summary>
    internal static Pos? CloseAfter(IReadOnlyList<string> lines, Pos at, char open, char close)
    {
        int depth = 0;
        for (int r = at.Row; r < lines.Count; r++)
        {
            string line = lines[r];
            for (int c = r == at.Row ? at.Col + 1 : 0; c < line.Length; c++)
            {
                if (line[c] == open) depth++;
                else if (line[c] == close)
                {
                    if (depth == 0) return (r, c);
                    depth--;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// The <paramref name="count"/>th enclosing pair of brackets around the cursor, which may be on
    /// either bracket of it. Only this one kind of bracket is counted, and quotes and comments are not
    /// looked at, so a bracket inside a string literal throws the match off.
    /// </summary>
    private static Result? Bracket(IReadOnlyList<string> lines, Pos cursor, char open, char close, bool inner, int count)
    {
        string line = lines[cursor.Row];
        Pos? o = cursor.Col < line.Length && line[cursor.Col] == open ? cursor : OpenBefore(lines, cursor, open, close);
        for (int i = 1; i < count && o is { } prev; i++) o = OpenBefore(lines, prev, open, close);
        if (o is not { } op || CloseAfter(lines, op, open, close) is not { } cl) return null;

        if (!inner) return new(op, (cl.Row, cl.Col + 1), false);

        Pos start = (op.Row, op.Col + 1), end = cl;
        if (cl.Row > op.Row)
        {
            // A block opened at the end of a line and closed at the start of one is its lines, not the line breaks around them.
            bool openEndsLine = start.Col >= lines[op.Row].Length;
            bool closeStartsLine = lines[cl.Row].AsSpan(0, cl.Col).IsWhiteSpace();
            if (openEndsLine) start = (op.Row + 1, 0);
            if (closeStartsLine) end = (cl.Row - 1, lines[cl.Row - 1].Length);

            if (openEndsLine && closeStartsLine)
                return start.Row <= end.Row ? new(start, end, true) : new((op.Row, op.Col + 1), (op.Row, op.Col + 1), false);
            if (start.CompareTo(end) > 0) return new(end, end, false);
        }
        return new(start, end, false);
    }

    /// <summary>
    /// <c>%</c>: the bracket that matches the first of <c>( ) [ ] { }</c> at or after the cursor on its
    /// line, across lines. Only brackets of the same kind are counted, and strings and comments are not
    /// looked at. Null when the line has none after the cursor, or the bracket has no partner.
    /// </summary>
    internal static Pos? MatchBracket(IReadOnlyList<string> lines, Pos at)
    {
        string line = lines[at.Row];
        for (int c = at.Col; c < line.Length; c++)
        {
            int k = "()[]{}".IndexOf(line[c]);
            if (k < 0) continue;
            char open = "([{"[k / 2], close = ")]}"[k / 2];
            return k % 2 == 0 ? CloseAfter(lines, (at.Row, c), open, close) : OpenBefore(lines, (at.Row, c), open, close);
        }
        return null;
    }

    // ── Quotes ────────────────────────────────────────────────────────────────

    private static bool IsQuote(string line, int i, char q)
    {
        if (line[i] != q) return false;
        int slashes = 0;
        while (i - 1 - slashes >= 0 && line[i - 1 - slashes] == '\\') slashes++;
        return slashes % 2 == 0;
    }

    private static int NextQuote(string line, int from, char q)
    {
        for (int i = Math.Max(from, 0); i < line.Length; i++) if (IsQuote(line, i, q)) return i;
        return -1;
    }

    private static int PrevQuote(string line, int from, char q)
    {
        for (int i = Math.Min(from, line.Length - 1); i >= 0; i--) if (IsQuote(line, i, q)) return i;
        return -1;
    }

    /// <summary>
    /// <c>i"</c> and <c>a"</c>, within the line, by Vim's rules: on a quote, counting from the start of the
    /// line says whether it opens or closes a string; elsewhere the quote before the cursor opens, or the
    /// first one after it when none is before. <c>a"</c> takes trailing white space, or leading when there is
    /// none; <c>2i"</c> takes the quotes but no white space.
    /// </summary>
    private static Result? Quote(string line, Pos cursor, char q, bool inner, int count)
    {
        int col = cursor.Col, start, end;
        if (col < line.Length && IsQuote(line, col, q))
        {
            int before = 0;
            for (int i = 0; i < col; i++) if (IsQuote(line, i, q)) before++;
            if (before % 2 == 0) { start = col; end = NextQuote(line, col + 1, q); }
            else { end = col; start = PrevQuote(line, col - 1, q); }
        }
        else
        {
            start = PrevQuote(line, col - 1, q);
            if (start < 0) start = NextQuote(line, col, q);
            end = start < 0 ? -1 : NextQuote(line, start + 1, q);
        }
        if (start < 0 || end < 0) return null;

        if (inner && count < 2) return new((cursor.Row, start + 1), (cursor.Row, end), false);
        if (inner) return new((cursor.Row, start), (cursor.Row, end + 1), false);

        int stop = end + 1;
        while (stop < line.Length && VimMotion.IsBlank(line, stop)) stop++;
        if (stop == end + 1) while (start > 0 && VimMotion.IsBlank(line, start - 1)) start--;
        return new((cursor.Row, start), (cursor.Row, stop), false);
    }
}
