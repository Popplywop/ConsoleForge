using ConsoleForge.Core;
using ConsoleForge.Widgets;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

/// <summary>Undo and redo in <see cref="TextAreaState"/>: steps across lines, runs, and what resets history.</summary>
public class TextAreaStateUndoTests
{
    private static KeyMsg Key(ConsoleKey key, bool ctrl = false, bool shift = false) => new(key, null, Shift: shift, Ctrl: ctrl);
    private static KeyMsg Char(char c) => new(ConsoleKey.NoName, c);
    private static readonly KeyMsg Enter = new(ConsoleKey.Enter, '\r');
    private static readonly KeyMsg CtrlZ = new(ConsoleKey.Z, '\x1a', Ctrl: true);
    private static readonly KeyMsg CtrlY = new(ConsoleKey.Y, '\x19', Ctrl: true);
    private static readonly KeyMsg CtrlShiftZ = new(ConsoleKey.Z, 'Z', Shift: true, Ctrl: true);

    private static TextAreaState Type(TextAreaState s, string text)
    {
        foreach (var c in text) s = s.HandleKey(c == '\n' ? Enter : Char(c));
        return s;
    }

    private static TextAreaState Doc(params string[] lines) => new(lines);

    // ── Coalescing ────────────────────────────────────────────────────────────

    [Fact]
    public void TypedRun_IsOneStep_AndUndoRestoresTextAndCursor()
    {
        var s = Type(Doc("one", "two") with { CursorRow = 1, CursorCol = 1 }, "xyz");
        Assert.Equal("txyzwo", s.Lines[1]);
        Assert.Equal(1, s.UndoDepth);

        var undone = s.HandleKey(CtrlZ);
        Assert.Equal(["one", "two"], undone.Lines);
        Assert.Equal((1, 1), (undone.CursorRow, undone.CursorCol));
        Assert.True(undone.CanRedo);

        var redone = undone.HandleKey(CtrlY);
        Assert.Equal(s.Lines, redone.Lines);
        Assert.Equal((1, 4), (redone.CursorRow, redone.CursorCol));
    }

    [Fact]
    public void Enter_EndsTheRun_AndIsItsOwnStep()
    {
        var s = Type(new TextAreaState(), "ab\ncd");
        // "ab" run, Enter, "cd" run.
        Assert.Equal(3, s.UndoDepth);
        Assert.Equal(["ab", ""], s.Undo().Lines);
        Assert.Equal(["ab"], s.Undo().Undo().Lines);
        Assert.Equal([""], s.Undo().Undo().Undo().Lines);
    }

    [Fact]
    public void CursorMove_EndsTheRun()
    {
        var s = Type(new TextAreaState(), "ab");
        s = s.HandleKey(Key(ConsoleKey.LeftArrow)).HandleKey(Key(ConsoleKey.RightArrow));
        s = Type(s, "cd");
        Assert.Equal(2, s.UndoDepth);
    }

    [Fact]
    public void BackspaceRun_AcrossALineBreak_IsOneStep()
    {
        var s = Doc("ab", "cd") with { CursorRow = 1, CursorCol = 1 };
        s = s.HandleKey(Key(ConsoleKey.Backspace)).HandleKey(Key(ConsoleKey.Backspace)).HandleKey(Key(ConsoleKey.Backspace));
        Assert.Equal(["ad"], s.Lines);
        Assert.Equal(1, s.UndoDepth);

        var undone = s.Undo();
        Assert.Equal(["ab", "cd"], undone.Lines);
        Assert.Equal((1, 1), (undone.CursorRow, undone.CursorCol));
    }

    [Fact]
    public void DeleteRun_AcrossALineBreak_IsOneStep()
    {
        var s = Doc("ab", "cd") with { CursorRow = 0, CursorCol = 1 };
        s = s.HandleKey(Key(ConsoleKey.Delete)).HandleKey(Key(ConsoleKey.Delete)).HandleKey(Key(ConsoleKey.Delete));
        Assert.Equal(["ad"], s.Lines);
        Assert.Equal(1, s.UndoDepth);
        Assert.Equal(["ab", "cd"], s.Undo().Lines);
        Assert.Equal((0, 1), (s.Undo().CursorRow, s.Undo().CursorCol));
    }

