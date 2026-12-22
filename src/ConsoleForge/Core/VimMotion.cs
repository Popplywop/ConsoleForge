using System.Globalization;
using ConsoleForge.Layout;
using Pos = (int Row, int Col);

namespace ConsoleForge.Core;

/// <summary>
/// The cursor arithmetic behind <see cref="VimState"/>: where a motion lands, over a list of
/// lines and a position and nothing else. Pure, and it never copies the lines. Columns are
/// UTF-16 indexes on grapheme cluster starts, stepped with the cluster rule the renderer and
/// <see cref="TextInputState"/> use, so an emoji is one <c>l</c> and one <c>x</c>.
/// </summary>
internal static class VimMotion
{
    // ── Clusters ──────────────────────────────────────────────────────────────

    internal static int Next(string line, int col) =>
        col >= line.Length ? line.Length : col + StringInfo.GetNextTextElementLength(line.AsSpan(col));

    /// <summary>Start of the cluster before <paramref name="col"/>. There is no way to walk text elements backwards, so this walks forward.</summary>
    internal static int Prev(string line, int col)
    {
        if (col <= 0) return 0;
        int pos = 0;
        while (true)
        {
            int next = Next(line, pos);
            if (next >= col) return pos;
            pos = next;
        }
    }

    /// <summary>Start of the last cluster: where Normal mode puts the cursor at the end of a line, 0 for an empty one.</summary>
    internal static int Last(string line) => line.Length == 0 ? 0 : Prev(line, line.Length);

    /// <summary>Normal mode keeps the cursor on a character: pull a column past the last one back onto it.</summary>
    internal static int OnChar(string line, int col) => col >= line.Length ? Last(line) : col;

    internal static int FirstNonBlank(string line)
    {
        int c = 0;
        while (c < line.Length && char.IsWhiteSpace(line[c])) c++;
        // A line of blanks puts ^ on the last of them, as Vim does.
        return c >= line.Length ? Last(line) : c;
    }

    // ── Display columns, for j and k ─────────────────────────────────────────

    internal static int Width(string line, int col) => TextUtils.VisualWidth(line.AsSpan(0, Math.Min(col, line.Length)));

    /// <summary>The cluster that covers display column <paramref name="want"/>, or the last one when the line is shorter.</summary>
    internal static int ColAtWidth(string line, int want)
    {
        int col = 0, width = 0;
        while (col < line.Length)
        {
            int len = TextUtils.NextCluster(line.AsSpan(col), out int w);
            w = Math.Max(w, 0);
            if (want < width + w || col + len >= line.Length) return col;
            width += w;
            col += len;
        }
        return 0;
    }

    // ── Word classes ──────────────────────────────────────────────────────────

    /// <summary>0 blank, 1 word character, 2 punctuation. With <paramref name="big"/> every non-blank is 1.</summary>
    internal static int Class(string line, int col, bool big)
    {
        if (char.IsWhiteSpace(line, col)) return 0;
        if (big) return 1;
        return char.IsLetterOrDigit(line, col) || line[col] == '_' ? 1 : 2;
    }

    /// <summary><c>w</c>: the start of the next word, an empty line counting as one. At the end of the document, just past it.</summary>
    internal static Pos WordForward(IReadOnlyList<string> lines, Pos p, bool big)
    {
        var (r, c) = p;
        var line = lines[r];
        if (c < line.Length)
        {
            int cls = Class(line, c, big);
            if (cls != 0) while (c < line.Length && Class(line, c, big) == cls) c = Next(line, c);
        }
        while (true)
        {
            line = lines[r];
            while (c < line.Length && Class(line, c, big) == 0) c = Next(line, c);
            if (c < line.Length) return (r, c);
            if (r == lines.Count - 1) return (r, line.Length);
            r++;
            c = 0;
            if (lines[r].Length == 0) return (r, 0);
        }
    }

    /// <summary><c>b</c>: the start of this word, or of the previous one when already at a start.</summary>
    internal static Pos WordBackward(IReadOnlyList<string> lines, Pos p, bool big)
    {
        var (r, c) = p;
        while (true)
        {
            if (c == 0)
            {
                if (r == 0) return (0, 0);
                r--;
                c = lines[r].Length;
                if (c == 0) return (r, 0);
                continue;
            }
            c = Prev(lines[r], c);
            if (Class(lines[r], c, big) != 0) break;
        }
        var line = lines[r];
        int cls = Class(line, c, big);
        while (c > 0)
        {
            int before = Prev(line, c);
            if (Class(line, before, big) != cls) break;
            c = before;
        }
        return (r, c);
    }

