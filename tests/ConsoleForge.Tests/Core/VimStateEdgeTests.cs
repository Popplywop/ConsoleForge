using ConsoleForge.Core;
using FsCheck;
using FsCheck.Fluent;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

/// <summary>Empty buffers, the last line, grapheme clusters and wide characters, and properties over random key sequences.</summary>
public class VimStateEdgeTests
{
    private const string Family = "\U0001F468‍\U0001F469‍\U0001F467";   // one cluster, eight UTF-16 units
    private const string Thumb = "\U0001F44D\U0001F3FD";                           // an emoji and a skin tone: one cluster

    // ── Empty buffer ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("hjklwbeWBE0^$ggGfxFxtxTx;,nN")]
    [InlineData("xXDddyyYJrx>><<")]
    [InlineData("dwdbdedGdgg2dd3xd$d0")]
    [InlineData("vdvyVdVyVJV>V<")]
    [InlineData("uu<C-r><C-r>")]
    [InlineData("/x<CR>n:w<CR>")]
    public void EmptyBuffer_NothingThrowsAndTheDocumentStaysEmpty(string keys)
    {
        var s = From("|").Run(keys);
        Assert.Equal((0, 0), (s.Text.CursorRow, s.Text.CursorCol));
        Assert.True(s.Text.IsEmpty);
    }

    [Theory]
    [InlineData("ixy<Esc>", "x|y")]
    [InlineData("cwxy<Esc>", "x|y")]
    [InlineData("pP", "|")]
    [InlineData("yyp", "\n|")]
    [InlineData("vcx<Esc>", "|x")]
    [InlineData("oa<Esc>", "\n|a")]
    public void EmptyBuffer_EditsStillWork(string keys, string after) =>
        Assert.Equal(after, Show(From("|").Run(keys)));

    [Fact]
    public void EmptyBuffer_MotionsLeaveItEmpty()
    {
        var s = From("|").Run("hjklwbeWBE0^$ggGnN;,");
        Assert.True(s.Text.IsEmpty);
        Assert.Equal(0, s.Text.UndoDepth);
    }

    [Fact]
    public void EmptyLines_AreWordsAndStopsForW_AndTheCursorMayStandOnThem()
    {
        Assert.Equal("a\n|\nb", Show(From("|a\n\nb").Run("w")));
        Assert.Equal("a\n\n|b", Show(From("|a\n\nb").Run("ww")));
        Assert.Equal("a\n|\nb", Show(From("a\n\n|b").Run("b")));
        Assert.Equal("|a\n\nb", Show(From("a\n\n|b").Run("bb")));
        Assert.Equal("a\n|\nb", Show(From("|a\n\nb").Run("j")));
        Assert.Equal("a\n|\nb", Show(From("a\n\n|b").Run("k")));
    }

    // ── The last line has no newline after it ────────────────────────────────

