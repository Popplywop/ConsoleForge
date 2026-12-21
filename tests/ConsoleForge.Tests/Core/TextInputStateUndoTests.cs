using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

/// <summary>Undo and redo in <see cref="TextInputState"/>: what a step is, when a run ends, and what resets history.</summary>
public class TextInputStateUndoTests
{
    private static KeyMsg Key(ConsoleKey key, bool ctrl = false, bool shift = false) => new(key, null, Shift: shift, Ctrl: ctrl);
    private static KeyMsg Char(char c) => new(ConsoleKey.NoName, c);
    private static readonly KeyMsg CtrlZ = new(ConsoleKey.Z, '\x1a', Ctrl: true);
    private static readonly KeyMsg CtrlY = new(ConsoleKey.Y, '\x19', Ctrl: true);
    private static readonly KeyMsg CtrlShiftZ = new(ConsoleKey.Z, 'Z', Shift: true, Ctrl: true);

    private static TextInputState Type(TextInputState s, string text)
    {
        foreach (var c in text) s = s.HandleKey(Char(c));
        return s;
    }

    // ── Coalescing ────────────────────────────────────────────────────────────

    [Fact]
    public void TypedRun_IsOneStep()
    {
        var s = Type(new TextInputState(), "hello");
        Assert.Equal(1, s.UndoDepth);

        var undone = s.HandleKey(CtrlZ);
        Assert.Equal("", undone.Value);
        Assert.Equal(0, undone.Cursor);
        Assert.False(undone.CanUndo);
        Assert.True(undone.CanRedo);
    }

    [Fact]
    public void CursorMove_EndsTheRun()
    {
        var s = Type(new TextInputState(), "ab");
        s = s.HandleKey(Key(ConsoleKey.LeftArrow)).HandleKey(Key(ConsoleKey.RightArrow));
        s = Type(s, "cd");

        Assert.Equal(2, s.UndoDepth);
        var undone = s.Undo();
        Assert.Equal("ab", undone.Value);
        Assert.Equal(2, undone.Cursor);
    }

    [Fact]
    public void BackspaceRun_IsOneStep_AndRestoresTheCursor()
    {
        var s = new TextInputState("hello");
        s = s.HandleKey(Key(ConsoleKey.Backspace)).HandleKey(Key(ConsoleKey.Backspace)).HandleKey(Key(ConsoleKey.Backspace));
        Assert.Equal("he", s.Value);
        Assert.Equal(1, s.UndoDepth);

        var undone = s.Undo();
        Assert.Equal("hello", undone.Value);
        Assert.Equal(5, undone.Cursor);
        Assert.Equal("he", undone.Redo().Value);
    }

    [Fact]
    public void DeleteRun_IsOneStep_AndRestoresTheCursor()
    {
        var s = new TextInputState("hello", 1);
        s = s.HandleKey(Key(ConsoleKey.Delete)).HandleKey(Key(ConsoleKey.Delete));
        Assert.Equal("hlo", s.Value);
        Assert.Equal(1, s.UndoDepth);

        var undone = s.Undo();
        Assert.Equal("hello", undone.Value);
        Assert.Equal(1, undone.Cursor);
    }

    [Fact]
    public void ChangeOfKind_EndsTheRun()
    {
        var s = Type(new TextInputState(), "abc");
        s = s.HandleKey(Key(ConsoleKey.Backspace));
        s = Type(s, "d");
        Assert.Equal(3, s.UndoDepth);
    }

    [Fact]
    public void Paste_IsItsOwnStep_AndTypingAfterItStartsAnother()
    {
        var s = Type(new TextInputState(), "ab").Insert("XYZ");
        s = Type(s, "cd");
        Assert.Equal(3, s.UndoDepth);
        Assert.Equal("abXYZ", s.Undo().Value);
    }

    [Fact]
    public void PasteAfterTyping_DoesNotJoinTheTypedRun()
    {
        var s = Type(new TextInputState(), "ab").Insert("c");
        Assert.Equal(2, s.UndoDepth);
    }

    [Fact]
    public void TypingOverASelection_IsOneStep_AndUndoRestoresTheSelection()
    {
        var s = new TextInputState("hello world", 11, 6); // "world" selected
        var typed = s.HandleKey(Char('X'));
        Assert.Equal("hello X", typed.Value);

        var undone = typed.Undo();
        Assert.Equal("hello world", undone.Value);
        Assert.Equal(11, undone.Cursor);
        Assert.Equal(6, undone.SelectionAnchor);
    }

    [Fact]
    public void Cut_IsAStep()
    {
        var (cut, _) = new TextInputState("hello", 5, 2).Cut();
        Assert.Equal("he", cut.Value);
        Assert.Equal("hello", cut.Undo().Value);
        Assert.Equal(2, cut.Undo().SelectionAnchor);
    }

