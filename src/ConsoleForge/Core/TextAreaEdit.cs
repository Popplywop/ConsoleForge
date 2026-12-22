namespace ConsoleForge.Core;

/// <summary>
/// One undo step of a <see cref="TextAreaState"/>: the lines that were <paramref name="Removed"/>
/// at <paramref name="Start"/> and became <paramref name="Inserted"/>, and the cursor and
/// selection on either side. Both are lists of line fragments — a span inside one line is a
/// single fragment, a span across a line break has the tail of the first line, whole lines
/// between, and the head of the last — so no newline character is ever stored or searched for.
/// Only the changed span is kept, never the document.
/// </summary>
internal sealed record TextAreaEdit(
    (int Row, int Col) Start, string[] Removed, string[] Inserted,
    (int Row, int Col) CursorBefore, (int Row, int Col)? AnchorBefore,
    (int Row, int Col) CursorAfter, (int Row, int Col)? AnchorAfter)
{
    private static readonly string[] Empty = [""];

    /// <summary>Where a span of fragments starting at <paramref name="start"/> ends.</summary>
    internal static (int Row, int Col) EndOf((int Row, int Col) start, string[] fragments) =>
        fragments.Length == 1
            ? (start.Row, start.Col + fragments[0].Length)
            : (start.Row + fragments.Length - 1, fragments[^1].Length);

    private static bool IsEmpty(string[] fragments) => fragments.Length == 1 && fragments[0].Length == 0;

    /// <summary>
    /// The change from <paramref name="a"/> to <paramref name="b"/> as a step, or null when they
    /// are the same text. Lines are compared by value but unchanged ones share a reference, so
    /// the scan over a long document is a pointer comparison per line.
    /// </summary>
    /// <remarks>
    /// <c>cap</c> bounds where the change starts. Where it starts is ambiguous when text repeats
    /// ("aab" to "aaab"), and the key's edit really began at the cursor or the selection start.
    /// </remarks>
    internal static TextAreaEdit? Diff(
        IReadOnlyList<string> a, IReadOnlyList<string> b, (int Row, int Col) cap,
        (int Row, int Col) cursorBefore, (int Row, int Col)? anchorBefore,
        (int Row, int Col) cursorAfter, (int Row, int Col)? anchorAfter)
    {
        int minCount = Math.Min(a.Count, b.Count);

        // Stay on a row both documents have, so a pure append or truncation of whole lines still
        // starts on the last shared row (as the group diff, which has no cap, needs).
        int row = 0, rowLimit = Math.Min(cap.Row, minCount - 1);
        while (row < rowLimit && a[row] == b[row]) row++;

        int col = 0;
        if (row < minCount)
        {
            string x = a[row], y = b[row];
            int colLimit = Math.Min(x.Length, y.Length);
            if (row == cap.Row) colLimit = Math.Min(colLimit, cap.Col);
            while (col < colLimit && x[col] == y[col]) col++;
        }

        int ea = a.Count - 1, eb = b.Count - 1;
        while (ea > row && eb > row && a[ea] == b[eb]) { ea--; eb--; }

        string la = a[ea], lb = b[eb];
        int floorA = ea == row ? col : 0, floorB = eb == row ? col : 0;
        int suffix = 0, suffixLimit = Math.Min(la.Length - floorA, lb.Length - floorB);
        while (suffix < suffixLimit && la[^(suffix + 1)] == lb[^(suffix + 1)]) suffix++;

        var start = (row, col);
        string[] removed = Slice(a, start, (ea, la.Length - suffix));
        string[] inserted = Slice(b, start, (eb, lb.Length - suffix));
        if (IsEmpty(removed) && IsEmpty(inserted)) return null;

        return new TextAreaEdit(start, removed, inserted, cursorBefore, anchorBefore, cursorAfter, anchorAfter);
    }

    private static string[] Slice(IReadOnlyList<string> lines, (int Row, int Col) start, (int Row, int Col) end)
    {
        if (start.Row == end.Row)
            return start.Col == end.Col ? Empty : [lines[start.Row][start.Col..end.Col]];

        var parts = new string[end.Row - start.Row + 1];
        parts[0] = lines[start.Row][start.Col..];
        for (int i = 1; i < parts.Length - 1; i++) parts[i] = lines[start.Row + i];
        parts[^1] = lines[end.Row][..end.Col];
        return parts;
    }

    /// <summary>
    /// <paramref name="lines"/> with the span <c>[start, end)</c> replaced by
    /// <paramref name="fragments"/>; null when the span does not lie inside the document, which
    /// means the step does not belong to this text.
    /// </summary>
    internal static List<string>? Splice(
        IReadOnlyList<string> lines, (int Row, int Col) start, (int Row, int Col) end, string[] fragments)
    {
        if (start.Row < 0 || end.Row >= lines.Count || start.Row > end.Row
            || start.Col > lines[start.Row].Length || end.Col > lines[end.Row].Length) return null;

        string head = lines[start.Row][..start.Col], tail = lines[end.Row][end.Col..];
        var next = new List<string>(lines.Count - (end.Row - start.Row) + fragments.Length - 1);
        for (int i = 0; i < start.Row; i++) next.Add(lines[i]);

        if (fragments.Length == 1) next.Add(head + fragments[0] + tail);
        else
        {
            next.Add(head + fragments[0]);
            for (int i = 1; i < fragments.Length - 1; i++) next.Add(fragments[i]);
            next.Add(fragments[^1] + tail);
        }

        for (int i = end.Row + 1; i < lines.Count; i++) next.Add(lines[i]);
        return next;
    }

    private static string[] Join(string[] first, string[] second)
    {
        var joined = new string[first.Length + second.Length - 1];
        Array.Copy(first, joined, first.Length - 1);
        joined[first.Length - 1] = first[^1] + second[0];
        Array.Copy(second, 1, joined, first.Length, second.Length - 1);
        return joined;
    }

    /// <summary>
    /// Fold <paramref name="next"/> into <paramref name="prev"/> when it continues the same run
    /// right where it stopped; null when it does not, and it stays a step of its own.
    /// </summary>
    internal static TextAreaEdit? TryMerge(TextAreaEdit prev, TextAreaEdit next, EditKind kind)
    {
        switch (kind)
        {
            case EditKind.Type when IsEmpty(prev.Removed) && IsEmpty(next.Removed)
                                    && next.Start == EndOf(prev.Start, prev.Inserted):
                return prev with
                {
                    Inserted = Join(prev.Inserted, next.Inserted),
                    CursorAfter = next.CursorAfter,
                    AnchorAfter = next.AnchorAfter,
                };

            // Backspace eats leftwards: the new removal ends where the run's started.
            case EditKind.Backspace when IsEmpty(prev.Inserted) && IsEmpty(next.Inserted)
                                         && EndOf(next.Start, next.Removed) == prev.Start:
                return new TextAreaEdit(next.Start, Join(next.Removed, prev.Removed), Empty,
                    prev.CursorBefore, prev.AnchorBefore, next.CursorAfter, next.AnchorAfter);

            // Delete eats rightwards from the same spot.
            case EditKind.Delete when IsEmpty(prev.Inserted) && IsEmpty(next.Inserted)
                                      && next.Start == prev.Start:
                return prev with
                {
                    Removed = Join(prev.Removed, next.Removed),
                    CursorAfter = next.CursorAfter,
                    AnchorAfter = next.AnchorAfter,
                };
        }
        return null;
    }
}
