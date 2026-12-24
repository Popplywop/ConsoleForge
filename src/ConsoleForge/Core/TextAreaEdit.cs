using System.Runtime.InteropServices;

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
    /// The lines as a span when they are in a list or an array, which every document is from its first
    /// edit on. Reading a line through the interface is a virtual call, and a walk over a hundred
    /// thousand lines is nearly all calls. The span is only good until the list next changes: use it
    /// within one method and never keep it.
    /// </summary>
    private static bool TryGetSpan(IReadOnlyList<string> lines, out ReadOnlySpan<string> span)
    {
        span = lines switch
        {
            List<string> list => CollectionsMarshal.AsSpan(list),
            string[] array => array,
            _ => default,
        };
        return lines is List<string> or string[];
    }

    /// <summary>
    /// The lines as a span whatever holds them. Another kind of list is copied, which can only be the
    /// one a caller passed in: the first edit replaces it with a list of the reducer's own.
    /// </summary>
    private static ReadOnlySpan<string> AsSpan(IReadOnlyList<string> lines) =>
        TryGetSpan(lines, out var span) ? span : lines.ToArray();

    /// <summary>Whether a caller's list has a null entry, whatever its type says.</summary>
    internal static bool HasNullEntry(IReadOnlyList<string> lines)
    {
        if (TryGetSpan(lines, out var span)) return span.Contains(null);
        for (int i = 0; i < lines.Count; i++)
            if (lines[i] is null) return true;
        return false;
    }

    /// <summary>
    /// A new list: <paramref name="lines"/> with rows <paramref name="first"/> to <paramref name="last"/>
    /// (inclusive) replaced by <paramref name="rows"/>. The rest is copied as two blocks, not line by line.
    /// </summary>
    internal static OwnLines ReplaceRows(IReadOnlyList<string> lines, int first, int last, ReadOnlySpan<string> rows)
    {
        var source = AsSpan(lines);
        var next = new OwnLines(source.Length - (last - first + 1) + rows.Length);
        next.AddRange(source[..first]);
        next.AddRange(rows);
        next.AddRange(source[(last + 1)..]);
        return next;
    }

    /// <summary>
    /// The change from <paramref name="before"/> to <paramref name="after"/> as a step, or null when they
    /// are the same text. Lines are compared by value but unchanged ones share a reference, so
    /// the scan over a long document is a pointer comparison per line.
    /// </summary>
    /// <remarks>
    /// <c>cap</c> bounds where the change starts. Where it starts is ambiguous when text repeats
    /// ("aab" to "aaab"), and the key's edit really began at the cursor or the selection start.
    /// </remarks>
    internal static TextAreaEdit? Diff(
        IReadOnlyList<string> before, IReadOnlyList<string> after, (int Row, int Col) cap,
        (int Row, int Col) cursorBefore, (int Row, int Col)? anchorBefore,
        (int Row, int Col) cursorAfter, (int Row, int Col)? anchorAfter)
    {
        ReadOnlySpan<string> a = AsSpan(before), b = AsSpan(after);
        int minCount = Math.Min(a.Length, b.Length);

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

        int ea = a.Length - 1, eb = b.Length - 1;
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

    private static string[] Slice(ReadOnlySpan<string> lines, (int Row, int Col) start, (int Row, int Col) end)
    {
        if (start.Row == end.Row)
            return start.Col == end.Col ? Empty : [lines[start.Row][start.Col..end.Col]];

        var parts = lines[start.Row..(end.Row + 1)].ToArray();
        parts[0] = parts[0][start.Col..];
        parts[^1] = parts[^1][..end.Col];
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
        if (fragments.Length == 1) return ReplaceRows(lines, start.Row, end.Row, [head + fragments[0] + tail]);

        // The fragments belong to the undo step, so the joined ends go into the new list and not into them.
        var next = ReplaceRows(lines, start.Row, end.Row, fragments);
        next[start.Row] = head + fragments[0];
        next[start.Row + fragments.Length - 1] = fragments[^1] + tail;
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

/// <summary>
/// A document the reducer built itself, which nobody else can have a writable hold of: states
/// may share it for as long as they like. A list an app handed over is not one of these.
/// </summary>
internal sealed class OwnLines : List<string>
{
    internal OwnLines(int capacity) : base(capacity) { }

    internal OwnLines(IEnumerable<string> lines) : base(lines) { }
}