    [Fact]
    public void ChangeOfKind_EndsTheRun()
    {
        var s = Type(new TextAreaState(), "abc");
        s = s.HandleKey(Key(ConsoleKey.Backspace));
        s = Type(s, "d");
        Assert.Equal(3, s.UndoDepth);
    }

    [Fact]
    public void MultiLinePaste_IsOneStep()
    {
        var s = Doc("start", "end") with { CursorRow = 0, CursorCol = 2 };
        var pasted = s.Insert("A\nB\nC");
        Assert.Equal(["stA", "B", "Cart", "end"], pasted.Lines);
        Assert.Equal(1, pasted.UndoDepth);

        var undone = pasted.Undo();
        Assert.Equal(["start", "end"], undone.Lines);
        Assert.Equal((0, 2), (undone.CursorRow, undone.CursorCol));
        Assert.Equal(pasted.Lines, undone.Redo().Lines);
    }

    [Fact]
    public void ReplacingASelectionAcrossLines_RestoresTheSelection()
    {
        var s = new TextAreaState(["one", "two", "three"], 2, 2, selectionAnchor: (0, 1));
        var typed = s.HandleKey(Char('X'));
        Assert.Equal(["oXree"], typed.Lines);

        var undone = typed.Undo();
        Assert.Equal(["one", "two", "three"], undone.Lines);
        Assert.Equal((2, 2), (undone.CursorRow, undone.CursorCol));
        Assert.Equal((0, 1), undone.SelectionAnchor);
    }

    [Fact]
    public void Cut_IsAStep()
    {
        var (cut, _) = new TextAreaState(["abc", "def"], 1, 2, selectionAnchor: (0, 1)).Cut();
        Assert.Equal(["af"], cut.Lines);
        Assert.Equal(["abc", "def"], cut.Undo().Lines);
    }

    [Fact]
    public void RepeatedText_StillRestoresTheRightCursor()
    {
        var s = new TextAreaState(["aab"], 0, 1).HandleKey(Char('a'));
        Assert.Equal(["aaab"], s.Lines);
        var undone = s.Undo();
        Assert.Equal(["aab"], undone.Lines);
        Assert.Equal(1, undone.CursorCol);
    }

    [Fact]
    public void Undo_RespectsMaxLines_ByBypassingIt()
    {
        var s = new TextAreaState(["a", "b"], 1, 0, maxLines: 2);
        var joined = s.JoinWithPrevious();
        var undone = joined.Undo();
        Assert.Equal(["a", "b"], undone.Lines);
        Assert.Equal(2, undone.MaxLines);
    }

    // ── Keys, redo, no-ops ────────────────────────────────────────────────────

    [Fact]
    public void RedoKeys_CtrlY_AndCtrlShiftZ()
    {
        var s = Type(new TextAreaState(), "abc").Undo();
        Assert.Equal(["abc"], s.HandleKey(CtrlY).Lines);
        Assert.Equal(["abc"], s.HandleKey(CtrlShiftZ).Lines);
    }

    [Fact]
    public void EditAfterUndo_ClearsRedo()
    {
        var s = Type(new TextAreaState(), "abc").Undo();
        s = s.HandleKey(Char('z'));
        Assert.False(s.CanRedo);
    }

    [Fact]
    public void NothingToUndoOrRedo_ReturnsTheSameInstance()
    {
        var s = Doc("abc");
        Assert.Same(s, s.Undo());
        Assert.Same(s, s.Redo());
        Assert.Same(s, s.HandleKey(CtrlZ));
        Assert.Same(s, s.ClearHistory());
    }

    // ── Bounds, resets, equality ──────────────────────────────────────────────

    [Fact]
    public void MaxUndo_DropsTheOldestSteps()
    {
        var s = new TextAreaState { MaxUndo = 3 };
        for (int i = 0; i < 10; i++) s = s.Insert(i.ToString());
        Assert.Equal(3, s.UndoDepth);
        while (s.CanUndo) s = s.Undo();
        Assert.Equal(["0123456"], s.Lines);
    }

