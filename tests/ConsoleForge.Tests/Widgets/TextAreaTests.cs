using ConsoleForge.Styling;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Unit tests for <see cref="TextArea"/>.</summary>
public class TextAreaTests
{
    [Fact]
    public void Constructor_FromState_ShowsItsLinesCursorAndLimit()
    {
        var state = new TextAreaState(["one", "two"], cursorRow: 1, cursorCol: 2) { MaxLines = 5 };

        var area = new TextArea(state, scrollRow: 1);

        Assert.Equal(["one", "two"], area.Lines);
        Assert.Equal(1, area.CursorRow);
        Assert.Equal(2, area.CursorCol);
        Assert.Equal(5, area.MaxLines);
        Assert.Equal(1, area.ScrollRow);
    }

    // ── Constructor ───────────────────────────────────────────────────────────

    [Fact]
    public void Constructor_NullLines_DefaultsToSingleEmptyLine()
    {
        var ta = new TextArea();
        Assert.Single(ta.Lines);
        Assert.Equal("", ta.Lines[0]);
    }

    [Fact]
    public void Constructor_CursorRow_Clamped()
    {
        var ta = new TextArea(["a", "b"], cursorRow: 99);
        Assert.Equal(1, ta.CursorRow);
    }

    [Fact]
    public void Constructor_CursorCol_Clamped()
    {
        var ta = new TextArea(["hello"], cursorCol: 99);
        Assert.Equal(5, ta.CursorCol);
    }

    // ── Printable character input ─────────────────────────────────────────────