    [Theory]
    [InlineData("a\n|b", "ox<Esc>", "a\nb\n|x")]
    [InlineData("a\n|b", "J", "a\n|b")]
    [InlineData("a\n|b", "ddp", "a\n|b")]
    [InlineData("a\n|b", "yyp", "a\nb\n|b")]
    [InlineData("a\nb|", "x", "a\n|")]
    [InlineData("a\n|b", "dwx", "a\n|")]
    [InlineData("a\n|b", "dw", "a\n|")]
    [InlineData("a\nb c|", "dw", "a\nb| ")]
    [InlineData("a\n|b", "$p", "a\n|b")]
    [InlineData("a\n|b", "jj", "a\n|b")]
    [InlineData("a\n|b", "G", "a\n|b")]
    public void LastLine(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void LastLineWithoutANewline_TextHasNoTrailingBreak()
    {
        var s = From("|a\nb").Run("Gox<Esc>");
        Assert.Equal("a\nb\nx", s.Text.Text());
        Assert.Equal("a\nb", s.Run("u").Text.Text());
    }

    // ── Grapheme clusters ─────────────────────────────────────────────────────

    [Fact]
    public void Cursor_StepsOverAClusterAsOneCharacter()
    {
        var s = From($"|a{Thumb}b{Family}c");
        Assert.Equal(1, s.Run("l").Text.CursorCol);
        Assert.Equal(1 + Thumb.Length, s.Run("ll").Text.CursorCol);
        Assert.Equal(2 + Thumb.Length + Family.Length, s.Run("llll").Text.CursorCol);
        Assert.Equal(s.Run("llll").Text.CursorCol, s.Run("lllllll").Text.CursorCol);
        Assert.Equal(1, s.Run("$hhh").Text.CursorCol);   // from c back: family, b, thumb
        Assert.Equal(0, s.Run("$hhhh").Text.CursorCol);
    }

    [Theory]
    [InlineData("a|👍🏽b", "x", "a|b")]
    [InlineData("a|👍🏽b", "rx", "a|xb")]
    [InlineData("a|👍🏽b", "dl", "a|b")]
    [InlineData("a|👍🏽b", "dh", "|👍🏽b")]
    [InlineData("a👍🏽|b", "X", "a|b")]
    [InlineData("|éx", "x", "|x")]
    [InlineData("|éx", "lx", "|é")]
    [InlineData("|ab", "A<Esc>", "a|b")]
    public void Edits_TakeWholeClusters(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void EndOfLine_LandsOnTheStartOfTheLastCluster()
    {
        var s = From($"|ab{Family}").Run("$");
        Assert.Equal(2, s.Text.CursorCol);
        Assert.Equal($"ab|{Family}", Show(s));
        Assert.Equal("a|b", Show(s.Run("x")));
    }

    [Fact]
    public void EscFromInsert_StepsBackOverAWholeCluster()
    {
        var s = From("|a").Run("A").Paste(Thumb).Run("<Esc>");
        Assert.Equal($"a|{Thumb}", Show(s));
    }

    [Fact]
    public void ReplaceAndDelete_OnAFamilyEmoji()
    {
        Assert.Equal("|x", Show(From($"|{Family}").Run("rx")));
        Assert.Equal("|", Show(From($"|{Family}").Run("x")));
        Assert.Equal("|b", Show(From($"|{Family}b").Run("dl")));
    }

    [Fact]
    public void FindingACharacter_SkipsThoseInsideAClusterAsAWhole()
    {
        // The comma is a cluster of its own; the one inside "é," is not, because the combining mark follows it.
        var s = From("|a,b").Run("f,");
        Assert.Equal("a|,b", Show(s));
    }

    [Fact]
    public void WideCharacters_AreWordCharactersAndCountOneStep()
    {
        Assert.Equal("日本語 |x", Show(From("|日本語 x").Run("w")));
        Assert.Equal("日本|語 x", Show(From("|日本語 x").Run("e")));
        Assert.Equal("日|本語 x", Show(From("|日本語 x").Run("l")));
        Assert.Equal("|本語 x", Show(From("|日本語 x").Run("x")));
    }

    // ── Properties ────────────────────────────────────────────────────────────

    private static readonly string[] Chunks =
        ["foo", "bar_1", " ", "  ", ".", ",", "-", "\t", Thumb, Family, "é", "日本", "\n", "\n", "x", "(", ")", "{", "}", "[", "<", ">", "'", "\"", "`", "\n\n"];

    private static readonly string[] Motions =
    [
        "h", "j", "k", "l", "w", "b", "e", "W", "B", "E", "0", "^", "$", "gg", "G", "2h", "3j", "2k", "4l", "2w", "3b", "2e",
        "5G", "2gg", "fx", "Fx", "tx", "Tx", "f,", "t.", ";", ",", "n", "N", "2;", "3n", "<Left>", "<Right>", "<Up>", "<Down>",
        "<Home>", "<End>", "10l", "10j", "v", "V", "<Esc>vo", "<Esc>", "9w", "9b", "<C-d>", "<C-u>", "<C-f>", "<C-b>", "<C-e>", "<C-y>", "H", "M", "L", "2H", "2L", "zz", "zt", "zb", "%", "{", "}", "2}", "3{", "50%", "v%", "v}", "/foo<CR>", "?x<CR>", "/e<CR>",
    ];

    private static bool OnBoundary(string line, int col)
    {
        var bounds = new HashSet<int> { line.Length };
        foreach (var offset in System.Globalization.StringInfo.ParseCombiningCharacters(line)) bounds.Add(offset);
        return bounds.Contains(col);
    }

    private static void AssertCursorIsValid(VimState s)
    {
        var t = s.Text;
        Assert.InRange(t.CursorRow, 0, t.Lines.Count - 1);
        var line = t.Lines[t.CursorRow];
        Assert.True(OnBoundary(line, t.CursorCol), $"column {t.CursorCol} splits a cluster in \"{line}\"");
        if (s.Mode is VimMode.Normal or VimMode.Visual or VimMode.VisualLine)
            Assert.True(line.Length == 0 ? t.CursorCol == 0 : t.CursorCol < line.Length,
                $"cursor at {t.CursorCol} is past the last character of \"{line}\"");
        if (s.ViewportHeight > 0)
        {
            // The window holds the cursor and starts inside the document.
            Assert.InRange(s.ScrollRow, 0, t.Lines.Count - 1);
            Assert.InRange(t.CursorRow, s.ScrollRow, s.ScrollRow + s.ViewportHeight - 1);
        }
        if (s.VisualAnchor is { } a)
        {
            Assert.InRange(a.Row, 0, t.Lines.Count - 1);
            Assert.InRange(a.Col, 0, t.Lines[a.Row].Length);
        }
    }

    [Fact]
    public void RandomMotions_NeverLeaveTheDocumentOrChangeIt()
    {
        var program =
            from text in Gen.Elements(Chunks).ListOf()
            from row in Gen.Choose(0, 5)
            from col in Gen.Choose(0, 12)
            from height in Gen.Choose(0, 6)
            from steps in Gen.Choose(0, Motions.Length - 1).ListOf()
            select (Text: string.Concat(text), Row: row, Col: col, Height: height, Steps: steps.ToArray());

        Prop.ForAll(Arb.From(program), p =>
        {
            var start = new VimState(new TextAreaState(p.Text.Split('\n'), p.Row, p.Col)).WithViewport(p.Height);
            var lines = start.Text.Lines;
            var s = start;
            // Searches need something to find; none of these edits anything either.
            foreach (var i in p.Steps)
            {
                s = s.Run(Motions[i]);
                AssertCursorIsValid(s);
                Assert.Same(lines, s.Text.Lines);
                Assert.Equal(0, s.Text.UndoDepth);
                Assert.Equal("", s.PendingKeys);
            }
        }).QuickCheckThrowOnFailure();
    }

    private static readonly string[] Commands =
    [
        "x", "X", "dw", "db", "de", "dd", "D", "d$", "d0", "dj", "dk", "dG", "dgg", "d2w", "2dd", "3x", "dfx", "dtx",
        "cwa<Esc>", "ccb<Esc>", "C-<Esc>", "s.<Esc>", "ia<Esc>", "Ab<Esc>", "Ic<Esc>", "ox<Esc>", "Oy<Esc>",
        "yy", "yw", "y$", "p", "P", "3p", "yyp", "yyP", "ddp", "J", "3J", "rz", "2rq", ">>", "<<", ">j", "<G", "2>>",
        "diw", "daw", "ciwq<Esc>", "yiw", "diW", "d2aw", "di(", "da(", "ci(x<Esc>", "d2i(", "di{", "da{", "ci{z<Esc>", "di[", "di<",
        "di'", "da\"", "ci\"y<Esc>", "d2i'", "yi`", "dip", "dap", "d2ip", ">ip", "vi(d", "va{y", "viwiwd", "vipd", "vapy", "vi\"c!<Esc>",
        "dL", "dH", ">L", "<C-d>dd", "<C-f>x", "<C-d>p", "zzdd", "d%", "y%", "c%q<Esc>", "d}", "d{", "y}", ">}", "<{", "3ix<Esc>", "2ofoo<Esc>", "3Ay<Esc>", "2Ob<Esc>", ".", "3.", "dw.", "x.", "ciwq<Esc>.", "ox<Esc>.", ">>.", "vld.", "Vjd.", "yiwviwp", "yyVp", "yiwviwP", "viwp<Esc>", "yyvlp", "vi(p<Esc>",
        "vld", "vjy", "Vd", "Vj>", "VjJ", "vwc!<Esc>", "vhd", "Vkd", "vjp<Esc>", "2/x<CR>", "3?x<CR>", "2/e<CR>",
        "w", "b", "j", "k", "l", "h", "$", "0", "G", "gg", "/x<CR>", "n", ":w<CR>", ":2<CR>", "v<Esc>",
    ];

    [Fact]
    public void RandomCommands_KeepTheCursorValid_AndUndoWalksBackToTheStart()
    {
        var program =
            from text in Gen.Elements(Chunks).ListOf()
            from height in Gen.Choose(0, 6)
            from steps in Gen.Choose(0, Commands.Length - 1).ListOf()
            select (Text: string.Concat(text), Height: height, Steps: steps.ToArray());

        Prop.ForAll(Arb.From(program), p =>
        {
            var original = new TextAreaState(p.Text.Split('\n'));
            var s = new VimState(original).WithViewport(p.Height);
            foreach (var i in p.Steps)
            {
                s = s.Run(Commands[i]);
                AssertCursorIsValid(s);
                Assert.Equal("", s.PendingKeys);
                Assert.Equal(VimMode.Normal, s.Mode);
            }

            string final = s.Text.Text();
            int steps = s.Text.UndoDepth;
            var back = s;
            for (int i = 0; i < steps; i++)
            {
                back = back.Run("u");
                AssertCursorIsValid(back);
            }
            Assert.Equal(original.Text(), back.Text.Text());

            var forward = back;
            for (int i = 0; i < steps; i++) forward = forward.Run("<C-r>");
            Assert.Equal(final, forward.Text.Text());
        }).QuickCheckThrowOnFailure();
    }
}