    [Fact]
    public void MaxUndo_Lowered_TrimsExistingHistory()
    {
        var s = new TextAreaState();
        for (int i = 0; i < 10; i++) s = s.Insert("x");
        Assert.Equal(4, (s with { MaxUndo = 4 }).UndoDepth);
        Assert.False((s with { MaxUndo = 0 }).CanUndo);
    }

    [Fact]
    public void MaxUndoZero_RecordsNothing_AndKeepsReferenceNoOpDetection()
    {
        var s = Type(new TextAreaState { MaxUndo = 0 }, "abc");
        Assert.False(s.CanUndo);
        Assert.Same(s, s.HandleKey(CtrlZ));
        // A move that changes nothing must still return this instance when MaxUndo is not the default.
        var five = new TextAreaState { MaxUndo = 5 };
        Assert.Same(five, five.HandleKey(Key(ConsoleKey.UpArrow)));
    }

    [Fact]
    public void MaxUndo_Survives_ClearAndEdits()
    {
        var s = new TextAreaState { MaxUndo = 7 }.Insert("a").Clear();
        Assert.Equal(7, s.MaxUndo);
        Assert.Equal(7, Type(s, "x").MaxUndo);
        Assert.Equal(7, Type(s, "x").HandleKey(Key(ConsoleKey.Home)).MaxUndo);
    }

    [Fact]
    public void ReplacingLines_ClearsHistory()
    {
        var s = Type(new TextAreaState(), "abc");
        var loaded = s with { Lines = ["loaded"] };
        Assert.False(loaded.CanUndo);
        Assert.Equal(["loaded"], loaded.Lines);
    }

    [Fact]
    public void Clear_DropsHistory_ClearHistory_KeepsText()
    {
        var s = Type(new TextAreaState(), "abc");
        Assert.False(s.Clear().CanUndo);

        var kept = s.Undo().ClearHistory();
        Assert.False(kept.CanUndo);
        Assert.False(kept.CanRedo);
    }

    [Fact]
    public void Equality_IgnoresHistoryAndMaxUndo()
    {
        var typed = Type(new TextAreaState(), "abc");
        var same = typed.ClearHistory();
        Assert.Equal(same, typed);
        Assert.Equal(same.GetHashCode(), typed.GetHashCode());
        Assert.Equal(typed, typed with { MaxUndo = 3 });
    }

    [Fact]
    public void SelectAll_KeepsHistory()
    {
        var s = Type(new TextAreaState(), "abc").SelectAll();
        Assert.True(s.CanUndo);
    }

    [Fact]
    public void OldStates_AreNotDisturbed_ByLaterEdits()
    {
        var a = Type(new TextAreaState(), "abc");
        var b = a.Undo();
        var c = a.HandleKey(Char('d'));
        Assert.Equal(["abc"], a.Lines);
        Assert.Equal([""], b.Lines);
        Assert.Equal(["abcd"], c.Lines);
        Assert.Equal(1, a.UndoDepth);
    }

    [Fact]
    public void Widget_Update_HasNoHistory_AndIgnoresCtrlZ()
    {
        var typed = (TextArea)new TextArea(new TextAreaState(["abc"])).Update(Char('d')).Next;
        var after = typed.Update(CtrlZ).Next;
        Assert.Same(typed, after);
    }

    // ── Properties ────────────────────────────────────────────────────────────

    private static readonly KeyMsg[] Keys =
    [
        Key(ConsoleKey.LeftArrow), Key(ConsoleKey.RightArrow), Key(ConsoleKey.UpArrow), Key(ConsoleKey.DownArrow),
        Key(ConsoleKey.Home), Key(ConsoleKey.End),
        Key(ConsoleKey.LeftArrow, shift: true), Key(ConsoleKey.UpArrow, shift: true), Key(ConsoleKey.DownArrow, shift: true),
        Key(ConsoleKey.End, shift: true),
        Key(ConsoleKey.Backspace), Key(ConsoleKey.Delete), Key(ConsoleKey.W, ctrl: true), Key(ConsoleKey.U, ctrl: true),
        Key(ConsoleKey.K, ctrl: true), Enter,
        Char('a'), Char('b'), Char(' '), Char('é'),
    ];

