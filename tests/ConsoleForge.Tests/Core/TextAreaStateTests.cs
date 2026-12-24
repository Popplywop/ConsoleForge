using ConsoleForge.Core;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

public class TextAreaStateTests
{
    private static KeyMsg Key(ConsoleKey k, char? ch = null, bool ctrl = false) => new(k, ch, Ctrl: ctrl);
    private static KeyMsg Char(char c) => new(ConsoleKey.NoName, c);

    // ── Invariants ────────────────────────────────────────────────────────────

    [Fact]
    public void EmptyDocument_IsOneEmptyLine()
    {
        var s = new TextAreaState();
        Assert.True(s.IsEmpty);
        Assert.Single(s.Lines);
        Assert.Equal("", s.CurrentLine);
    }

    [Fact]
    public void NullOrEmptyLines_BecomeOneEmptyLine()
    {
        Assert.Single(new TextAreaState(null).Lines);
        Assert.Single(new TextAreaState([]).Lines);
    }

    [Fact]
    public void CursorClampsIntoTheDocument()
    {
        var s = new TextAreaState(["ab", "cd"], cursorRow: 9, cursorCol: 9);
        Assert.Equal(1, s.CursorRow);
        Assert.Equal(2, s.CursorCol);
    }

    [Fact]
    public void ReplacingLines_RenormalisesTheCursor()
    {
        var s = new TextAreaState(["aaaa", "bbbb", "cccc"], cursorRow: 2, cursorCol: 4);
        var shorter = s with { Lines = new[] { "x" } };

        Assert.Equal(0, shorter.CursorRow);
        Assert.Equal(1, shorter.CursorCol);
    }

    // ── Grapheme clusters, the bug the widget had ─────────────────────────────

    [Fact]
    public void CursorMovesOverAnEmojiAsOneUnit()
    {
        // "🙂" is a surrogate pair — two UTF-16 units, one cluster. The old widget
        // stepped by char and could land between the halves.
        var s = new TextAreaState(["a🙂b"], cursorRow: 0, cursorCol: 1);
        var right = s.HandleKey(Key(ConsoleKey.RightArrow));

        Assert.Equal(3, right.CursorCol); // skipped the whole pair, not half of it
    }

    [Fact]
    public void BackspaceDeletesAWholeCluster()
    {
        var s = new TextAreaState(["a🙂"], cursorRow: 0, cursorCol: 3);
        var back = s.HandleKey(Key(ConsoleKey.Backspace));

        Assert.Equal("a", back.CurrentLine);
    }

    [Fact]
    public void ACursorLandingMidClusterIsSnappedBack()
    {
        var s = new TextAreaState(["a🙂b"], cursorRow: 0, cursorCol: 2); // inside the pair
        Assert.Equal(1, s.CursorCol);
    }

    // ── Single-line editing is TextInputState's ───────────────────────────────

    [Fact]
    public void PrintableCharactersInsertAtTheCursor()
    {
        var s = new TextAreaState(["ac"], cursorRow: 0, cursorCol: 1).HandleKey(Char('b'));
        Assert.Equal("abc", s.CurrentLine);
        Assert.Equal(2, s.CursorCol);
    }

    [Fact]
    public void WordJumpsAndKillsComeForFree()
    {
        // The widget never had these; delegating picked them up, as TextInput did.
        var s = new TextAreaState(["one two three"], cursorRow: 0, cursorCol: 13);

        Assert.Equal(8, s.HandleKey(Key(ConsoleKey.LeftArrow, ctrl: true)).CursorCol);
        Assert.Equal("one two ", s.HandleKey(Key(ConsoleKey.W, ctrl: true)).CurrentLine);
        Assert.Equal("", s.HandleKey(Key(ConsoleKey.U, ctrl: true)).CurrentLine);
    }

    // ── Crossing lines is this type's own ─────────────────────────────────────

    [Fact]
    public void LeftAtColumnZero_GoesToTheEndOfThePreviousLine()
    {
        var s = new TextAreaState(["abc", "def"], cursorRow: 1, cursorCol: 0);
        var moved = s.HandleKey(Key(ConsoleKey.LeftArrow));

        Assert.Equal(0, moved.CursorRow);
        Assert.Equal(3, moved.CursorCol);
    }

