using ConsoleForge.Core;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// <see cref="TextInputState"/> is the editing logic every input shares, so these cover
/// the rules themselves rather than any one widget's use of them.
/// </summary>
public class TextInputStateTests
{
    private static KeyMsg Key(ConsoleKey key, char? ch = null, bool ctrl = false, bool alt = false)
        => new(key, ch, Shift: false, Alt: alt, Ctrl: ctrl);

    private static KeyMsg Char(char c) => new(ConsoleKey.NoName, c);

    private static TextInputState Type(TextInputState state, string text)
    {
        foreach (var c in text) state = state.HandleKey(Char(c));
        return state;
    }

    // ── Construction and normalisation ────────────────────────────────────────

    [Fact]
    public void DefaultState_IsEmpty_WithCursorAtZero()
    {
        var s = new TextInputState();
        Assert.Equal("", s.Value);
        Assert.Equal(0, s.Cursor);
        Assert.True(s.IsEmpty);
    }

    [Fact]
    public void Cursor_DefaultsToEndOfText()
        => Assert.Equal(5, new TextInputState("hello").Cursor);

    [Theory]
    [InlineData(-4, 0)]
    [InlineData(99, 5)]
    public void Cursor_IsClampedIntoRange(int given, int expected)
        => Assert.Equal(expected, new TextInputState("hello", given).Cursor);

    [Fact]
    public void Cursor_SnapsOutOfTheMiddleOfASurrogatePair()
    {
        // "🎞" is two UTF-16 code units; index 1 is inside it.
        var s = new TextInputState("🎞x", 1);
        Assert.Equal(0, s.Cursor);
    }

    [Fact]
    public void WithExpression_RenormalisesTheCursor()
    {
        var s = new TextInputState("hello world") with { Value = "hi" };
        Assert.Equal("hi", s.Value);
        Assert.Equal(2, s.Cursor); // was 11, clamped to the new length
    }

    [Fact]
    public void NullValue_IsTreatedAsEmpty()
        => Assert.Equal("", new TextInputState(null!).Value);

    // ── Insertion ─────────────────────────────────────────────────────────────

    [Fact]
    public void TypingAppends_AndAdvancesTheCursor()
    {
        var s = Type(new TextInputState(), "abc");
        Assert.Equal("abc", s.Value);
        Assert.Equal(3, s.Cursor);
    }

    [Fact]
    public void TypingInsertsAtTheCursor_NotAtTheEnd()
    {
        var s = Type(new TextInputState("ac", 1), "b");
        Assert.Equal("abc", s.Value);
        Assert.Equal(2, s.Cursor);
    }

    [Fact]
    public void ControlCharacters_AreNotInserted()
    {
        var s = new TextInputState("ab").HandleKey(Char('\t'));
        Assert.Equal("ab", s.Value);
    }

    [Fact]
    public void AltChordedKeys_AreNotInserted()
    {
        // Alt+B is a shortcut in most shells; it must not type a "b".
        var s = new TextInputState("a").HandleKey(Key(ConsoleKey.B, 'b', alt: true));
        Assert.Equal("a", s.Value);
    }

    [Fact]
    public void Insert_PastesAWholeBlock()
    {
        var s = new TextInputState("ad", 1).Insert("bc");
        Assert.Equal("abcd", s.Value);
        Assert.Equal(3, s.Cursor);
    }

    // ── Cursor movement ───────────────────────────────────────────────────────

