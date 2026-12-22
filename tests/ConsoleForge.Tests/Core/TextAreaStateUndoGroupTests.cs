using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

public class TextAreaStateUndoGroupTests
{
    private static KeyMsg Char(char c) => new(ConsoleKey.NoName, c);
    private static readonly KeyMsg Enter = new(ConsoleKey.Enter, '\r');

    private static TextAreaState Type(TextAreaState s, string text) =>
        text.Aggregate(s, (acc, c) => acc.HandleKey(Char(c)));

    [Fact]
    public void ManyEditsInAGroup_UndoAsOneStep()
    {
        var s = new TextAreaState(["one", "two"], 0, 3);
        var begun = s.BeginUndoGroup();
        var t = Type(begun, "ab").HandleKey(Enter);
        t = Type(t, "cd").Insert("XY");
        Assert.True(t.UndoDepth > 1);

        var grouped = t.EndUndoGroup(begun);
        Assert.Equal(1, grouped.UndoDepth);
        Assert.Equal(t.Text(), grouped.Text());

        var undone = grouped.Undo();
        Assert.Equal("one\ntwo", undone.Text());
        Assert.Equal((0, 3), (undone.CursorRow, undone.CursorCol));
        Assert.Equal(0, undone.UndoDepth);

        var redone = undone.Redo();
        Assert.Equal(t.Text(), redone.Text());
        Assert.Equal((t.CursorRow, t.CursorCol), (redone.CursorRow, redone.CursorCol));
    }

    [Fact]
    public void AGroupLeavesEarlierHistoryAlone()
    {
        var s = Type(new TextAreaState(), "hello");
        s = s.HandleKey(new KeyMsg(ConsoleKey.LeftArrow, null)); // ends the typing run
        Assert.Equal(1, s.UndoDepth);

        var begun = s.BeginUndoGroup();
        var t = Type(Type(begun, "x").HandleKey(Enter), "y");
        var grouped = t.EndUndoGroup(begun);

        Assert.Equal(2, grouped.UndoDepth);
        var once = grouped.Undo();
        Assert.Equal("hello", once.Text());
        Assert.Equal("", once.Undo().Text());
    }

    [Fact]
    public void TypingBeforeTheGroup_IsNotFoldedIntoIt()
    {
        // Without Begin closing the run, the first typed character would join "hello" and the group would swallow it.
        var s = Type(new TextAreaState(), "hello");
        var begun = s.BeginUndoGroup();
        var grouped = Type(begun, "!").HandleKey(Enter).EndUndoGroup(begun);

        Assert.Equal("hello", grouped.Undo().Text());
    }

    [Fact]
    public void EditsThatCancelOut_LeaveNoStep()
    {
        var s = new TextAreaState(["abc"], 0, 3);
        var begun = s.BeginUndoGroup();
        var t = Type(begun, "x").HandleKey(new KeyMsg(ConsoleKey.Backspace, null));
        Assert.Equal("abc", t.Text());

        var grouped = t.EndUndoGroup(begun);
        Assert.Equal(0, grouped.UndoDepth);
        Assert.Same(grouped, grouped.Undo());
    }

    [Fact]
    public void NothingRecorded_ReturnsTheSameInstance()
    {
        var s = new TextAreaState(["abc"]);
        var begun = s.BeginUndoGroup();
        Assert.Same(begun, begun.EndUndoGroup(begun));
        Assert.Same(s, s.BeginUndoGroup());
    }

    [Fact]
    public void MultiLineChanges_RoundTripThroughUndoAndRedo()
    {
        var s = new TextAreaState(["a", "b", "c", "d"], 1, 0);
        var begun = s.BeginUndoGroup();
        var t = begun.SelectAll().DeleteSelection().Insert("x\ny");
        t = t.JoinWithPrevious();
        var grouped = t.EndUndoGroup(begun);

        Assert.Equal(1, grouped.UndoDepth);
        Assert.Equal("a\nb\nc\nd", grouped.Undo().Text());
        Assert.Equal(t.Text(), grouped.Undo().Redo().Text());
    }

    [Fact]
    public void AGroupThatOnlyAppendsOrRemovesWholeLines_IsCorrect()
    {
        var s = new TextAreaState(["a", "b"], 1, 1);
        var begun = s.BeginUndoGroup();
        var grown = begun.Insert("\nc\nd").EndUndoGroup(begun);
        Assert.Equal("a\nb\nc\nd", grown.Text());
        Assert.Equal("a\nb", grown.Undo().Text());

    }

    [Fact]
    public void HistoryOff_GroupsDoNothing()
    {
        var s = new TextAreaState(["a"], 0, 1) { MaxUndo = 0 };
        var begun = s.BeginUndoGroup();
        var t = Type(begun, "xy").EndUndoGroup(begun);
        Assert.Equal("axy", t.Text());
        Assert.False(t.CanUndo);
    }

    [Fact]
    public void GroupsNest()
    {
        var s = new TextAreaState(["a"], 0, 1);
        var outer = s.BeginUndoGroup();
        var inner = Type(outer, "b").HandleKey(Enter).BeginUndoGroup();
        var t = Type(inner, "c").HandleKey(Enter).EndUndoGroup(inner);
        var done = Type(t, "d").EndUndoGroup(outer);
        Assert.Equal(1, done.UndoDepth);
        Assert.Equal("a", done.Undo().Text());
    }

    [Fact]
    public void WhenTheHistoryLimitDropsStepsInsideTheGroup_TheGroupStillUndoesInOneStep()
    {
        var s = new TextAreaState(["a"], 0, 1) { MaxUndo = 3 };
        var begun = s.BeginUndoGroup();
        var t = begun;
        for (int i = 0; i < 10; i++) t = t.HandleKey(Enter);
        var grouped = t.EndUndoGroup(begun);
        Assert.Equal(1, grouped.UndoDepth);
        Assert.Equal("a", grouped.Undo().Text());
    }

    [Fact]
    public void ReplacingTheDocumentInsideAGroup_IsLeftAlone()
    {
        var s = new TextAreaState(["a"], 0, 1);
        var begun = s.BeginUndoGroup();
        var t = Type(begun, "x") with { Lines = ["fresh"] };
        Assert.Same(t, t.EndUndoGroup(begun));
        Assert.False(t.CanUndo);
    }
}