    /// <summary><c>e</c>: the last character of this word, or of the next when already at one.</summary>
    internal static Pos WordEnd(IReadOnlyList<string> lines, Pos p, bool big)
    {
        var (r, c) = p;
        var line = lines[r];
        if (c < line.Length) c = Next(line, c);
        while (true)
        {
            line = lines[r];
            while (c < line.Length && Class(line, c, big) == 0) c = Next(line, c);
            if (c < line.Length) break;
            if (r == lines.Count - 1) return (r, Last(line));
            r++;
            c = 0;
        }
        return (r, EndOfRun(line, c, big));
    }

    /// <summary>Last character of the run of same-class characters <paramref name="c"/> is in; for <c>cw</c>, which stays on the word it is in.</summary>
    internal static int EndOfRun(string line, int c, bool big)
    {
        int cls = Class(line, c, big);
        while (true)
        {
            int n = Next(line, c);
            if (n < line.Length && Class(line, n, big) == cls) c = n;
            else return c;
        }
    }

    internal static bool IsBlank(string line, int col) => col < line.Length && char.IsWhiteSpace(line, col);

    // ── Finding a character in the line ──────────────────────────────────────

    /// <summary>
    /// <c>f</c>, <c>F</c>, <c>t</c>, <c>T</c>: the column of the <paramref name="count"/>th
    /// <paramref name="target"/> from <paramref name="col"/>, with <c>t</c>/<c>T</c> stopping one
    /// short; -1 when there is none. A repeated till skips a match that is already adjacent, so
    /// <c>;</c> after <c>t</c> moves on rather than staying put.
    /// </summary>
    internal static int Find(string line, int col, char target, bool forward, bool till, int count, bool repeat)
    {
        int from = col;
        if (repeat && till)
        {
            from = forward ? Next(line, col) : Prev(line, col);
            if (from == col) return -1;
        }

        int found = from;
        for (int i = 0; i < count; i++)
        {
            found = forward ? FindForward(line, found, target) : FindBackward(line, found, target);
            if (found < 0) return -1;
        }
        if (!till) return found;
        return forward ? Prev(line, found) : Next(line, found);
    }

    private static int FindForward(string line, int from, char target)
    {
        for (int c = Next(line, from); c < line.Length; c = Next(line, c))
            if (line[c] == target) return c;
        return -1;
    }

    private static int FindBackward(string line, int from, char target)
    {
        for (int c = Prev(line, from); ; c = Prev(line, c))
        {
            if (from > 0 && line[c] == target) return c;
            if (c == 0) return -1;
        }
    }

    // ── Search ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Literal search. All-lowercase patterns match any case, a pattern with a capital matches
    /// exactly (smartcase). Wraps past either end, setting <paramref name="wrapped"/>. Null when
    /// the pattern is nowhere; a match under the cursor on a one-match document is found by the wrap.
    /// </summary>
    internal static Pos? Search(IReadOnlyList<string> lines, Pos from, string pattern, bool forward, out bool wrapped)
    {
        wrapped = false;
        if (pattern.Length == 0) return null;

        var cmp = pattern.Any(char.IsUpper) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int n = lines.Count;

        // n + 1 lines are scanned: the cursor's own line is visited twice, first for what lies
        // beyond the cursor and last, after the wrap, for what lies at or before it.
        for (int i = 0; i <= n; i++)
        {
            int row = forward ? (from.Row + i) % n : ((from.Row - i) % n + n) % n;
            var line = lines[row];
            int at;
            if (forward)
            {
                int start = i == 0 ? (from.Col < line.Length ? Next(line, from.Col) : line.Length) : 0;
                at = line.IndexOf(pattern, start, cmp);
                if (i == n && at > from.Col) at = -1;
            }
            else
            {
                var span = line.AsSpan();
                if (i == 0) span = span[..Math.Min(line.Length, from.Col + pattern.Length - 1)];
                at = span.LastIndexOf(pattern.AsSpan(), cmp);
                if (i == n && at < from.Col) at = -1;
            }
            if (at < 0) continue;

            wrapped = forward ? from.Row + i >= n : from.Row - i < 0;
            return (row, at);
        }
        return null;
    }
}
