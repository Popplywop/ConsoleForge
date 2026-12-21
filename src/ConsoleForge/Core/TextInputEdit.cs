namespace ConsoleForge.Core;

/// <summary>
/// One undo step of a <see cref="TextInputState"/>: the text at <paramref name="Start"/> that
/// was <paramref name="Removed"/> and became <paramref name="Inserted"/>, and the cursor and
/// selection on either side. Only the changed span is stored, never the whole text.
/// </summary>
internal sealed record TextInputEdit(
    int Start, string Removed, string Inserted,
    int CursorBefore, int? AnchorBefore, int CursorAfter, int? AnchorAfter)
{
    /// <summary>
    /// Fold <paramref name="next"/> into <paramref name="prev"/> when it continues the same run
    /// right where it stopped; null when it does not, and it stays a step of its own.
    /// </summary>
    internal static TextInputEdit? TryMerge(TextInputEdit prev, TextInputEdit next, EditKind kind)
    {
        switch (kind)
        {
            case EditKind.Type when prev.Removed.Length == 0 && next.Removed.Length == 0
                                    && next.Start == prev.Start + prev.Inserted.Length:
                return prev with
                {
                    Inserted = prev.Inserted + next.Inserted,
                    CursorAfter = next.CursorAfter,
                    AnchorAfter = next.AnchorAfter,
                };

            // Backspace eats leftwards: the new removal ends where the run's started.
            case EditKind.Backspace when prev.Inserted.Length == 0 && next.Inserted.Length == 0
                                         && next.Start + next.Removed.Length == prev.Start:
                return new TextInputEdit(next.Start, next.Removed + prev.Removed, "",
                    prev.CursorBefore, prev.AnchorBefore, next.CursorAfter, next.AnchorAfter);

            // Delete eats rightwards from the same spot.
            case EditKind.Delete when prev.Inserted.Length == 0 && next.Inserted.Length == 0
                                      && next.Start == prev.Start:
                return prev with
                {
                    Removed = prev.Removed + next.Removed,
                    CursorAfter = next.CursorAfter,
                    AnchorAfter = next.AnchorAfter,
                };
        }
        return null;
    }
}