    [Fact]
    public void Update_PrintableChar_InsertsAtCursor()
    {
        var ta = new TextArea(["hello"], cursorRow: 0, cursorCol: 5);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.NoName, '!'));
        var result = (TextArea)next;

        Assert.Equal("hello!", result.Lines[0]);
        Assert.Equal(6, result.CursorCol);
    }

    [Fact]
    public void Update_PrintableChar_InsertsInMiddle()
    {
        var ta = new TextArea(["ac"], cursorRow: 0, cursorCol: 1);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.NoName, 'b'));
        var result = (TextArea)next;

        Assert.Equal("abc", result.Lines[0]);
        Assert.Equal(2, result.CursorCol);
    }

    [Fact]
    public void Update_ControlChar_IsNotInsertedAsText()
    {
        // Ctrl+A carries '\x01' in Character. It must never reach the document as text —
        // and since TextArea delegates to TextInputState it now also *means* something:
        // start of line, the same binding TextInput has.
        var ta = new TextArea(["text"], cursorRow: 0, cursorCol: 4);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.A, '\x01', Ctrl: true));
        var moved = Assert.IsType<TextArea>(next);

        Assert.Equal(new[] { "text" }, moved.Lines);
        Assert.Equal(0, moved.CursorCol);
    }

    // ── Backspace ─────────────────────────────────────────────────────────────

    [Fact]
    public void Update_Backspace_DeletesCharBeforeCursor()
    {
        var ta = new TextArea(["hello"], cursorCol: 5);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Backspace, null));
        var result = (TextArea)next;

        Assert.Equal("hell", result.Lines[0]);
        Assert.Equal(4, result.CursorCol);
    }

    [Fact]
    public void Update_Backspace_AtLineStart_JoinsWithPrevLine()
    {
        var ta = new TextArea(["first", "second"], cursorRow: 1, cursorCol: 0);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Backspace, null));
        var result = (TextArea)next;

        Assert.Single(result.Lines);
        Assert.Equal("firstsecond", result.Lines[0]);
        Assert.Equal(0, result.CursorRow);
        Assert.Equal(5, result.CursorCol); // cursor at join point
    }

    [Fact]
    public void Update_Backspace_AtFirstLineStart_NoChange()
    {
        var ta = new TextArea(["hello"], cursorRow: 0, cursorCol: 0);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Backspace, null));
        var result = (TextArea)next;

        Assert.Equal("hello", result.Lines[0]);
        Assert.Equal(0, result.CursorRow);
        Assert.Equal(0, result.CursorCol);
    }

    // ── Delete ────────────────────────────────────────────────────────────────

    [Fact]
    public void Update_Delete_DeletesCharAtCursor()
    {
        var ta = new TextArea(["hello"], cursorCol: 0);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Delete, null));
        var result = (TextArea)next;

        Assert.Equal("ello", result.Lines[0]);
        Assert.Equal(0, result.CursorCol);
    }

    [Fact]
    public void Update_Delete_AtLineEnd_JoinsNextLine()
    {
        var ta = new TextArea(["first", "second"], cursorRow: 0, cursorCol: 5);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Delete, null));
        var result = (TextArea)next;

        Assert.Single(result.Lines);
        Assert.Equal("firstsecond", result.Lines[0]);
        Assert.Equal(0, result.CursorRow);
        Assert.Equal(5, result.CursorCol);
    }

    [Fact]
    public void Update_Delete_AtLastLineEnd_NoChange()
    {
        var ta = new TextArea(["only"], cursorRow: 0, cursorCol: 4);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Delete, null));
        var result = (TextArea)next;

        Assert.Single(result.Lines);
        Assert.Equal("only", result.Lines[0]);
    }

    // ── Enter ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Update_Enter_SplitsLineAtCursor()
    {
        var ta = new TextArea(["hello world"], cursorRow: 0, cursorCol: 5);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Enter, null));
        var result = (TextArea)next;

        Assert.Equal(2, result.Lines.Count);
        Assert.Equal("hello", result.Lines[0]);
        Assert.Equal(" world", result.Lines[1]);
        Assert.Equal(1, result.CursorRow);
        Assert.Equal(0, result.CursorCol);
    }

    [Fact]
    public void Update_Enter_AtLineEnd_AddsEmptyLine()
    {
        var ta = new TextArea(["hello"], cursorRow: 0, cursorCol: 5);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Enter, null));
        var result = (TextArea)next;

        Assert.Equal(2, result.Lines.Count);
        Assert.Equal("hello", result.Lines[0]);
        Assert.Equal("", result.Lines[1]);
    }

    [Fact]
    public void Update_Enter_MaxLinesReached_NoOp()
    {
        var ta = new TextArea(["a", "b"], cursorRow: 0, cursorCol: 0, maxLines: 2);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Enter, null));
        var result = (TextArea)next;

        Assert.Equal(2, result.Lines.Count); // count unchanged
    }

    // ── Cursor navigation ─────────────────────────────────────────────────────

    [Fact]
    public void Update_Left_DecrementsCursorCol()
    {
        var ta = new TextArea(["hello"], cursorRow: 0, cursorCol: 3);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.LeftArrow, null));
        var result = (TextArea)next;

        Assert.Equal(2, result.CursorCol);
    }

    [Fact]
    public void Update_Left_AtLineStart_MovesToPrevLineEnd()
    {
        var ta = new TextArea(["abc", "def"], cursorRow: 1, cursorCol: 0);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.LeftArrow, null));
        var result = (TextArea)next;

        Assert.Equal(0, result.CursorRow);
        Assert.Equal(3, result.CursorCol); // end of "abc"
    }

    [Fact]
    public void Update_Right_IncrementsCursorCol()
    {
        var ta = new TextArea(["hello"], cursorRow: 0, cursorCol: 2);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.RightArrow, null));
        var result = (TextArea)next;

        Assert.Equal(3, result.CursorCol);
    }

    [Fact]
    public void Update_Right_AtLineEnd_MovesToNextLineStart()
    {
        var ta = new TextArea(["abc", "def"], cursorRow: 0, cursorCol: 3);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.RightArrow, null));
        var result = (TextArea)next;

        Assert.Equal(1, result.CursorRow);
        Assert.Equal(0, result.CursorCol);
    }

    [Fact]
    public void Update_Up_MovesCursorRowUp()
    {
        var ta = new TextArea(["abc", "def"], cursorRow: 1, cursorCol: 2);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.UpArrow, null));
        var result = (TextArea)next;

        Assert.Equal(0, result.CursorRow);
        Assert.Equal(2, result.CursorCol);
    }

    [Fact]
    public void Update_Up_AtFirstRow_StaysAtRow0()
    {
        var ta = new TextArea(["hello"], cursorRow: 0, cursorCol: 3);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.UpArrow, null));
        var result = (TextArea)next;

        Assert.Equal(0, result.CursorRow);
    }

    [Fact]
    public void Update_Down_MovesCursorRowDown()
    {
        var ta = new TextArea(["abc", "def"], cursorRow: 0, cursorCol: 1);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.DownArrow, null));
        var result = (TextArea)next;

        Assert.Equal(1, result.CursorRow);
    }

    [Fact]
    public void Update_Down_AtLastRow_StaysAtLastRow()
    {
        var ta = new TextArea(["abc", "def"], cursorRow: 1, cursorCol: 0);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.DownArrow, null));
        var result = (TextArea)next;

        Assert.Equal(1, result.CursorRow);
    }

    [Fact]
    public void Update_Up_ClampsColToShortPrevLine()
    {
        // prev line "ab" (len 2), cursor on longer line at col 5
        var ta = new TextArea(["ab", "hello"], cursorRow: 1, cursorCol: 5);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.UpArrow, null));
        var result = (TextArea)next;

        Assert.Equal(0, result.CursorRow);
        Assert.Equal(2, result.CursorCol); // clamped to "ab".Length
    }

    [Fact]
    public void Update_Home_MovesCursorToLineStart()
    {
        var ta = new TextArea(["hello"], cursorCol: 4);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.Home, null));
        var result = (TextArea)next;

        Assert.Equal(0, result.CursorCol);
    }

    [Fact]
    public void Update_End_MovesCursorToLineEnd()
    {
        var ta = new TextArea(["hello"], cursorCol: 0);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.End, null));
        var result = (TextArea)next;

        Assert.Equal(5, result.CursorCol);
    }

    // ── ComputeScrollRow ──────────────────────────────────────────────────────

    [Fact]
    public void ComputeScrollRow_CursorAboveViewport_ScrollsUp()
    {
        // cursor at row 2, viewport height 5, current scroll 5 → should scroll to 2
        var result = TextArea.ComputeScrollRow(cursorRow: 2, viewportHeight: 5, currentScrollRow: 5);
        Assert.Equal(2, result);
    }

    [Fact]
    public void ComputeScrollRow_CursorBelowViewport_ScrollsDown()
    {
        // cursor at row 10, viewport height 5, current scroll 0 → should scroll to 6
        var result = TextArea.ComputeScrollRow(cursorRow: 10, viewportHeight: 5, currentScrollRow: 0);
        Assert.Equal(6, result);
    }

    [Fact]
    public void ComputeScrollRow_CursorInViewport_Unchanged()
    {
        // cursor at row 3, viewport height 5, current scroll 1 → rows 1-5 visible → no change
        var result = TextArea.ComputeScrollRow(cursorRow: 3, viewportHeight: 5, currentScrollRow: 1);
        Assert.Equal(1, result);
    }

    [Fact]
    public void ComputeScrollRow_ZeroViewport_Unchanged()
    {
        var result = TextArea.ComputeScrollRow(cursorRow: 5, viewportHeight: 0, currentScrollRow: 3);
        Assert.Equal(3, result);
    }

    // ── Render ────────────────────────────────────────────────────────────────

    [Fact]
    public void Render_ShowsAllVisibleLines()
    {
        var ta = new TextArea(["line one", "line two", "line three"]);
        var descriptor = ViewDescriptor.From(ta, width: 20, height: 5);
        var plain = TestHelpers.StripAnsi(descriptor.Content);

        Assert.Contains("line one", plain);
        Assert.Contains("line two", plain);
        Assert.Contains("line three", plain);
    }

    [Fact]
    public void Render_ScrollRow_SkipsEarlierLines()
    {
        var ta = new TextArea(["alpha", "beta", "gamma"], scrollRow: 1);
        var descriptor = ViewDescriptor.From(ta, width: 20, height: 3);
        var plain = TestHelpers.StripAnsi(descriptor.Content);

        Assert.DoesNotContain("alpha", plain);
        Assert.Contains("beta", plain);
        Assert.Contains("gamma", plain);
    }

    [Fact]
    public void Render_LongLine_Truncated()
    {
        var longLine = new string('x', 100);
        var ta = new TextArea([longLine]);
        var descriptor = ViewDescriptor.From(ta, width: 20, height: 1);
        var plain = TestHelpers.StripAnsi(descriptor.Content);
        Assert.True(plain.Trim().Length <= 20);
    }

    [Fact]
    public void Render_Focused_DoesNotThrow()
    {
        var ta = new TextArea(["hello"], cursorRow: 0, cursorCol: 2)
        {
            HasFocus = true
        };
        var ex = Record.Exception(() => ViewDescriptor.From(ta, width: 20, height: 5));
        Assert.Null(ex);
    }

    [Fact]
    public void Render_EmptyDocument_DoesNotThrow()
    {
        var ta = new TextArea();
        var ex = Record.Exception(() => ViewDescriptor.From(ta, width: 20, height: 5));
        Assert.Null(ex);
    }

    // ── Return identity ───────────────────────────────────────────────────────

    [Fact]
    public void Update_ReturnsNewInstance_WhenValueChanges()
    {
        var ta = new TextArea(["hi"], cursorCol: 2);
        var (next, _) = ta.Update(new KeyMsg(ConsoleKey.NoName, '!'));
        var result = (TextArea)next;

        Assert.NotSame(ta, result);
        Assert.Equal("hi!", result.Lines[0]);
    }

    // ── Hardware cursor placement ─────────────────────────────────────────────

    [Fact]
    public void Cursor_IsPlacedInsideTheWidgetsRegion_NotAtTheScreenEdge()
    {
        // The cursor column was computed relative to the region and reported as an
        // absolute screen column, so a TextArea in a right-hand pane put its cursor over
        // whatever sat on the left of the screen.
        var sidebar = new TextBlock("nav") { Width = SizeConstraint.Fixed(20) };
        var area = new TextArea(["hello"], cursorRow: 0, cursorCol: 3) { HasFocus = true };
        var row = new Container(Axis.Horizontal, [sidebar, area]);

        var cursor = ViewDescriptor.From(row, width: 60, height: 5).Cursor;

        Assert.True(cursor.Visible);
        Assert.Equal(23, cursor.Col); // 20 columns of sidebar + 3 into the text
        Assert.Equal(0, cursor.Row);
    }

    [Fact]
    public void Cursor_CountsColumnsNotCodeUnits()
    {
        // "世" is one index step and two columns. Placing the cursor by index drifts left
        // of the text by one column per wide glyph before it.
        var area = new TextArea(["世界x"], cursorRow: 0, cursorCol: 2) { HasFocus = true };

        var cursor = ViewDescriptor.From(area, width: 20, height: 3).Cursor;

        Assert.Equal(4, cursor.Col); // two wide glyphs = four columns
    }

    [Fact]
    public void Cursor_TracksTheScrolledRow()
    {
        var area = new TextArea(["a", "b", "c", "d"], cursorRow: 3, cursorCol: 0, scrollRow: 2)
        {
            HasFocus = true,
        };

        var cursor = ViewDescriptor.From(area, width: 20, height: 2).Cursor;

        Assert.Equal(1, cursor.Row); // line 3 is the second visible row
    }

    // ── Horizontal scroll ─────────────────────────────────────────────────────

    [Fact]
    public void LongLine_ScrollsEveryLineToKeepTheCursorInView()
    {
        var area = new TextArea(["0123456789", "abcdefghij"], cursorRow: 0, cursorCol: 10)
            { HasFocus = true, Width = SizeConstraint.Fixed(6), Height = SizeConstraint.Fixed(2) };
        var root = new Container(Axis.Horizontal, [area, new TextBlock("|")]);
        var view = new Renderer().Render(root, 7, 2, Theme.Dark, ColorProfile.TrueColor);
        var sim = new ConsoleForge.Tests.Rendering.TerminalSim(7, 2);
        sim.Apply(view.Content);

        Assert.Equal("56789 |", sim.Lines[0]);
        Assert.Equal("fghij", sim.Lines[1].TrimEnd()); // the same columns of every line
        Assert.Equal(5, view.Cursor.Col);
    }

    // ── Selection ─────────────────────────────────────────────────────────────

    /// <summary>Text drawn in each column, with whether its style is reversed relative to plain text.</summary>
    private static (string Text, bool[] Reversed) Draw(IWidget widget, int width, int height, int row = 0)
    {
        var ctx = new WriteRecorder(width, height);
        widget.Render(ctx);
        var chars = Enumerable.Repeat(' ', width).ToArray();
        var reversed = new bool[width];
        foreach (var (col, r, text, style) in ctx.Writes)
        {
            if (r != row) continue;
            for (int i = 0; i < text.Length && col + i < width; i++)
            {
                if (col + i < 0) continue;
                chars[col + i] = text[i];
                reversed[col + i] = style == Theme.Default.BaseStyle.Reverse();
            }
        }
        return (new string(chars), reversed);
    }

    [Fact]
    public void Constructor_FromState_CarriesTheSelection()
    {
        var state = new TextAreaState(["abc", "def"], 1, 2, selectionAnchor: (0, 1));
        Assert.Equal((0, 1), new TextArea(state).SelectionAnchor);
    }

    [Fact]
    public void Update_ShiftDown_Selects_LikeTheState()
    {
        var area = new TextArea(new TextAreaState(["abc", "def"], 0, 1));
        var (next, _) = area.Update(new KeyMsg(ConsoleKey.DownArrow, null, Shift: true));
        var selected = (TextArea)next;
        Assert.Equal((0, 1), selected.SelectionAnchor);
        Assert.Equal((1, 1), (selected.CursorRow, selected.CursorCol));
    }

    [Fact]
    public void Update_Backspace_DeletesTheSelectionAcrossLines()
    {
        var area = new TextArea(new TextAreaState(["abc", "def"], 1, 2, selectionAnchor: (0, 1)));
        var (next, _) = area.Update(new KeyMsg(ConsoleKey.Backspace, null));
        var edited = (TextArea)next;
        Assert.Equal(["af"], edited.Lines);
        Assert.Null(edited.SelectionAnchor);
    }

    [Fact]
    public void Render_Focused_DrawsASelectionAcrossLinesReversed()
    {
        var area = new TextArea(new TextAreaState(["abcd", "efgh"], 1, 2, selectionAnchor: (0, 2))) { HasFocus = true };

        var (first, firstRev) = Draw(area, 8, 2, row: 0);
        var (second, secondRev) = Draw(area, 8, 2, row: 1);

        Assert.StartsWith("abcd", first);
        Assert.Equal([false, false, true, true, true], firstRev.Take(5)); // cd, then the line break
        Assert.StartsWith("efgh", second);
        Assert.Equal([true, true, false, false], secondRev.Take(4));
    }

    [Fact]
    public void Render_NotFocused_DrawsNoSelection()
    {
        var area = new TextArea(new TextAreaState(["abcd", "efgh"], 1, 2, selectionAnchor: (0, 2)));
        Assert.DoesNotContain(true, Draw(area, 8, 2, row: 0).Reversed);
        Assert.DoesNotContain(true, Draw(area, 8, 2, row: 1).Reversed);
    }

    [Fact]
    public void Render_LineBetweenTheEnds_IsSelectedWhole()
    {
        var area = new TextArea(new TextAreaState(["a", "mid", "z"], 2, 1, selectionAnchor: (0, 0))) { HasFocus = true };
        var (text, reversed) = Draw(area, 6, 3, row: 1);
        Assert.StartsWith("mid", text);
        Assert.Equal([true, true, true, true], reversed.Take(4));
    }

}
