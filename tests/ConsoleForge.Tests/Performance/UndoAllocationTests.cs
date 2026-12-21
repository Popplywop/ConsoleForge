using ConsoleForge.Core;

namespace ConsoleForge.Tests.Performance;

/// <summary>
/// Tier 1 budgets for undo history: a keystroke into a long document must cost what it did
/// before history existed, plus a small constant, however long the document or the history.
/// </summary>
public class UndoAllocationTests
{
    private static long AllocatedPerCall(Action action, int warmup = 50, int iterations = 200)
    {
        for (int i = 0; i < warmup; i++) action();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++) action();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }

    private static TextAreaState Document(int lines)
    {
        var text = new string[lines];
        for (int i = 0; i < lines; i++) text[i] = $"SELECT column_{i}, other_column FROM some_table WHERE id = {i};";
        return new TextAreaState(text, lines / 2, 10);
    }

    private static readonly KeyMsg X = new(ConsoleKey.X, 'x');

    [Fact]
    public void TypingIntoA3000LineDocument_AllocatesWithinBudget()
    {
        var on = Document(3000);
        var off = on with { MaxUndo = 0 };

        // Each call types from the same state, so every keystroke starts a fresh step: the worst case.
        long withHistory = AllocatedPerCall(() => on.HandleKey(X));
        long without = AllocatedPerCall(() => off.HandleKey(X));

        // Copying the line list is 3000 references (~24 KB) and was there before history.
        // History adds one step: the diff (a few small arrays and strings), a node and a clone;
        // measured +224 bytes on 24.5 KB, budget leaves room for JIT noise only.
        Assert.True(withHistory - without <= 600,
            $"history added {withHistory - without} bytes per keystroke ({withHistory} vs {without}); budget 600.");
        Assert.True(withHistory <= 30_000, $"{withHistory} bytes per keystroke into 3000 lines; budget 30000.");
    }

    [Fact]
    public void HistoryCost_DoesNotGrowWithDocumentSize()
    {
        var little = Document(100);
        var littleOff = little with { MaxUndo = 0 };
        long small = AllocatedPerCall(() => little.HandleKey(X)) - AllocatedPerCall(() => littleOff.HandleKey(X));
        var big = Document(3000);
        var bigOff = big with { MaxUndo = 0 };
        long large = AllocatedPerCall(() => big.HandleKey(X)) - AllocatedPerCall(() => bigOff.HandleKey(X));
        Assert.True(large <= small + 200, $"history cost {large} bytes on 3000 lines vs {small} on 100.");
    }

    [Fact]
    public void TypingAtTheHistoryLimit_CostsABoundedAmountMore()
    {
        // At the limit every new step also rebuilds the newest MaxUndo nodes; that is the
        // price of an exact bound, and it must stay small next to the document copy (measured: +5 KB on a 24 KB keystroke).
        var full = Document(3000);
        for (int i = 0; i < 150; i++) full = full.Insert("x"); // beyond the default limit of 100
        Assert.Equal(TextAreaState.DefaultMaxUndo, full.UndoDepth);

        var fresh = Document(3000);
        long atLimit = AllocatedPerCall(() => full.Insert("y"));
        long first = AllocatedPerCall(() => fresh.Insert("y"));
        Assert.True(atLimit - first <= 8_000, $"at the limit {atLimit} bytes vs {first} for the first step; budget +8000.");
    }

    [Fact]
    public void TypedRun_StoresOneStep_NotACopyPerKeystroke()
    {
        var s = Document(3000);
        for (int i = 0; i < 500; i++) s = s.HandleKey(X);
        Assert.Equal(1, s.UndoDepth);
    }

    [Fact]
    public void TypingIntoALongSingleLine_History_AddsLittle()
    {
        var on = new TextInputState(new string('a', 5000));
        var off = on with { MaxUndo = 0 };
        long added = AllocatedPerCall(() => on.HandleKey(X)) - AllocatedPerCall(() => off.HandleKey(X));
        Assert.True(added <= 400, $"history added {added} bytes per keystroke; budget 400.");
    }
}