    [Fact]
    public void ArrowsMoveOneCharacter_AndStopAtTheEnds()
    {
        var s = new TextInputState("ab", 0);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.LeftArrow)).Cursor);
        Assert.Equal(1, s.HandleKey(Key(ConsoleKey.RightArrow)).Cursor);

        var end = new TextInputState("ab", 2);
        Assert.Equal(2, end.HandleKey(Key(ConsoleKey.RightArrow)).Cursor);
    }

    [Fact]
    public void ArrowsStepOverAWholeEmoji_NotHalfOfIt()
    {
        var s = new TextInputState("🎞ab", 0);
        int afterRight = s.HandleKey(Key(ConsoleKey.RightArrow)).Cursor;
        Assert.Equal(2, afterRight); // past both code units

        var back = new TextInputState("🎞ab", 2).HandleKey(Key(ConsoleKey.LeftArrow));
        Assert.Equal(0, back.Cursor);
    }

    [Fact]
    public void ArrowsStepOverACombiningMark_AsOneUnit()
    {
        // "e" + U+0301 COMBINING ACUTE ACCENT renders as one glyph.
        var s = new TextInputState("e\u0301x", 0);
        Assert.Equal(2, s.HandleKey(Key(ConsoleKey.RightArrow)).Cursor);
    }

    [Fact]
    public void HomeAndEnd_JumpToTheEdges()
    {
        var s = new TextInputState("hello", 3);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.Home)).Cursor);
        Assert.Equal(5, s.HandleKey(Key(ConsoleKey.End)).Cursor);
    }

    [Fact]
    public void CtrlAAndCtrlE_JumpToTheEdges()
    {
        var s = new TextInputState("hello", 3);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.A, '\u0001', ctrl: true)).Cursor);
        Assert.Equal(5, s.HandleKey(Key(ConsoleKey.E, '\u0005', ctrl: true)).Cursor);
    }

    [Fact]
    public void CtrlArrows_MoveByWord()
    {
        var s = new TextInputState("one two three", 13);
        var back = s.HandleKey(Key(ConsoleKey.LeftArrow, ctrl: true));
        Assert.Equal(8, back.Cursor); // start of "three"

        var start = new TextInputState("one two three", 0);
        Assert.Equal(4, start.HandleKey(Key(ConsoleKey.RightArrow, ctrl: true)).Cursor);
    }

    // ── Deletion ──────────────────────────────────────────────────────────────

    [Fact]
    public void BackspaceRemovesTheCharacterBeforeTheCursor()
    {
        var s = new TextInputState("abc", 2).HandleKey(Key(ConsoleKey.Backspace));
        Assert.Equal("ac", s.Value);
        Assert.Equal(1, s.Cursor);
    }

    [Fact]
    public void BackspaceRemovesAWholeEmoji()
    {
        var s = new TextInputState("a🎞").HandleKey(Key(ConsoleKey.Backspace));
        Assert.Equal("a", s.Value); // not a stranded lone surrogate
    }

    [Fact]
    public void DeleteRemovesTheCharacterAfterTheCursor()
    {
        var s = new TextInputState("abc", 1).HandleKey(Key(ConsoleKey.Delete));
        Assert.Equal("ac", s.Value);
        Assert.Equal(1, s.Cursor);
    }

    [Fact]
    public void CtrlWDeletesTheWordBeforeTheCursor()
    {
        var s = new TextInputState("one two three").HandleKey(Key(ConsoleKey.W, '\u0017', ctrl: true));
        Assert.Equal("one two ", s.Value);
        Assert.Equal(8, s.Cursor);
    }

    [Fact]
    public void CtrlUDeletesToTheStart_CtrlKToTheEnd()
    {
        var s = new TextInputState("one two", 4);
        Assert.Equal("two", s.HandleKey(Key(ConsoleKey.U, '\u0015', ctrl: true)).Value);
        Assert.Equal("one ", s.HandleKey(Key(ConsoleKey.K, '\u000B', ctrl: true)).Value);
    }

    [Fact]
    public void CtrlUPutsTheCursorAtTheStart()
    {
        var s = new TextInputState("one two", 4).HandleKey(Key(ConsoleKey.U, '\u0015', ctrl: true));
        Assert.Equal(0, s.Cursor);
    }

    [Fact]
    public void Clear_EmptiesEverything()
    {
        var s = new TextInputState("hello").Clear();
        Assert.Equal("", s.Value);
        Assert.Equal(0, s.Cursor);
    }

    // ── No-ops ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ConsoleKey.Backspace)]
    [InlineData(ConsoleKey.LeftArrow)]
    [InlineData(ConsoleKey.Home)]
    public void KeysThatChangeNothingAtTheStart_ReturnTheSameInstance(ConsoleKey key)
    {
        var s = new TextInputState("abc", 0);
        Assert.Same(s, s.HandleKey(Key(key)));
    }

    [Fact]
    public void KillToEdge_AtThatEdge_ReturnsTheSameInstance()
    {
        var atStart = new TextInputState("abc", 0);
        Assert.Same(atStart, atStart.HandleKey(Key(ConsoleKey.U, '\u0015', ctrl: true)));

        var atEnd = new TextInputState("abc");
        Assert.Same(atEnd, atEnd.HandleKey(Key(ConsoleKey.K, '\u000B', ctrl: true)));
    }

    [Fact]
    public void UnhandledKeys_ReturnTheSameInstance()
    {
        var s = new TextInputState("abc", 1);
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.F5)));
    }

    [Fact]
    public void DeleteAtTheEnd_ReturnsTheSameInstance()
    {
        var s = new TextInputState("abc");
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.Delete)));
    }

    // ── Value semantics ───────────────────────────────────────────────────────

    [Fact]
    public void StatesWithTheSameTextAndCursor_AreEqual()
        => Assert.Equal(new TextInputState("abc", 1), new TextInputState("abc", 1));

    [Fact]
    public void StatesDifferingOnlyByCursor_AreNotEqual()
        => Assert.NotEqual(new TextInputState("abc", 1), new TextInputState("abc", 2));

    [Fact]
    public void EditingDoesNotMutateThePreviousState()
    {
        var before = new TextInputState("abc", 3);
        _ = before.HandleKey(Key(ConsoleKey.Backspace));
        Assert.Equal("abc", before.Value);
        Assert.Equal(3, before.Cursor);
    }

    // ── Selection ─────────────────────────────────────────────────────────────

    private static KeyMsg Shift(ConsoleKey key, bool ctrl = false) => new(key, null, Shift: true, Ctrl: ctrl);

    private static TextInputState Press(TextInputState s, params KeyMsg[] keys)
    {
        foreach (var k in keys) s = s.HandleKey(k);
        return s;
    }

    [Fact]
    public void NewState_HasNoSelection()
    {
        var s = new TextInputState("hello");
        Assert.False(s.HasSelection);
        Assert.Null(s.SelectionAnchor);
        Assert.Equal("", s.SelectedText);
        Assert.Equal(5, s.SelectionStart);
        Assert.Equal(5, s.SelectionEnd);
    }

    [Fact]
    public void ShiftRight_ExtendsFromTheOldCursor()
    {
        var s = Press(new TextInputState("hello", 1), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.RightArrow));
        Assert.Equal(1, s.SelectionAnchor);
        Assert.Equal(3, s.Cursor);
        Assert.Equal("el", s.SelectedText);
    }

    [Fact]
    public void ShiftLeft_SelectsBackwards()
    {
        var s = Press(new TextInputState("hello", 3), Shift(ConsoleKey.LeftArrow), Shift(ConsoleKey.LeftArrow));
        Assert.Equal((1, 3), (s.SelectionStart, s.SelectionEnd));
        Assert.Equal("el", s.SelectedText);
        Assert.Equal(1, s.Cursor);
    }

    [Fact]
    public void ShiftingBackOverTheAnchor_FlipsTheSelection()
    {
        var s = Press(new TextInputState("hello", 2), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.LeftArrow), Shift(ConsoleKey.LeftArrow));
        Assert.Equal("e", s.SelectedText);
        Assert.Equal(2, s.SelectionAnchor);
    }

    [Fact]
    public void ShiftingBackToTheAnchor_SelectsNothing_AndEqualsAPlainState()
    {
        var s = Press(new TextInputState("hello", 2), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.LeftArrow));
        Assert.False(s.HasSelection);
        Assert.Equal(new TextInputState("hello", 2), s);
    }

    [Fact]
    public void ShiftHomeAndEnd_SelectToTheEdges()
    {
        Assert.Equal("hel", new TextInputState("hello", 3).HandleKey(Shift(ConsoleKey.Home)).SelectedText);
        Assert.Equal("lo", new TextInputState("hello", 3).HandleKey(Shift(ConsoleKey.End)).SelectedText);
    }

    [Fact]
    public void CtrlShiftArrows_SelectByWord()
    {
        var s = new TextInputState("one two three", 4);
        Assert.Equal("two ", s.HandleKey(Shift(ConsoleKey.RightArrow, ctrl: true)).SelectedText);
        Assert.Equal("one ", s.HandleKey(Shift(ConsoleKey.LeftArrow, ctrl: true)).SelectedText);
    }

    [Theory]
    [InlineData(ConsoleKey.LeftArrow)]
    [InlineData(ConsoleKey.RightArrow)]
    [InlineData(ConsoleKey.Home)]
    [InlineData(ConsoleKey.End)]
    public void PlainMovement_CollapsesTheSelection(ConsoleKey key)
    {
        var selected = new TextInputState("hello", 1).HandleKey(Shift(ConsoleKey.RightArrow));
        Assert.True(selected.HasSelection);
        Assert.False(selected.HandleKey(Key(key)).HasSelection);
    }

    [Fact]
    public void PlainMovement_AtAnEdge_StillCollapses()
    {
        var selected = new TextInputState("hi", 1).HandleKey(Shift(ConsoleKey.RightArrow)); // cursor 2, at the end
        var next = selected.HandleKey(Key(ConsoleKey.End));
        Assert.False(next.HasSelection);
        Assert.Equal(2, next.Cursor);
    }

    [Fact]
    public void ShiftAtTheEdge_ChangesNothing_AndReturnsTheSameInstance()
    {
        var s = new TextInputState("hi");
        Assert.Same(s, s.HandleKey(Shift(ConsoleKey.RightArrow)));
    }

    [Fact]
    public void Typing_ReplacesTheSelection()
    {
        var s = Press(new TextInputState("hello", 1), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.RightArrow), Char('X'));
        Assert.Equal("hXlo", s.Value);
        Assert.Equal(2, s.Cursor);
        Assert.False(s.HasSelection);
    }

    [Theory]
    [InlineData(ConsoleKey.Backspace, false)]
    [InlineData(ConsoleKey.Delete, false)]
    [InlineData(ConsoleKey.Backspace, true)]
    [InlineData(ConsoleKey.Delete, true)]
    [InlineData(ConsoleKey.W, true)]
    public void DeletionKeys_RemoveOnlyTheSelection(ConsoleKey key, bool ctrl)
    {
        var s = Press(new TextInputState("hello", 4), Shift(ConsoleKey.LeftArrow), Shift(ConsoleKey.LeftArrow));
        var next = s.HandleKey(Key(key, ctrl: ctrl));
        Assert.Equal("heo", next.Value);
        Assert.Equal(2, next.Cursor);
        Assert.False(next.HasSelection);
    }

    [Fact]
    public void Insert_ReplacesTheSelection_AsPasteDoes()
    {
        var s = new TextInputState("hello world", 0).HandleKey(Shift(ConsoleKey.End));
        var next = s.Insert("bye");
        Assert.Equal("bye", next.Value);
        Assert.Equal(3, next.Cursor);
    }

    [Fact]
    public void Insert_EmptyText_KeepsTheSelection()
    {
        var s = new TextInputState("hello", 0).HandleKey(Shift(ConsoleKey.End));
        Assert.Same(s, s.Insert(""));
    }

    [Fact]
    public void SelectAll_SelectsEverything_CursorAtTheEnd()
    {
        var s = new TextInputState("hello", 2).SelectAll();
        Assert.Equal("hello", s.SelectedText);
        Assert.Equal(5, s.Cursor);
        Assert.Equal(0, s.SelectionAnchor);
    }

    [Fact]
    public void SelectAll_OnEmptyText_IsANoOp()
    {
        var s = new TextInputState();
        Assert.Same(s, s.SelectAll());
    }

    [Fact]
    public void SelectAll_WhenAlreadyAll_ReturnsTheSameInstance()
    {
        var s = new TextInputState("hello").SelectAll();
        Assert.Same(s, s.SelectAll());
    }

    [Fact]
    public void Copy_ReturnsTheSelectionAsAClipboardCommand_AndKeepsTheState()
    {
        var s = new TextInputState("hello", 1).HandleKey(Shift(ConsoleKey.RightArrow)).HandleKey(Shift(ConsoleKey.RightArrow));
        var (next, cmd) = s.Copy();
        Assert.Same(s, next);
        Assert.Equal("el", ClipboardCmd.TextOf(cmd));
    }

    [Fact]
    public void Cut_RemovesTheSelection_AndReturnsItAsAClipboardCommand()
    {
        var s = new TextInputState("hello", 1).HandleKey(Shift(ConsoleKey.RightArrow)).HandleKey(Shift(ConsoleKey.RightArrow));
        var (next, cmd) = s.Cut();
        Assert.Equal("hlo", next.Value);
        Assert.Equal(1, next.Cursor);
        Assert.False(next.HasSelection);
        Assert.Equal("el", ClipboardCmd.TextOf(cmd));
    }

    [Fact]
    public void CopyAndCut_WithNoSelection_ReturnNoCommand_AndTheSameState()
    {
        var s = new TextInputState("hello", 2);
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
        var s = new TextInputState("hello", 1).HandleKey(Shift(ConsoleKey.RightArrow));
        var chord = new KeyMsg(key, (char)(key - ConsoleKey.A + 1), Ctrl: true);
        Assert.Same(s, s.HandleKey(chord));
    }

    [Fact]
    public void SelectionNeverSplitsAnEmoji()
    {
        // Family emoji: one cluster of 11 UTF-16 units.
        const string family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        var s = new TextInputState("a" + family + "b", 1).HandleKey(Shift(ConsoleKey.RightArrow));
        Assert.Equal(family, s.SelectedText);
        Assert.Equal(1 + family.Length, s.Cursor);
    }

    [Fact]
    public void Constructor_SnapsAnAnchorOutOfTheMiddleOfACluster()
    {
        var s = new TextInputState("\U0001F39Ex", cursor: 2, anchor: 1);
        Assert.Equal(0, s.SelectionAnchor);
        Assert.Equal("\U0001F39E", s.SelectedText);
    }

    [Fact]
    public void WithExpression_ClampsTheAnchorToTheNewText()
    {
        var s = (new TextInputState("hello world", 11, anchor: 6)) with { Value = "hello" };
        Assert.Equal(5, s.Cursor);
        Assert.False(s.HasSelection);
    }

    [Fact]
    public void AnchorEqualToCursor_IsNoSelection()
        => Assert.Equal(new TextInputState("abc", 1), new TextInputState("abc", 1, anchor: 1));

    [Fact]
    public void StatesDifferingOnlyByAnchor_AreNotEqual()
        => Assert.NotEqual(new TextInputState("abc", 2, anchor: 0), new TextInputState("abc", 2, anchor: 1));

    [Fact]
    public void CtrlU_WithASelection_StillKillsToTheStart_AndDropsTheSelection()
    {
        var s = new TextInputState("hello", 3).HandleKey(Shift(ConsoleKey.RightArrow));
        var next = s.HandleKey(Key(ConsoleKey.U, ctrl: true));
        Assert.Equal("o", next.Value);
        Assert.False(next.HasSelection);
    }

    [Fact]
    public void AnyKeySequence_LeavesCursorAndAnchorOnClusterBoundaries()
    {
        var keys = new[]
        {
            Key(ConsoleKey.LeftArrow), Key(ConsoleKey.RightArrow), Key(ConsoleKey.Home), Key(ConsoleKey.End),
            Shift(ConsoleKey.LeftArrow), Shift(ConsoleKey.RightArrow), Shift(ConsoleKey.Home), Shift(ConsoleKey.End),
            Shift(ConsoleKey.LeftArrow, ctrl: true), Shift(ConsoleKey.RightArrow, ctrl: true),
            Key(ConsoleKey.Backspace), Key(ConsoleKey.Delete), Key(ConsoleKey.W, ctrl: true),
            Char('a'), Char(' '), Char('\u00E9'),
        };
        string[] chunks = ["\U0001F468\u200D\U0001F469", "e\u0301", "\U0001F1E9\U0001F1EA", "x"];

        var program =
            from text in Gen.Elements(chunks).ListOf()
            from steps in Gen.Choose(0, keys.Length - 1).ListOf()
            select (Text: string.Concat(text), Steps: steps.ToArray());

        Prop.ForAll(Arb.From(program), p =>
        {
            var s = new TextInputState(p.Text, 0);
            foreach (var i in p.Steps)
            {
                s = s.HandleKey(keys[i]);
                AssertBoundary(s.Value, s.Cursor);
                if (s.SelectionAnchor is int a) { AssertBoundary(s.Value, a); Assert.NotEqual(s.Cursor, a); }
                Assert.InRange(s.SelectionStart, 0, s.Value.Length);
                Assert.InRange(s.SelectionEnd, s.SelectionStart, s.Value.Length);
            }
        }).QuickCheckThrowOnFailure();
    }

    private static void AssertBoundary(string text, int index)
    {
        Assert.InRange(index, 0, text.Length);
        var boundaries = new HashSet<int> { text.Length };
        foreach (var offset in System.Globalization.StringInfo.ParseCombiningCharacters(text)) boundaries.Add(offset);
        Assert.Contains(index, boundaries);
    }

    // ── Replacing text that is followed by a combining mark ───────────────────

    // Without the tab, "\u0301" joins the "a" before it, so the place the selection had is no
    // longer one the cursor may stand on. The new text goes there all the same.

    [Fact]
    public void TypingOverASelection_BeforeACombiningMark_GoesWhereTheSelectionWas()
    {
        var before = new TextInputState("a\t\u0301b", 2, 1);
        var s = before.HandleKey(Char('x'));

        Assert.Equal("ax\u0301b", s.Value);
        Assert.Equal(3, s.Cursor);
        Assert.Equal("ax\u0301yb", s.HandleKey(Char('y')).Value);
        Assert.Equal(before, s.Undo());
        Assert.Equal(s, s.Undo().Redo());
    }

    [Fact]
    public void InsertOverASelection_BeforeACombiningMark_PutsTheCursorAfterTheText()
    {
        var before = new TextInputState("a\t\u0301b", 1, 2); // the selection made backwards
        var s = before.Insert("xyz");

        Assert.Equal("axyz\u0301b", s.Value);
        Assert.Equal(5, s.Cursor);
        Assert.Equal(before, s.Undo());
    }

    [Fact]
    public void TypingBeforeALeadingCombiningMark_KeepsTheOrderTyped()
    {
        var s = new TextInputState("\u0301b", 0).HandleKey(Char('x')).HandleKey(Char('y'));

        Assert.Equal("x\u0301yb", s.Value);
        Assert.Equal(3, s.Cursor);
    }

    [Fact]
    public void TypingAnEmojiOverASelection_BeforeACombiningMark_KeepsItsHalvesTogether()
    {
        // A terminal without the Kitty protocol delivers an emoji as two keys.
        var s = new TextInputState("a\t\u0301b", 2, 1).HandleKey(Char('\uD83D')).HandleKey(Char('\uDC4D'));

        Assert.Equal("a\U0001F44D\u0301b", s.Value);
        Assert.Equal(4, s.Cursor);
    }
}