    [Fact]
    public void RightAtEndOfLine_GoesToTheStartOfTheNext()
    {
        var s = new TextAreaState(["abc", "def"], cursorRow: 0, cursorCol: 3);
        var moved = s.HandleKey(Key(ConsoleKey.RightArrow));

        Assert.Equal(1, moved.CursorRow);
        Assert.Equal(0, moved.CursorCol);
    }

    [Fact]
    public void UpAndDownKeepTheColumnWhereTheLineAllows()
    {
        var s = new TextAreaState(["longer line", "short", "longer line"], cursorRow: 0, cursorCol: 11);

        var down = s.HandleKey(Key(ConsoleKey.DownArrow));
        Assert.Equal(1, down.CursorRow);
        Assert.Equal(5, down.CursorCol); // clipped to the short line
    }

    [Fact]
    public void AtTheDocumentEdges_UpAndDownDoNothing()
    {
        var top = new TextAreaState(["a", "b"], cursorRow: 0);
        var bottom = new TextAreaState(["a", "b"], cursorRow: 1);

        Assert.Same(top, top.HandleKey(Key(ConsoleKey.UpArrow)));
        Assert.Same(bottom, bottom.HandleKey(Key(ConsoleKey.DownArrow)));
    }

    [Fact]
    public void EnterSplitsTheLineAtTheCursor()
    {
        var s = new TextAreaState(["abcd"], cursorRow: 0, cursorCol: 2).HandleKey(Key(ConsoleKey.Enter, '\r'));

        Assert.Equal(new[] { "ab", "cd" }, s.Lines);
        Assert.Equal(1, s.CursorRow);
        Assert.Equal(0, s.CursorCol);
    }

    [Fact]
    public void BackspaceAtColumnZero_JoinsOntoThePreviousLine()
    {
        var s = new TextAreaState(["ab", "cd"], cursorRow: 1, cursorCol: 0).HandleKey(Key(ConsoleKey.Backspace));

        Assert.Equal(new[] { "abcd" }, s.Lines);
        Assert.Equal(0, s.CursorRow);
        Assert.Equal(2, s.CursorCol); // at the seam
    }

    [Fact]
    public void DeleteAtEndOfLine_PullsTheNextLineUp()
    {
        var s = new TextAreaState(["ab", "cd"], cursorRow: 0, cursorCol: 2).HandleKey(Key(ConsoleKey.Delete));

        Assert.Equal(new[] { "abcd" }, s.Lines);
        Assert.Equal(2, s.CursorCol);
    }

    [Fact]
    public void JoiningAtTheDocumentEdges_DoesNothing()
    {
        var first = new TextAreaState(["ab"], cursorRow: 0, cursorCol: 0);
        var last = new TextAreaState(["ab"], cursorRow: 0, cursorCol: 2);

        Assert.Same(first, first.HandleKey(Key(ConsoleKey.Backspace)));
        Assert.Same(last, last.HandleKey(Key(ConsoleKey.Delete)));
    }

    // ── MaxLines ──────────────────────────────────────────────────────────────