    [Fact]
    public void RepeatedText_StillRestoresTheRightCursor()
    {
        // "aab" typing 'a' at index 1 is ambiguous as a diff; the step must still begin at the cursor.
        var s = new TextInputState("aab", 1).HandleKey(Char('a'));
        Assert.Equal("aaab", s.Value);
        var undone = s.Undo();
        Assert.Equal("aab", undone.Value);
        Assert.Equal(1, undone.Cursor);
    }

    // ── Redo ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Redo_Keys_CtrlY_AndCtrlShiftZ()
    {
        var s = Type(new TextInputState(), "abc").Undo();
        Assert.Equal("abc", s.HandleKey(CtrlY).Value);
        Assert.Equal("abc", s.HandleKey(CtrlShiftZ).Value);
        Assert.Equal(3, s.Redo().Cursor);
    }

    [Fact]
    public void EditAfterUndo_ClearsRedo()
    {
        var s = Type(new TextInputState(), "abc").Undo();
        Assert.True(s.CanRedo);
        s = s.HandleKey(Char('z'));
        Assert.False(s.CanRedo);
        Assert.Equal(s, s.Redo());
    }

    [Fact]
    public void NothingToUndoOrRedo_ReturnsTheSameInstance()
    {
        var s = new TextInputState("abc");
        Assert.Same(s, s.Undo());
        Assert.Same(s, s.Redo());
        Assert.Same(s, s.HandleKey(CtrlZ));
        Assert.Same(s, s.ClearHistory());
    }

    [Fact]
    public void AltCtrlZ_IsNotUndo()
    {
        var s = Type(new TextInputState(), "a");
        Assert.Same(s, s.HandleKey(new KeyMsg(ConsoleKey.Z, null, Alt: true, Ctrl: true)));
    }

    // ── Bounds, resets, equality ──────────────────────────────────────────────

    [Fact]
    public void MaxUndo_DropsTheOldestSteps()
    {
        var s = new TextInputState { MaxUndo = 3 };
        for (int i = 0; i < 10; i++) s = s.Insert(i.ToString());

        Assert.Equal(3, s.UndoDepth);
        while (s.CanUndo) s = s.Undo();
        Assert.Equal("0123456", s.Value);
    }

    [Fact]
    public void MaxUndo_Lowered_TrimsExistingHistory()
    {
        var s = new TextInputState();
        for (int i = 0; i < 10; i++) s = s.Insert("x");
        Assert.Equal(10, s.UndoDepth);
        Assert.Equal(4, (s with { MaxUndo = 4 }).UndoDepth);
        Assert.Equal(0, (s with { MaxUndo = 0 }).UndoDepth);
    }

    [Fact]
    public void MaxUndoZero_RecordsNothing()
    {
        var s = Type(new TextInputState { MaxUndo = 0 }, "abc");
        Assert.False(s.CanUndo);
        Assert.Equal(0, s.MaxUndo);
        Assert.Same(s, s.HandleKey(CtrlZ));
    }

    [Fact]
    public void MaxUndo_Survives_ClearAndEdits()
    {
        var s = new TextInputState { MaxUndo = 7 }.Insert("a").Clear();
        Assert.Equal(7, s.MaxUndo);
        Assert.Equal(7, Type(s, "x").MaxUndo);
    }

    [Fact]
    public void ReplacingValue_ClearsHistory()
    {
        var s = Type(new TextInputState(), "abc");
        var loaded = s with { Value = "loaded" };
        Assert.False(loaded.CanUndo);
        Assert.False(loaded.CanRedo);
        Assert.Equal("loaded", loaded.Value);
    }

    [Fact]
    public void ChangingTheCursor_KeepsHistory()
    {
        var s = Type(new TextInputState(), "abc") with { Cursor = 0 };
        Assert.True(s.CanUndo);
    }

    [Fact]
    public void CursorSetByWith_AwayFromTheRun_DoesNotJoinIt()
    {
        var s = Type(new TextInputState(), "abc");
        Assert.Equal(2, Type(s with { Cursor = 1 }, "d").UndoDepth);
        Assert.Equal(1, Type(s with { Cursor = 3 }, "d").UndoDepth); // still at the end of the run
    }

    [Fact]
    public void Clear_DropsHistory_NotAnUndoStep()
    {
        var s = Type(new TextInputState(), "abc").Clear();
        Assert.False(s.CanUndo);
        Assert.Equal("", s.Value);
    }

    [Fact]
    public void ClearHistory_KeepsText()
    {
        var s = Type(new TextInputState(), "abc").Undo().ClearHistory();
        Assert.False(s.CanUndo);
        Assert.False(s.CanRedo);
        Assert.Equal("", s.Value);
    }

