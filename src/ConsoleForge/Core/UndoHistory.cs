namespace ConsoleForge.Core;

/// <summary>What kind of edit a step was, which decides whether the next one joins it.</summary>
internal enum EditKind : byte
{
    /// <summary>Not part of a run: a paste, a newline, a cut, a word delete, a replaced selection.</summary>
    Other,
    /// <summary>One typed character at the cursor.</summary>
    Type,
    /// <summary>One Backspace with nothing selected.</summary>
    Backspace,
    /// <summary>One Delete with nothing selected.</summary>
    Delete,
}

/// <summary>Key interpretation shared by <see cref="TextInputState"/> and <see cref="TextAreaState"/>.</summary>
internal static class UndoKeys
{
    /// <summary>Ctrl+Z.</summary>
    internal static bool IsUndo(KeyMsg key) =>
        key.Ctrl && !key.Alt && !key.Shift && key.Key == ConsoleKey.Z;

    /// <summary>Ctrl+Y, or Ctrl+Shift+Z (which only arrives where the terminal reports modifiers, e.g. the Kitty protocol).</summary>
    internal static bool IsRedo(KeyMsg key) =>
        key.Ctrl && !key.Alt && (key.Key == ConsoleKey.Y ? !key.Shift : key is { Key: ConsoleKey.Z, Shift: true });

    /// <summary>Which run a key press would extend if it edits the text.</summary>
    internal static EditKind Classify(KeyMsg key, bool hasSelection)
    {
        // A selection being replaced is one deliberate edit, never part of a run.
        if (hasSelection || key.Ctrl || key.Alt) return EditKind.Other;
        if (key.Key == ConsoleKey.Backspace) return EditKind.Backspace;
        if (key.Key == ConsoleKey.Delete) return EditKind.Delete;
        return TextInputState.IsPrintable(key) ? EditKind.Type : EditKind.Other;
    }
}

/// <summary>
/// An immutable pair of stacks of changes, newest on top, plus the kind of the newest one so
/// the next edit can join it. Every operation returns a new history sharing the old nodes, so
/// a state that is kept (an old model, a snapshot in a test) is never disturbed.
/// </summary>
internal sealed class UndoHistory<TChange> where TChange : class
{
    internal sealed class Node(TChange change, Node? next)
    {
        internal TChange Change { get; } = change;
        internal Node? Next { get; } = next;
        internal int Count { get; } = (next?.Count ?? 0) + 1;
    }

    internal static readonly UndoHistory<TChange> Empty = new(null, null, EditKind.Other, 0);

    private readonly Node? _undo;
    private readonly Node? _redo;

    /// <summary>The kind of the newest undo step while it is still open to the next edit; <see cref="EditKind.Other"/> once closed.</summary>
    internal EditKind Open { get; }

    /// <summary>
    /// The undo depth as if nothing were ever trimmed: +1 for a pushed step, -1 for an undo, +1
    /// for a redo. The difference between two readings is how many steps a span of edits added,
    /// which is what grouping them into one needs; <see cref="UndoDepth"/> cannot say that once
    /// <c>MaxUndo</c> has dropped the oldest.
    /// </summary>
    internal int Logical { get; }

    private UndoHistory(Node? undo, Node? redo, EditKind open, int logical) =>
        (_undo, _redo, Open, Logical) = (undo, redo, open, logical);

    internal int UndoDepth => _undo?.Count ?? 0;
    internal int RedoDepth => _redo?.Count ?? 0;
    internal TChange? Top => _undo?.Change;
    internal TChange? RedoTop => _redo?.Change;

    /// <summary>Record a new step. Anything that could be redone is gone: the future it belonged to no longer exists.</summary>
    internal UndoHistory<TChange> Push(TChange change, EditKind kind, int max) =>
        new(Trim(new Node(change, _undo), max), null, kind, Logical + 1);

    /// <summary>Swap the newest step for <paramref name="merged"/>: the next edit joined it.</summary>
    internal UndoHistory<TChange> Replace(TChange merged, EditKind kind) =>
        new(new Node(merged, _undo!.Next), _redo, kind, Logical);

    /// <summary>The same history with the newest step closed, so the next edit starts a new one.</summary>
    internal UndoHistory<TChange> Closed() => Open == EditKind.Other ? this : new(_undo, _redo, EditKind.Other, Logical);

    /// <summary>Move the newest undo step onto the redo stack.</summary>
    internal UndoHistory<TChange> Undone() => new(_undo!.Next, new Node(_undo.Change, _redo), EditKind.Other, Logical - 1);

    /// <summary>Move the newest redo step back onto the undo stack.</summary>
    internal UndoHistory<TChange> Redone() => new(new Node(_redo!.Change, _undo), _redo.Next, EditKind.Other, Logical + 1);

    /// <summary>
    /// Replace the newest <paramref name="count"/> steps with <paramref name="merged"/>, or with
    /// nothing when it is null (they cancelled out). The run is closed, so the next edit starts a step.
    /// </summary>
    internal UndoHistory<TChange> Collapse(int count, TChange? merged)
    {
        var below = _undo;
        for (int i = 0; i < count; i++) below = below!.Next;
        return new(merged is null ? below : new Node(merged, below), _redo, EditKind.Other,
            Logical - count + (merged is null ? 0 : 1));
    }

    /// <summary>Keep at most <paramref name="max"/> steps on each stack, dropping the oldest; null when nothing is left.</summary>
    internal UndoHistory<TChange>? Limit(int max)
    {
        if (max <= 0) return null;
        var undo = Trim(_undo, max);
        var redo = Trim(_redo, max);
        return ReferenceEquals(undo, _undo) && ReferenceEquals(redo, _redo) ? this : new(undo, redo, Open, Logical);
    }

    private static Node? Trim(Node? top, int max)
    {
        if (top is null || top.Count <= max) return top;

        // Rebuild the newest `max` nodes on a fresh tail. O(max), and only when a step is
        // pushed at the limit, so it is a fixed small cost next to copying the document.
        var keep = new TChange[max];
        var n = top;
        for (int i = 0; i < max; i++, n = n!.Next) keep[i] = n!.Change;

        Node? rebuilt = null;
        for (int i = max - 1; i >= 0; i--) rebuilt = new Node(keep[i], rebuilt);
        return rebuilt;
    }
}
