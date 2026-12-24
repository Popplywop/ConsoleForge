using System.Collections;
using ConsoleForge.Core;

namespace ConsoleForge.Tests.Performance;

/// <summary>
/// Tier 1 budgets for editing a very long document: a cursor move costs the same whatever the length, and an
/// edit costs one copy of the line list.
/// </summary>
public class TextAreaAllocationTests
{
    private const int LineCount = 50_000;

    // One reference per line: what copying the list costs, and what no cursor move may come near.
    private static readonly long OneCopy = LineCount * IntPtr.Size;

    private static long AllocatedPerCall(Action action, int warmup = 30, int iterations = 30)
    {
        for (int i = 0; i < warmup; i++) action();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++) action();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }

    private static string[] Text()
    {
        var text = new string[LineCount];
        for (int i = 0; i < text.Length; i++) text[i] = $"line {i} of the document";
        return text;
    }

    // Both kinds of document: as a caller handed it over, and with the list an edit made.
    private static TextAreaState Document(bool edited)
    {
        var s = new TextAreaState(Text(), LineCount / 2, 7);
        return edited ? s.Insert("x") : s;
    }

    public static TheoryData<ConsoleKey, bool, bool> Moves()
    {
        var data = new TheoryData<ConsoleKey, bool, bool>();
        foreach (var key in new[]
                 {
                     ConsoleKey.LeftArrow, ConsoleKey.RightArrow, ConsoleKey.UpArrow, ConsoleKey.DownArrow,
                     ConsoleKey.Home, ConsoleKey.End,
                 })
            foreach (bool shift in new[] { false, true })
                foreach (bool edited in new[] { false, true })
                    data.Add(key, shift, edited);
        return data;
    }

    [Theory]
    [MemberData(nameof(Moves))]
    public void MovingTheCursor_KeepsTheSameLines_AndCopiesNothing(ConsoleKey key, bool shift, bool edited)
    {
        // The list the document came in is copied by the first move along a line, and only by that one.
        var s = Document(edited).HandleKey(new KeyMsg(ConsoleKey.RightArrow, null));
        var press = new KeyMsg(key, null, Shift: shift);

        Assert.Same(s.Lines, s.HandleKey(press).Lines);

        // Measured: 368 to 512 bytes, a few state records.
        long bytes = AllocatedPerCall(() => s.HandleKey(press));
        Assert.True(bytes <= 2_000, $"{key} allocated {bytes} bytes in {LineCount} lines; budget 2000.");
    }

    public static TheoryData<string> Edits => ["type", "backspace", "delete", "enter", "join previous", "join next",
        "paste", "tab", "tab back", "delete selection", "replace lines", "undo", "redo"];

    [Theory]
    [MemberData(nameof(Edits))]
    public void AnEdit_CopiesTheLineListOnce(string edit)
    {
        var s = Document(edited: true);
        var start = s with { CursorCol = 0 };
        var end = s with { CursorCol = s.CurrentLine.Length };
        var selected = s with { SelectionAnchor = (s.CursorRow + 3, 2) };
        var spaces = s.Insert("    ");
        var undone = s.Undo();
        Func<TextAreaState> run = edit switch
        {
            "type" => () => s.HandleKey(new KeyMsg(ConsoleKey.X, 'x')),
            "backspace" => () => s.HandleKey(new KeyMsg(ConsoleKey.Backspace, null)),
            "delete" => () => s.HandleKey(new KeyMsg(ConsoleKey.Delete, null)),
            "enter" => () => s.HandleKey(new KeyMsg(ConsoleKey.Enter, null)),
            "join previous" => () => start.HandleKey(new KeyMsg(ConsoleKey.Backspace, null)),
            "join next" => () => end.HandleKey(new KeyMsg(ConsoleKey.Delete, null)),
            "paste" => () => s.Insert("one\ntwo\nthree"),
            "tab" => () => s.InsertTab(4),
            "tab back" => () => spaces.Backspace(4),
            "delete selection" => () => selected.DeleteSelection(),
            "replace lines" => () => s.ReplaceLines(10, 12, ["a", "b"]),
            "undo" => () => s.Undo(),
            _ => () => undone.Redo(),
        };
        Assert.NotSame(s.Lines, run().Lines);

        // The one copy, and (measured) 456 to 1,198 bytes for the changed line, the undo step and the state records.
        long bytes = AllocatedPerCall(() => run());
        Assert.InRange(bytes, OneCopy, OneCopy + 4_000);
    }

    [Theory]
    [InlineData(ConsoleKey.LeftArrow)]
    [InlineData(ConsoleKey.RightArrow)]
    [InlineData(ConsoleKey.UpArrow)]
    [InlineData(ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.End)]
    public void MovingTheCursor_ReadsOnlyTheLinesItTouches(ConsoleKey key)
    {
        // A walk over the document allocates nothing, so the budgets above cannot see one. Counting reads can.
        var lines = new CountingLines(Text());
        var s = new TextAreaState(lines, LineCount / 2, 7);
        bool alongTheLine = key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.End;

        // The first move along a line takes the text out of this list: one walk to copy it, one for the undo history to
        // see that nothing changed. No later one comes back to it.
        lines.Reads = 0;
        var moved = s.HandleKey(new KeyMsg(key, null, Shift: true));
        Assert.InRange(lines.Reads, 1, alongTheLine ? 2 * LineCount + 20 : 20);

        lines.Reads = 0;
        moved.HandleKey(new KeyMsg(key, null, Shift: true));
        Assert.InRange(lines.Reads, 0, 20);
    }

    [Theory]
    [InlineData('j')]
    [InlineData('l')]
    [InlineData('w')]
    [InlineData('v')]
    public void AVimKeyThatMoves_ReadsOnlyTheLinesItTouches(char key)
    {
        var lines = new CountingLines(Text());
        var vim = new VimState(new TextAreaState(lines, LineCount / 2, 7)).WithViewport(40);

        lines.Reads = 0;
        var next = vim.HandleKey(new KeyMsg(ConsoleKey.NoName, key)).State;
        _ = next.DisplayText;
        Assert.InRange(lines.Reads, 1, 60);
    }

    private sealed class CountingLines(string[] lines) : IReadOnlyList<string>
    {
        public int Reads { get; set; }
        public int Count => lines.Length;

        public string this[int index]
        {
            get { Reads++; return lines[index]; }
        }

        public IEnumerator<string> GetEnumerator()
        {
            foreach (var line in lines) { Reads++; yield return line; }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