    [Fact]
    public void Equality_IgnoresHistory()
    {
        var typed = Type(new TextInputState(), "abc");
        var loaded = new TextInputState("abc");
        Assert.Equal(loaded, typed);
        Assert.Equal(loaded.GetHashCode(), typed.GetHashCode());
        Assert.Equal(loaded, typed with { MaxUndo = 5 });
    }

    [Fact]
    public void OldStates_AreNotDisturbed_ByLaterEdits()
    {
        var a = Type(new TextInputState(), "abc");
        var b = a.Undo();
        var c = a.HandleKey(Char('d'));
        Assert.Equal("abc", a.Value);
        Assert.Equal(1, a.UndoDepth);
        Assert.Equal("", b.Value);
        Assert.Equal("abcd", c.Value);
    }

    [Fact]
    public void Emoji_UndoesWholeCluster()
    {
        var s = new TextInputState("a").Insert("\U0001F468‍\U0001F469");
        Assert.Equal("a", s.Undo().Value);
        Assert.Equal(1, s.Undo().Cursor);
    }

    [Fact]
    public void Widget_Update_HasNoHistory_AndIgnoresCtrlZ()
    {
        var typed = (TextInput)new TextInput(new TextInputState("abc")).Update(Char('d')).Next;
        var after = typed.Update(CtrlZ).Next;
        Assert.Same(typed, after);
        Assert.Equal("abcd", typed.Value);
    }

    // ── Properties ────────────────────────────────────────────────────────────

    private static readonly KeyMsg[] Keys =
    [
        Key(ConsoleKey.LeftArrow), Key(ConsoleKey.RightArrow), Key(ConsoleKey.Home), Key(ConsoleKey.End),
        Key(ConsoleKey.LeftArrow, shift: true), Key(ConsoleKey.End, shift: true), Key(ConsoleKey.Home, shift: true),
        Key(ConsoleKey.Backspace), Key(ConsoleKey.Delete), Key(ConsoleKey.W, ctrl: true), Key(ConsoleKey.U, ctrl: true),
        Key(ConsoleKey.K, ctrl: true), Key(ConsoleKey.Delete, ctrl: true),
        Char('a'), Char('b'), Char(' '), Char('é'),
    ];

    private static Gen<(string Text, int[] Steps)> Program() =>
        from text in Gen.Elements("", "hello world", "aab", "x\U0001F468‍\U0001F469y").Select(t => t)
        from steps in Gen.Choose(0, Keys.Length - 1).ListOf()
        select (text, steps.ToArray());

    [Fact]
    public void UndoingEverything_RestoresTheOriginalText_AndRedoingEverythingTheFinalState()
    {
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var start = new TextInputState(p.Text, 0) { MaxUndo = 10_000 };
            var s = start;
            bool lastEdited = false;
            foreach (var i in p.Steps)
            {
                var next = s.HandleKey(Keys[i]);
                lastEdited = next.Value != s.Value;
                s = next;
            }

            var back = s;
            while (back.CanUndo) back = back.Undo();
            Assert.Equal(p.Text, back.Value);

            var forth = back;
            while (forth.CanRedo) forth = forth.Redo();
            Assert.Equal(s.Value, forth.Value);
            // Redo restores where the last edit left the cursor, so a move after it is not part of the round trip.
            if (lastEdited || !s.CanUndo)
            {
                Assert.Equal(s.Cursor, forth.Cursor);
                Assert.Equal(s.SelectionAnchor, forth.SelectionAnchor);
            }
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void UndoThenRedo_IsIdentity_AtEveryPoint()
    {
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var s = new TextInputState(p.Text, 0);
            foreach (var i in p.Steps)
            {
                var next = s.HandleKey(Keys[i]);
                bool edited = next.Value != s.Value;
                s = next;
                if (!s.CanUndo) continue;
                var round = s.Undo().Redo();
                Assert.Equal(s.Value, round.Value);
                if (!edited) continue; // a move after the last edit is not restored by redo
                Assert.Equal(s.Cursor, round.Cursor);
                Assert.Equal(s.SelectionAnchor, round.SelectionAnchor);
            }
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void EachUndo_ReturnsATextTheStateHadBefore()
    {
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var s = new TextInputState(p.Text, 0) { MaxUndo = 10_000 };
            var seen = new HashSet<string> { p.Text };
            foreach (var i in p.Steps) { s = s.HandleKey(Keys[i]); seen.Add(s.Value); }
            while (s.CanUndo) { s = s.Undo(); Assert.Contains(s.Value, seen); }
        }).QuickCheckThrowOnFailure();
    }
}
