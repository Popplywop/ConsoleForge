using ConsoleForge.Core;
using ConsoleForge.Tests.Core;

namespace ConsoleForge.Tests.Performance;

/// <summary>
/// Tier 1 budgets for Vim motions: a motion moves the cursor and nothing else, so on a 3000-line
/// document it must cost what a cursor move costs, not what copying the line list would (about 24 KB).
/// </summary>
public class VimAllocationTests
{
    private static long AllocatedPerCall(Func<object?> action, int warmup = 50, int iterations = 200)
    {
        for (int i = 0; i < warmup; i++) action();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++) action();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }

    private static VimState Document(int lines)
    {
        var text = new string[lines];
        for (int i = 0; i < lines; i++) text[i] = $"SELECT column_{i}, other_column FROM some_table WHERE id = {i};";
        return new VimState(new TextAreaState(text, lines / 2, 10));
    }


    [Theory]
    [InlineData("j")]
    [InlineData("k")]
    [InlineData("w")]
    [InlineData("e")]
    [InlineData("b")]
    [InlineData("$")]
    [InlineData("0")]
    [InlineData("fo")]
    [InlineData("5l")]
    public void ANormalModeMotion_On3000Lines_DoesNotCopyTheDocument(string keys)
    {
        var big = Document(3000);
        var small = Document(100);
        var script = VimKit.Keys(keys).ToArray();

        long onBig = AllocatedPerCall(() => Press(big, script));
        long onSmall = AllocatedPerCall(() => Press(small, script));

        // Measured: 616 bytes for a one-key motion (the new VimState and TextAreaState records, the parsed
        // command and the cursor normalisation), 840 for the two-key ones. The ceiling leaves room for JIT
        // noise and is far under the ~24 KB that copying the line list would add.
        Assert.True(onBig <= 1_200, $"'{keys}' allocated {onBig} bytes on 3000 lines; budget 1200.");
        Assert.True(onBig <= onSmall + 300, $"'{keys}' costs {onBig} bytes on 3000 lines but {onSmall} on 100: it scales with the document.");
    }

    [Fact]
    public void APendingKey_AllocatesLittle()
    {
        var big = Document(3000);
        long bytes = AllocatedPerCall(() => big.HandleKey(new KeyMsg(ConsoleKey.NoName, 'd')));
        // Measured 232 bytes: the new VimState holding the pending string.
        Assert.True(bytes <= 500, $"a pending key allocated {bytes} bytes; budget 500.");
    }

    [Fact]
    public void AMotionKeepsTheSameLineList()
    {
        var big = Document(3000);
        var moved = big.HandleKey(new KeyMsg(ConsoleKey.NoName, 'j')).State;
        Assert.Same(big.Text.Lines, moved.Text.Lines);
    }

    [Theory]
    [InlineData(">1000j")]
    [InlineData("<1000j")]
    [InlineData("1000J")]
    public void IndentingOrJoiningAThousandLines_CopiesTheDocumentOnce_NotOncePerLine(string keys)
    {
        var big = new VimState(new TextAreaState(Document(3000).Text.Lines, 100, 0));
        // "<" has something to take away only after an indent.
        if (keys[0] == '<') big = big.Run(">1000j");
        var script = VimKit.Keys(keys).ToArray();

        long bytes = AllocatedPerCall(() => Press(big, script), warmup: 3, iterations: 10);

        // Per-line editing copied the 24 KB line list a thousand times: 24 MB and quadratic. One bulk edit
        // copies it once and builds each new line. Measured: 220 KB for > and <, 565 KB for J (the joined line is
        // 70 KB of text, built, copied into the undo step and read back); the ceiling is 40 times under the old cost.
        Assert.True(bytes <= 1_000_000, $"'{keys}' over 1000 lines allocated {bytes} bytes; budget 1000000.");
    }

    // A document of parenthesised lists: the cursor sits inside the one in the middle, as a SQL editor's would.
    private static VimState Parenthesised(int lines)
    {
        var text = new string[lines];
        for (int i = 0; i < lines; i++) text[i] = $"  f(a{i}, (b{i} + c), 'quoted {i}') -- row {i}";
        return new VimState(new TextAreaState(text, lines / 2, 8));
    }

    [Theory]
    [InlineData("yiw")]
    [InlineData("yaw")]
    [InlineData("yi(")]
    [InlineData("ya(")]
    [InlineData("y2i(")]
    [InlineData("yi'")]
    [InlineData("vi(")]
    [InlineData("vip")]
    public void ATextObjectLookup_On3000Lines_DoesNotCopyTheDocument(string keys)
    {
        var big = Parenthesised(3000);
        var small = Parenthesised(100);
        var script = VimKit.Keys(keys).ToArray();

        long onBig = AllocatedPerCall(() => Press(big, script));
        long onSmall = AllocatedPerCall(() => Press(small, script));

        // Measured: about 1.8 KB for a yank (the lookup, the text taken, the new state and its pending-key
        // bookkeeping), 1.1 KB for y2i(, 1.6 KB for the Visual ones. A copy of the 3000-line list would add 24 KB, and a scan that
        // built strings per line far more. "vip" selects a 3000-line paragraph and takes no text.
        Assert.True(onBig <= 3_000, $"'{keys}' allocated {onBig} bytes on 3000 lines; budget 3000.");
        Assert.True(onBig <= onSmall + 300, $"'{keys}' costs {onBig} bytes on 3000 lines but {onSmall} on 100: it scales with the document.");
    }

    // One block from the first line to the last, so % and } have to walk the whole document to find their end.
    private static VimState Spanning(int lines)
    {
        var text = new string[lines];
        for (int i = 0; i < lines; i++) text[i] = $"  SELECT column_{i}, other_column FROM some_table WHERE id = {i};";
        text[0] = "(";
        text[^1] = ")";
        return new VimState(new TextAreaState(text, 0, 0));
    }

    [Theory]
    [InlineData("%")]
    [InlineData("}")]
    [InlineData("d%")]
    [InlineData("y}")]
    public void AWholeDocumentScan_DoesNotCopyTheLinesOrBuildStrings(string keys)
    {
        var big = Spanning(3000);
        var small = Spanning(100);
        var script = VimKit.Keys(keys).ToArray();

        long onBig = AllocatedPerCall(() => Press(big, script), warmup: 5, iterations: 20);
        long onSmall = AllocatedPerCall(() => Press(small, script), warmup: 5, iterations: 20);

        // The scan reads every line in place: % and } measured 760 bytes, the cost of any cursor move. "d%" and
        // "y}" take the 3000 lines they cross into a register and an undo step, which is the text and nothing
        // else (about 850 KB measured), so only the pure jumps are held to the cost of a cursor move.
        if (keys is "%" or "}")
        {
            Assert.True(onBig <= 1_200, $"'{keys}' allocated {onBig} bytes walking 3000 lines; budget 1200.");
            Assert.True(onBig <= onSmall + 300, $"'{keys}' costs {onBig} bytes on 3000 lines but {onSmall} on 100.");
        }
        else Assert.True(onBig <= 1_300_000, $"'{keys}' allocated {onBig} bytes on 3000 lines.");
    }

    [Theory]
    [InlineData("<C-d>")]
    [InlineData("<C-u>")]
    [InlineData("<C-f>")]
    [InlineData("<C-b>")]
    [InlineData("<C-e>")]
    [InlineData("<C-y>")]
    [InlineData("H")]
    [InlineData("M")]
    [InlineData("L")]
    [InlineData("zz")]
    [InlineData("zt")]
    public void Paging_CostsTheSameOnAnyDocumentSize(string keys)
    {
        var big = Document(3000).WithViewport(30);
        var small = Document(100).WithViewport(30);
        var script = VimKit.Keys(keys).ToArray();

        long onBig = AllocatedPerCall(() => Press(big, script));
        long onSmall = AllocatedPerCall(() => Press(small, script));

        // Measured: 760 to 1000 bytes: one parsed command, the motion and the new state records.
        Assert.True(onBig <= 2_000, $"'{keys}' allocated {onBig} bytes on 3000 lines; budget 2000.");
        Assert.True(onBig <= onSmall + 300, $"'{keys}' costs {onBig} bytes on 3000 lines but {onSmall} on 100: it scales with the document.");
    }

    private static object? Press(VimState s, KeyMsg[] keys)
    {
        foreach (var k in keys) s = s.HandleKey(k).State;
        return s;
    }
}