    private static Gen<(string[] Lines, int[] Steps, string Paste)> Program() =>
        from lines in Gen.Elements(
            new[] { "" }, new[] { "hello", "world" }, new[] { "aab", "", "aab" }, new[] { "x\U0001F468‍\U0001F469y", "z" })
        from steps in Gen.Choose(0, Keys.Length - 1).ListOf()
        from paste in Gen.Elements("p", "p\nq", "\n", "m\nn\no")
        select (lines, steps.ToArray(), paste);

    private static (TextAreaState Final, bool LastEdited) Run(TextAreaState s, int[] steps, string paste)
    {
        bool edited = false;
        for (int n = 0; n < steps.Length; n++)
        {
            var next = n == steps.Length / 2 ? s.Insert(paste) : s.HandleKey(Keys[steps[n]]);
            edited = next.Text() != s.Text();
            s = next;
        }
        return (s, edited);
    }

    [Fact]
    public void UndoingEverything_RestoresTheOriginalText_AndRedoingEverythingTheFinalState()
    {
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var start = new TextAreaState(p.Lines) { MaxUndo = 10_000 };
            var (s, lastEdited) = Run(start, p.Steps, p.Paste);

            var back = s;
            while (back.CanUndo) back = back.Undo();
            Assert.Equal(start.Text(), back.Text());

            var forth = back;
            while (forth.CanRedo) forth = forth.Redo();
            Assert.Equal(s.Text(), forth.Text());
            if (lastEdited || !s.CanUndo)
            {
                Assert.Equal((s.CursorRow, s.CursorCol), (forth.CursorRow, forth.CursorCol));
                Assert.Equal(s.SelectionAnchor, forth.SelectionAnchor);
            }
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void UndoThenRedo_IsIdentity_AtEveryPoint()
    {
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var s = new TextAreaState(p.Lines);
            for (int n = 0; n < p.Steps.Length; n++)
            {
                var next = n == p.Steps.Length / 2 ? s.Insert(p.Paste) : s.HandleKey(Keys[p.Steps[n]]);
                bool edited = next.Text() != s.Text();
                s = next;
                if (!s.CanUndo) continue;
                var round = s.Undo().Redo();
                Assert.Equal(s.Text(), round.Text());
                if (!edited) continue;
                Assert.Equal((s.CursorRow, s.CursorCol), (round.CursorRow, round.CursorCol));
                Assert.Equal(s.SelectionAnchor, round.SelectionAnchor);
            }
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void EachUndo_ReturnsATextTheStateHadBefore()
    {
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var s = new TextAreaState(p.Lines) { MaxUndo = 10_000 };
            var seen = new HashSet<string> { s.Text() };
            for (int n = 0; n < p.Steps.Length; n++)
            {
                s = n == p.Steps.Length / 2 ? s.Insert(p.Paste) : s.HandleKey(Keys[p.Steps[n]]);
                seen.Add(s.Text());
            }
            while (s.CanUndo) { s = s.Undo(); Assert.Contains(s.Text(), seen); }
        }).QuickCheckThrowOnFailure();
    }

    [Fact]
    public void History_AddsNoVisibleChange_ToWhatHandleKeyProduces()
    {
        // The undo bookkeeping must be invisible: with history on or off, the same keys give
        // the same document, cursor and selection.
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var on = new TextAreaState(p.Lines);
            var off = new TextAreaState(p.Lines) { MaxUndo = 0 };
            for (int n = 0; n < p.Steps.Length; n++)
            {
                on = on.HandleKey(Keys[p.Steps[n]]);
                off = off.HandleKey(Keys[p.Steps[n]]);
                Assert.Equal(off.Text(), on.Text());
                Assert.Equal((off.CursorRow, off.CursorCol, off.SelectionAnchor), (on.CursorRow, on.CursorCol, on.SelectionAnchor));
            }
        }).QuickCheckThrowOnFailure();
    }
}