    [Fact]
    public void AtMaxLines_EnterDoesNothing()
    {
        var s = new TextAreaState(["a", "b"], cursorRow: 1, cursorCol: 1, maxLines: 2);
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.Enter, '\r')));
    }

    // ── Paste ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Insert_SplitsOnNewlines()
    {
        var s = new TextAreaState(["ad"], cursorRow: 0, cursorCol: 1).Insert("b\nc");

        Assert.Equal(new[] { "ab", "cd" }, s.Lines);
        Assert.Equal(1, s.CursorRow);
        Assert.Equal(1, s.CursorCol);
    }

    [Fact]
    public void Insert_NormalisesCarriageReturns()
    {
        Assert.Equal(new[] { "a", "b" }, new TextAreaState([""]).Insert("a\r\nb").Lines);
        Assert.Equal(new[] { "a", "b" }, new TextAreaState([""]).Insert("a\rb").Lines);
    }

    [Fact]
    public void Insert_WithoutNewlines_StaysOnOneLine()
    {
        var s = new TextAreaState(["ac"], cursorRow: 0, cursorCol: 1).Insert("b");
        Assert.Equal(new[] { "abc" }, s.Lines);
    }

    // ── No-op signalling ──────────────────────────────────────────────────────

    [Fact]
    public void AKeyThatChangesNothing_ReturnsTheSameInstance()
    {
        var s = new TextAreaState(["ab"], cursorRow: 0, cursorCol: 0);
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.F5)));
        Assert.Same(s, s.HandleKey(null!));
        Assert.Same(s, s.Insert(""));
    }

    [Fact]
    public void Text_JoinsTheLines()
    {
        Assert.Equal("a\nb", new TextAreaState(["a", "b"]).Text());
        Assert.Equal("a|b", new TextAreaState(["a", "b"]).Text("|"));
    }

    // ── Selection ─────────────────────────────────────────────────────────────

    private static KeyMsg Shift(ConsoleKey k, bool ctrl = false) => new(k, null, Shift: true, Ctrl: ctrl);

    private static TextAreaState Press(TextAreaState s, params KeyMsg[] keys)
    {
        foreach (var k in keys) s = s.HandleKey(k);
        return s;
    }

    private static readonly string[] Poem = ["alpha", "beta", "gamma"];

    [Fact]
    public void NewState_HasNoSelection()
    {
        var s = new TextAreaState(Poem, 1, 2);
        Assert.False(s.HasSelection);
        Assert.Null(s.SelectionAnchor);
        Assert.Equal("", s.SelectedText);
        Assert.Equal((1, 2), s.SelectionStart);
        Assert.Equal((1, 2), s.SelectionEnd);
    }

    [Fact]
    public void ShiftRight_SelectsWithinALine()
    {
        var s = Press(new TextAreaState(Poem, 0, 1), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.RightArrow));
        Assert.Equal("lp", s.SelectedText);
        Assert.Equal((0, 1), s.SelectionAnchor);
        Assert.Equal(3, s.CursorCol);
    }

    [Fact]
    public void ShiftLeft_SelectsBackwards()
    {
        var s = Press(new TextAreaState(Poem, 0, 3), Shift(ConsoleKey.LeftArrow), Shift(ConsoleKey.LeftArrow));
        Assert.Equal(((0, 1), (0, 3)), (s.SelectionStart, s.SelectionEnd));
        Assert.Equal("lp", s.SelectedText);
    }

    [Fact]
    public void ShiftDown_SelectsAcrossLines()
    {
        var s = Press(new TextAreaState(Poem, 0, 2), Shift(ConsoleKey.DownArrow), Shift(ConsoleKey.DownArrow));
        Assert.Equal("pha\nbeta\nga", s.SelectedText);
        Assert.Equal((2, 2), (s.CursorRow, s.CursorCol));
    }

    [Fact]
    public void ShiftUp_SelectsBackwardsAcrossLines()
    {
        var s = Press(new TextAreaState(Poem, 2, 2), Shift(ConsoleKey.UpArrow));
        Assert.Equal("ta\nga", s.SelectedText);
        Assert.Equal(((1, 2), (2, 2)), (s.SelectionStart, s.SelectionEnd));
    }

    [Fact]
    public void ShiftRight_AtLineEnd_SelectsTheLineBreak()
    {
        var s = Press(new TextAreaState(Poem, 0, 5), Shift(ConsoleKey.RightArrow));
        Assert.Equal("\n", s.SelectedText);
        Assert.Equal((1, 0), (s.CursorRow, s.CursorCol));
    }

    [Fact]
    public void ShiftLeft_AtLineStart_SelectsTheLineBreak()
    {
        var s = Press(new TextAreaState(Poem, 1, 0), Shift(ConsoleKey.LeftArrow));
        Assert.Equal("\n", s.SelectedText);
    }

    [Fact]
    public void ShiftHomeAndEnd_SelectToTheLineEdges()
    {
        Assert.Equal("al", new TextAreaState(Poem, 0, 2).HandleKey(Shift(ConsoleKey.Home)).SelectedText);
        Assert.Equal("ha", new TextAreaState(Poem, 0, 3).HandleKey(Shift(ConsoleKey.End)).SelectedText);
    }

    [Fact]
    public void CtrlShiftRight_SelectsAWord()
    {
        var s = new TextAreaState(["one two"], 0, 0).HandleKey(Shift(ConsoleKey.RightArrow, ctrl: true));
        Assert.Equal("one ", s.SelectedText);
    }

    [Theory]
    [InlineData(ConsoleKey.LeftArrow)]
    [InlineData(ConsoleKey.RightArrow)]
    [InlineData(ConsoleKey.UpArrow)]
    [InlineData(ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.Home)]
    [InlineData(ConsoleKey.End)]
    public void PlainMovement_CollapsesTheSelection(ConsoleKey key)
    {
        var selected = Press(new TextAreaState(Poem, 1, 1), Shift(ConsoleKey.RightArrow));
        Assert.True(selected.HasSelection);
        Assert.False(selected.HandleKey(Key(key)).HasSelection);
    }

    [Fact]
    public void ShiftAtTheDocumentEdge_ReturnsTheSameInstance()
    {
        var s = new TextAreaState(Poem, 0, 0);
        Assert.Same(s, s.HandleKey(Shift(ConsoleKey.UpArrow)));
    }

    [Fact]
    public void ShiftMovement_KeepsTheSelection_WhenTheCursorCannotMove()
    {
        var s = Press(new TextAreaState(Poem, 2, 3), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.RightArrow));
        Assert.Same(s, s.HandleKey(Shift(ConsoleKey.RightArrow)));
    }

    [Fact]
    public void Typing_ReplacesTheSelection()
    {
        var s = Press(new TextAreaState(Poem, 0, 2), Shift(ConsoleKey.DownArrow), Char('X'));
        Assert.Equal(["alXta", "gamma"], s.Lines);
        Assert.Equal((0, 3), (s.CursorRow, s.CursorCol));
        Assert.False(s.HasSelection);
    }

    [Theory]
    [InlineData(ConsoleKey.Backspace, false)]
    [InlineData(ConsoleKey.Delete, false)]
    [InlineData(ConsoleKey.Backspace, true)]
    [InlineData(ConsoleKey.W, true)]
    public void DeletionKeys_RemoveTheSelectionAcrossLines(ConsoleKey key, bool ctrl)
    {
        var s = Press(new TextAreaState(Poem, 0, 2), Shift(ConsoleKey.DownArrow), Shift(ConsoleKey.DownArrow));
        var next = s.HandleKey(Key(key, ctrl: ctrl));
        Assert.Equal(["almma"], next.Lines);
        Assert.Equal((0, 2), (next.CursorRow, next.CursorCol));
    }

    [Fact]
    public void Enter_ReplacesTheSelectionWithALineBreak()
    {
        var s = Press(new TextAreaState(Poem, 0, 2), Shift(ConsoleKey.End));
        var next = s.HandleKey(Key(ConsoleKey.Enter));
        Assert.Equal(["al", "", "beta", "gamma"], next.Lines);
        Assert.Equal((1, 0), (next.CursorRow, next.CursorCol));
    }

    [Fact]
    public void Enter_AtTheLineLimit_ChangesNothing_WhenSelectionStaysOnOneLine()
    {
        var s = Press(new TextAreaState(["abc", "def"], 0, 0, maxLines: 2), Shift(ConsoleKey.RightArrow));
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.Enter)));
    }

    [Fact]
    public void Insert_ReplacesTheSelection_AsPasteDoes()
    {
        var s = Press(new TextAreaState(Poem, 0, 2), Shift(ConsoleKey.DownArrow));
        var next = s.Insert("x\ny");
        Assert.Equal(["alx", "yta", "gamma"], next.Lines);
        Assert.Equal((1, 1), (next.CursorRow, next.CursorCol));
    }

    [Fact]
    public void SelectAll_SelectsTheWholeDocument()
    {
        var s = new TextAreaState(Poem, 1, 1).SelectAll();
        Assert.Equal("alpha\nbeta\ngamma", s.SelectedText);
        Assert.Equal((0, 0), s.SelectionAnchor);
        Assert.Equal((2, 5), (s.CursorRow, s.CursorCol));
        Assert.Same(s, s.SelectAll());
    }

    [Fact]
    public void SelectAll_OnAnEmptyDocument_IsANoOp()
    {
        var s = new TextAreaState();
        Assert.Same(s, s.SelectAll());
    }

    [Fact]
    public void Copy_ReturnsTheSelectionAsAClipboardCommand_AndKeepsTheState()
    {
        var s = Press(new TextAreaState(Poem, 0, 3), Shift(ConsoleKey.DownArrow));
        var (next, cmd) = s.Copy();
        Assert.Same(s, next);
        Assert.Equal("ha\nbet", ClipboardCmd.TextOf(cmd));
    }

    [Fact]
    public void Cut_AcrossLines_RemovesTheSelection_AndReturnsItAsAClipboardCommand()
    {
        var s = Press(new TextAreaState(Poem, 0, 3), Shift(ConsoleKey.DownArrow));
        var (next, cmd) = s.Cut();
        Assert.Equal("ha\nbet", ClipboardCmd.TextOf(cmd));
        Assert.Equal(["alpa", "gamma"], next.Lines);
        Assert.Equal((0, 3), (next.CursorRow, next.CursorCol));
    }

    [Fact]
    public void CopyAndCut_WithNoSelection_ReturnNoCommand_AndTheSameState()
    {
        var s = new TextAreaState(Poem, 1, 1);
        var (copied, copyCmd) = s.Copy();
        var (cut, cutCmd) = s.Cut();
        Assert.Same(s, copied);
        Assert.Same(s, cut);
        Assert.Null(copyCmd);
        Assert.Null(cutCmd);
    }

    [Theory]
    [InlineData(ConsoleKey.C)]
    [InlineData(ConsoleKey.X)]
    [InlineData(ConsoleKey.V)]
    public void ClipboardChords_AreNotHandledByHandleKey(ConsoleKey key)
    {
        var s = Press(new TextAreaState(Poem, 0, 1), Shift(ConsoleKey.RightArrow));
        var chord = new KeyMsg(key, (char)(key - ConsoleKey.A + 1), Ctrl: true);
        Assert.Same(s, s.HandleKey(chord));
    }

    [Fact]
    public void SelectionNeverSplitsAnEmoji()
    {
        const string family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        var s = new TextAreaState(["a" + family + "b"], 0, 1).HandleKey(Shift(ConsoleKey.RightArrow));
        Assert.Equal(family, s.SelectedText);
    }

    [Fact]
    public void Constructor_SnapsTheAnchorToAClusterBoundary_AndClampsIt()
    {
        var s = new TextAreaState(["\U0001F39Ex", "ab"], 1, 1, selectionAnchor: (0, 1));
        Assert.Equal((0, 0), s.SelectionAnchor);
        var far = new TextAreaState(Poem, 0, 1, selectionAnchor: (99, 99));
        Assert.Equal((2, 5), far.SelectionAnchor);
    }

    [Fact]
    public void AnchorEqualToCursor_IsNoSelection()
        => Assert.Equal(new TextAreaState(Poem, 1, 1), new TextAreaState(Poem, 1, 1, selectionAnchor: (1, 1)));

    [Fact]
    public void WithExpression_ReclampsTheAnchor()
    {
        var s = new TextAreaState(Poem, 2, 3, selectionAnchor: (2, 0)) with { Lines = ["x"] };
        Assert.Equal((0, 0), s.SelectionAnchor);
        Assert.Equal("x", s.SelectedText);
    }

    [Fact]
    public void AnyKeySequence_LeavesCursorAndAnchorOnClusterBoundaries()
    {
        var keys = new[]
        {
            Key(ConsoleKey.LeftArrow), Key(ConsoleKey.RightArrow), Key(ConsoleKey.UpArrow), Key(ConsoleKey.DownArrow),
            Key(ConsoleKey.Home), Key(ConsoleKey.End),
            Shift(ConsoleKey.LeftArrow), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.UpArrow), Shift(ConsoleKey.DownArrow),
            Shift(ConsoleKey.Home), Shift(ConsoleKey.End), Shift(ConsoleKey.LeftArrow, ctrl: true), Shift(ConsoleKey.RightArrow, ctrl: true),
            Key(ConsoleKey.Backspace), Key(ConsoleKey.Delete), Key(ConsoleKey.Enter), Key(ConsoleKey.W, ctrl: true),
            Char('a'), Char(' '), Char('\u00E9'),
        };
        string[] chunks = ["\U0001F468\u200D\U0001F469", "e\u0301", "\U0001F1E9\U0001F1EA", "x", "\n"];

        var program =
            from text in Gen.Elements(chunks).ListOf()
            from steps in Gen.Choose(0, keys.Length - 1).ListOf()
            select (Text: string.Concat(text), Steps: steps.ToArray());

        Prop.ForAll(Arb.From(program), p =>
        {
            var s = new TextAreaState(p.Text.Split('\n'), 0, 0);
            foreach (var i in p.Steps)
            {
                s = s.HandleKey(keys[i]);
                AssertBoundary(s, s.CursorRow, s.CursorCol);
                if (s.SelectionAnchor is var (r, c))
                {
                    AssertBoundary(s, r, c);
                    Assert.NotEqual((s.CursorRow, s.CursorCol), (r, c));
                }
                Assert.True(s.SelectionStart.CompareTo(s.SelectionEnd) <= 0);
                _ = s.SelectedText; // must not throw for any selection
            }
        }).QuickCheckThrowOnFailure();
    }

    private static void AssertBoundary(TextAreaState s, int row, int col)
    {
        Assert.InRange(row, 0, s.Lines.Count - 1);
        var line = s.Lines[row];
        var boundaries = new HashSet<int> { line.Length };
        foreach (var offset in System.Globalization.StringInfo.ParseCombiningCharacters(line)) boundaries.Add(offset);
        Assert.Contains(col, boundaries);
    }

    // ── Replacing text that is followed by a combining mark ───────────────────

    // Once the selection is gone "\u0301" joins the "a" before it, so the place the selection had
    // is no longer one the cursor may stand on. The new text goes there all the same.
    public static TheoryData<string[], int, int, int, int> BeforeAMark => new()
    {
        { ["a\t\u0301b"], 0, 1, 0, 2 },
        { ["a", "\u0301b"], 0, 1, 1, 0 },
        { ["a!", "mid", "?\t\u0301b"], 0, 1, 2, 2 },
    };

    private static void CheckReplace(
        string[] lines, int r1, int c1, int r2, int c2, Func<TextAreaState, TextAreaState> edit, string text, int row, int col)
    {
        foreach (var before in new[]
        {
            new TextAreaState(lines, r2, c2, 0, (r1, c1)),
            new TextAreaState(lines, r1, c1, 0, (r2, c2)),
        })
        {
            var s = edit(before);

            Assert.Equal(text, s.Text());
            Assert.Equal((row, col), (s.CursorRow, s.CursorCol));
            Assert.False(s.HasSelection);
            if (text == before.Text()) continue; // Enter over a line break: nothing to undo
            Assert.Equal(1, s.UndoDepth);

            var undone = s.Undo();
            Assert.Equal(lines, undone.Lines);
            Assert.Equal((before.CursorRow, before.CursorCol), (undone.CursorRow, undone.CursorCol));
            Assert.Equal(before.SelectionAnchor, undone.SelectionAnchor);
            Assert.Equal(text, undone.Redo().Text());
        }
    }

    [Theory, MemberData(nameof(BeforeAMark))]
    public void TypingOverASelection_BeforeACombiningMark_GoesWhereTheSelectionWas(string[] lines, int r1, int c1, int r2, int c2)
    {
        CheckReplace(lines, r1, c1, r2, c2, s => s.HandleKey(Char('x')), "ax\u0301b", 0, 3);
        Assert.Equal("ax\u0301yb", new TextAreaState(lines, r2, c2, 0, (r1, c1)).HandleKey(Char('x')).HandleKey(Char('y')).Text());
    }

    [Theory, MemberData(nameof(BeforeAMark))]
    public void InsertOverASelection_BeforeACombiningMark_GoesWhereTheSelectionWas(string[] lines, int r1, int c1, int r2, int c2)
    {
        CheckReplace(lines, r1, c1, r2, c2, s => s.Insert("xyz"), "axyz\u0301b", 0, 5);
        CheckReplace(lines, r1, c1, r2, c2, s => s.Insert("x\nyz"), "ax\nyz\u0301b", 1, 3);
        CheckReplace(lines, r1, c1, r2, c2, s => s.InsertTab(4), "a   \u0301b", 0, 5);
    }

    [Theory, MemberData(nameof(BeforeAMark))]
    public void EnterOverASelection_BeforeACombiningMark_SplitsWhereTheSelectionWas(string[] lines, int r1, int c1, int r2, int c2)
        => CheckReplace(lines, r1, c1, r2, c2, s => s.HandleKey(Key(ConsoleKey.Enter)), "a\n\u0301b", 1, 0);

    [Fact]
    public void TypingAnEmojiOverASelection_BeforeACombiningMark_KeepsItsHalvesTogether()
    {
        var s = new TextAreaState(["a", "\u0301b"], 1, 0, 0, (0, 1)).HandleKey(Char('\uD83D')).HandleKey(Char('\uDC4D'));

        Assert.Equal("a\U0001F44D\u0301b", s.Text());
        Assert.Equal(4, s.CursorCol);
    }

    [Fact]
    public void InsertOverASelectionInOneLine_InADocumentOverMaxLines_CutsNothing()
    {
        var s = new TextAreaState(["abc", "d", "e"], 0, 2, 2, (0, 1));

        Assert.Equal("aXc\nd\ne", s.Insert("X").Text());
        Assert.Equal("aXc\nd\ne", s.HandleKey(Char('X')).Text());
    }
}
