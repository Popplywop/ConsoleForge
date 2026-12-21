using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Core;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Unit tests for <see cref="TextInput"/>.</summary>
public class TextInputTests
{
    [Fact]
    public void Constructor_FromState_ShowsItsTextAndCursor()
    {
        var state = new TextInputState("hello", cursor: 2);

        var input = new TextInput(state, placeholder: "name");

        Assert.Equal("hello", input.Value);
        Assert.Equal(2, input.CursorPosition);
        Assert.Equal("name", input.Placeholder);
    }

    [Fact]
    public void Constructor_FromState_EditsLikeTheState()
    {
        var state = new TextInputState("ab", cursor: 1);
        var key = new KeyMsg(ConsoleKey.X, 'x');

        var (next, _) = new TextInput(state).Update(key);
        var edited = state.HandleKey(key);

        Assert.Equal(edited.Value, ((TextInput)next).Value);
        Assert.Equal(edited.Cursor, ((TextInput)next).CursorPosition);
    }

    // ── Constructor ───────────────────────────────────────────────────────────

    [Fact]
    public void Constructor_CursorPosition_ClampedToValueLength()
    {
        var input = new TextInput("hi", cursorPosition: 99);
        Assert.Equal(2, input.CursorPosition);
    }

    [Fact]
    public void Constructor_NegativeCursor_ClampedToZero()
    {
        var input = new TextInput("hi", cursorPosition: -5);
        Assert.Equal(0, input.CursorPosition);
    }

    [Fact]
    public void Constructor_EmptyValue_CursorIsZero()
    {
        var input = new TextInput("");
        Assert.Equal(0, input.CursorPosition);
    }

    // ── Printable character input ─────────────────────────────────────────────

    [Fact]
    public void Update_PrintableChar_AppendsAtCursorAndAdvances()
    {
        var input = new TextInput("ab", cursorPosition: 2);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.NoName, 'c'));
        var result = (TextInput)next;

        Assert.Equal("abc", result.Value);
        Assert.Equal(3, result.CursorPosition);
    }

    [Fact]
    public void Update_PrintableChar_InsertsAtMiddle()
    {
        var input = new TextInput("ac", cursorPosition: 1);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.NoName, 'b'));
        var result = (TextInput)next;

        Assert.Equal("abc", result.Value);
        Assert.Equal(2, result.CursorPosition);
    }

    [Fact]
    public void Update_ControlChar_IsNotTyped()
    {
        // Ctrl+A carries \x01 as its character; it moves the cursor (readline's
        // beginning-of-line) but must never end up in the text.
        var input = new TextInput("hello", cursorPosition: 5);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.A, '\x01', Ctrl: true));
        var typed = Assert.IsType<TextInput>(next);
        Assert.Equal("hello", typed.Value);
        Assert.Equal(0, typed.CursorPosition);
    }

    [Fact]
    public void Update_UnhandledKey_ReturnsTheSameInstance()
    {
        var input = new TextInput("hello", cursorPosition: 5);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.F5, null));
        Assert.Same(input, next);
    }

    [Fact]
    public void Update_SharesEditingRulesWithTextInputState()
    {
        // The widget must not grow its own copy of the editing logic.
        var key = new KeyMsg(ConsoleKey.W, '\u0017', Ctrl: true);
        var state = new TextInputState("one two three").HandleKey(key);

        var (next, _) = new TextInput("one two three", cursorPosition: 13).Update(key);
        var typed = Assert.IsType<TextInput>(next);

        Assert.Equal(state.Value, typed.Value);
        Assert.Equal(state.Cursor, typed.CursorPosition);
    }

    // ── Backspace ─────────────────────────────────────────────────────────────

    [Fact]
    public void Update_Backspace_DeletesCharBeforeCursor()
    {
        var input = new TextInput("hello", cursorPosition: 5);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.Backspace, null));
        var result = (TextInput)next;

        Assert.Equal("hell", result.Value);
        Assert.Equal(4, result.CursorPosition);
    }

    [Fact]
    public void Update_Backspace_AtStart_DoesNothing()
    {
        var input = new TextInput("hello", cursorPosition: 0);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.Backspace, null));
        Assert.Same(input, next);
    }

    [Fact]
    public void Update_Backspace_EmptyValue_DoesNothing()
    {
        var input = new TextInput("", cursorPosition: 0);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.Backspace, null));
        Assert.Same(input, next);
    }

    [Fact]
    public void Update_Backspace_InMiddle_DeletesCorrectChar()
    {
        var input = new TextInput("abc", cursorPosition: 2);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.Backspace, null));
        var result = (TextInput)next;

        Assert.Equal("ac", result.Value);
        Assert.Equal(1, result.CursorPosition);
    }

    // ── Delete ────────────────────────────────────────────────────────────────

    [Fact]
    public void Update_Delete_DeletesCharAtCursor()
    {
        var input = new TextInput("hello", cursorPosition: 0);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.Delete, null));
        var result = (TextInput)next;

        Assert.Equal("ello", result.Value);
        Assert.Equal(0, result.CursorPosition);
    }

    [Fact]
    public void Update_Delete_AtEnd_DoesNothing()
    {
        var input = new TextInput("hello", cursorPosition: 5);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.Delete, null));
        Assert.Same(input, next);
    }

    // ── Cursor movement ───────────────────────────────────────────────────────

    [Fact]
    public void Update_LeftArrow_DecrementsCursor()
    {
        var input = new TextInput("hello", cursorPosition: 3);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.LeftArrow, null));
        var result = (TextInput)next;

        Assert.Equal("hello", result.Value);
        Assert.Equal(2, result.CursorPosition);
    }

    [Fact]
    public void Update_LeftArrow_AtStart_StaysAtZero()
    {
        var input = new TextInput("hello", cursorPosition: 0);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.LeftArrow, null));
        var result = (TextInput)next;

        Assert.Equal(0, result.CursorPosition);
    }

    [Fact]
    public void Update_RightArrow_IncrementsCursor()
    {
        var input = new TextInput("hello", cursorPosition: 2);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.RightArrow, null));
        var result = (TextInput)next;

        Assert.Equal(3, result.CursorPosition);
    }

    [Fact]
    public void Update_RightArrow_AtEnd_StaysAtEnd()
    {
        var input = new TextInput("hello", cursorPosition: 5);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.RightArrow, null));
        var result = (TextInput)next;

        Assert.Equal(5, result.CursorPosition);
    }

    // ── Render ────────────────────────────────────────────────────────────────

    [Fact]
    public void Render_ShowsPlaceholder_WhenValueEmpty()
    {
        var input = new TextInput("", placeholder: "Type here");
        var descriptor = ViewDescriptor.From(input, width: 40, height: 1);
        Assert.Contains("Type here", descriptor.Content);
    }

    [Fact]
    public void Render_ShowsValue_WhenNotEmpty()
    {
        var input = new TextInput("hello world");
        var descriptor = ViewDescriptor.From(input, width: 40, height: 1);
        Assert.Contains("hello world", descriptor.Content);
    }

    [Fact]
    public void Render_Truncates_WhenValueExceedsWidth()
    {
        var input = new TextInput("abcdefghij"); // 10 chars
        var descriptor = ViewDescriptor.From(input, width: 5, height: 1);
        // Content must not be longer than width visible
        Assert.DoesNotContain("abcdefghij", descriptor.Content);
    }

    [Fact]
    public void Render_Focused_IncludesCursorHighlight()
    {
        var input = new TextInput("hello", cursorPosition: 0)
        {
            HasFocus = true
        };
        // Just verify render doesn't throw and produces output
        var descriptor = ViewDescriptor.From(input, width: 20, height: 1);
        Assert.NotEmpty(descriptor.Content);
    }

    // ── Return identity ───────────────────────────────────────────────────────

    [Fact]
    public void Update_ReturnsNewInstance_WhenValueChanges()
    {
        var input = new TextInput("hi", cursorPosition: 2);
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.NoName, 'x'));
        var result = (TextInput)next;

        Assert.NotSame(input, result);
        Assert.Equal("hix", result.Value);
    }

    // ── Hardware cursor placement ─────────────────────────────────────────────

    [Fact]
    public void Cursor_CountsColumnsNotCodeUnits()
    {
        // Same column-vs-index bug TextArea had. TextInput already added region.Col, so
        // only the width of the text before the cursor was wrong.
        var input = new TextInput("世界x") { HasFocus = true, CursorPosition = 2 };

        var cursor = ViewDescriptor.From(input, width: 20, height: 1).Cursor;

        Assert.Equal(4, cursor.Col);
    }

    [Fact]
    public void Cursor_MeasuresTheValueNotThePlaceholder()
    {
        // An empty input renders its placeholder, but the cursor belongs at the start of
        // the (empty) value, not after the placeholder text.
        var input = new TextInput("", "type here") { HasFocus = true };

        var cursor = ViewDescriptor.From(input, width: 20, height: 1).Cursor;

        Assert.Equal(0, cursor.Col);
    }

    // ── Horizontal scroll ─────────────────────────────────────────────────────

    private static string[] SimScreen(IWidget root, int width, int height)
    {
        var sim = new ConsoleForge.Tests.Rendering.TerminalSim(width, height);
        sim.Apply(new Renderer().Render(root, width, height, Theme.Dark, ColorProfile.TrueColor).Content);
        return [.. sim.Lines];
    }

    private static (string Line, CursorDescriptor Cursor) Typed(TextInput input, int width)
    {
        var root = new Container(Axis.Horizontal, [input with { Width = SizeConstraint.Fixed(width) }, new TextBlock("|")]);
        var view = new Renderer().Render(root, width + 1, 1, Theme.Dark, ColorProfile.TrueColor);
        var sim = new ConsoleForge.Tests.Rendering.TerminalSim(width + 1, 1);
        sim.Apply(view.Content);
        return (sim.Lines[0], view.Cursor);
    }

    [Fact]
    public void TypingPastTheWidth_ScrollsToKeepTheCursorInView()
    {
        // The text was cut at the box's width and the cursor pinned to its edge, so
        // everything typed past the width went in unseen.
        var (line, cursor) = Typed(new TextInput("abcdefghijkl", cursorPosition: 12) { HasFocus = true }, 6);
        Assert.Equal("hijkl |", line);
        Assert.Equal(5, cursor.Col); // the box's last column, never the neighbour's
    }

    [Fact]
    public void CursorInsideTheWidth_DoesNotScroll()
    {
        var (line, cursor) = Typed(new TextInput("abcdefghijkl", cursorPosition: 2) { HasFocus = true }, 6);
        Assert.Equal("abcdef|", line);
        Assert.Equal(2, cursor.Col);
    }

    [Fact]
    public void Unfocused_ShowsTheStart()
        => Assert.Equal("abcdef|", Typed(new TextInput("abcdefghijkl", cursorPosition: 12), 6).Line);

    [Fact]
    public void WideText_ScrollsByColumns()
    {
        var (line, cursor) = Typed(new TextInput("中文中文中文", cursorPosition: 6) { HasFocus = true }, 6);
        Assert.Equal(" 中文 |", line); // 中文中文中文 is 12 columns; the window is the last 5 + cursor
        Assert.Equal(5, cursor.Col);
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
        var state = new TextInputState("hello", cursor: 3, anchor: 1);
        Assert.Equal(1, new TextInput(state).SelectionAnchor);
    }

    [Fact]
    public void Update_ShiftArrow_Selects_LikeTheState()
    {
        var input = new TextInput(new TextInputState("hello", cursor: 1));
        var key = new KeyMsg(ConsoleKey.RightArrow, null, Shift: true);

        var (next, _) = input.Update(key);

        var selected = (TextInput)next;
        Assert.Equal(1, selected.SelectionAnchor);
        Assert.Equal(2, selected.CursorPosition);
    }

    [Fact]
    public void Update_Typing_ReplacesTheSelection_AndClearsTheAnchor()
    {
        var input = new TextInput(new TextInputState("hello", cursor: 3, anchor: 1));
        var (next, _) = input.Update(new KeyMsg(ConsoleKey.X, 'x'));
        var edited = (TextInput)next;
        Assert.Equal("hxlo", edited.Value);
        Assert.Null(edited.SelectionAnchor);
    }

    [Fact]
    public void Render_Focused_DrawsTheSelectedCellsReversed()
    {
        var input = new TextInput(new TextInputState("hello", cursor: 4, anchor: 1)) { HasFocus = true };
        var (text, reversed) = Draw(input, 10, 1);
        Assert.StartsWith("hello", text);
        Assert.Equal([false, true, true, true, false], reversed.Take(5));
    }

    [Fact]
    public void Render_NotFocused_DrawsNoSelection()
    {
        var input = new TextInput(new TextInputState("hello", cursor: 4, anchor: 1));
        Assert.DoesNotContain(true, Draw(input, 10, 1).Reversed);
    }

    [Fact]
    public void Render_WideGlyphs_SelectionCoversTheirColumns()
    {
        var input = new TextInput(new TextInputState("a\u4E2D\u6587b", cursor: 3, anchor: 1)) { HasFocus = true };
        var ctx = new WriteRecorder(10, 1);
        input.Render(ctx);
        var selected = Assert.Single(ctx.Writes, w => w.Style == Theme.Default.BaseStyle.Reverse());
        Assert.Equal((1, "\u4E2D\u6587"), (selected.Col, selected.Text));
    }

    [Fact]
    public void Render_ScrolledSelection_StaysAlignedWithTheText()
    {
        // 10 columns, cursor at the end of 20 characters: the cursor takes the last column,
        // so the box shows the last nine characters.
        var input = new TextInput(new TextInputState("abcdefghijklmnopqrst", cursor: 20, anchor: 17)) { HasFocus = true };
        var (text, reversed) = Draw(input, 10, 1);
        Assert.Equal("lmnopqrst ", text);
        Assert.Equal([false, false, false, false, false, false, true, true, true, false], reversed);
    }


    // ── MaskChar ──────────────────────────────────────────────────────────────

    [Fact]
    public void Mask_DrawsOneMaskPerGrapheme_NotTheText()
    {
        // An emoji family is 11 UTF-16 units and 2 columns; a combining sequence is 2 units.
        var input = new TextInput("a\U0001F468\u200D\U0001F469\u200D\U0001F467e\u0301") { MaskChar = '*' };
        var (text, _) = Draw(input, 10, 1);
        Assert.Equal("***       ", text);
    }

    [Fact]
    public void Mask_Unset_DrawsTheText()
    {
        Assert.StartsWith("abc", Draw(new TextInput("abc"), 10, 1).Text);
    }

    [Fact]
    public void Mask_EmptyValue_StillShowsThePlaceholder()
    {
        var (text, _) = Draw(new TextInput("", "password") { MaskChar = '*' }, 10, 1);
        Assert.StartsWith("password", text);
    }

    [Fact]
    public void Mask_CursorSitsAfterTheMasksBeforeIt_WhateverTheRealWidths()
    {
        // "中a" is three real columns and two masks: cursor after both is column 2, not 3.
        var (line, cursor) = Typed(new TextInput("\u4E2Da", cursorPosition: 2) { MaskChar = '*', HasFocus = true }, 10);
        Assert.Equal("**        |", line);
        Assert.Equal(2, cursor.Col);
    }

    [Fact]
    public void Mask_CursorBetweenGraphemes_CountsClustersNotUnits()
    {
        var value = "e\u0301x"; // 3 units, 2 graphemes
        var (_, cursor) = Typed(new TextInput(value, cursorPosition: 2) { MaskChar = '*', HasFocus = true }, 10);
        Assert.Equal(1, cursor.Col);
    }

    [Fact]
    public void Mask_CursorInsideAGrapheme_DoesNotRunPastTheLastMask()
    {
        // Found by the render fuzz: a cursor set between the halves of a family emoji counted
        // the halves as two graphemes and indexed past the mask string.
        var family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        var input = new TextInput("\t" + family, cursorPosition: 8) { MaskChar = '*', HasFocus = true, SelectionAnchor = 0 };
        var (line, cursor) = Typed(input, 6);
        Assert.Equal("**    |", line);
        Assert.Equal(2, cursor.Col);
    }

    [Fact]
    public void Mask_ScrollsByMaskColumns()
    {
        // Eight wide glyphs are 16 columns unmasked; masked they are 8, which fits in 10.
        var wide = "\u4E2D\u6587\u4E2D\u6587\u4E2D\u6587\u4E2D\u6587";
        var (fits, fitsCursor) = Typed(new TextInput(wide, cursorPosition: 8) { MaskChar = '*', HasFocus = true }, 10);
        Assert.Equal("********  |", fits);
        Assert.Equal(8, fitsCursor.Col);

        var (line, cursor) = Typed(new TextInput(wide, cursorPosition: 8) { MaskChar = '*', HasFocus = true }, 5);
        Assert.Equal("**** |", line); // scrolled so the cursor takes the last column
        Assert.Equal(4, cursor.Col);
    }

    [Fact]
    public void Mask_SelectionReversesTheMasksOfTheSelectedGraphemes()
    {
        var state = new TextInputState("\u4E2Dxy\u00E9z", cursor: 3, anchor: 1);
        var input = new TextInput(state) { MaskChar = '*', HasFocus = true };
        var (text, reversed) = Draw(input, 8, 1);
        Assert.Equal("*****   ", text);
        Assert.Equal([false, true, true, false], reversed.Take(4));
    }

    [Fact]
    public void Mask_Update_NeverReturnsAClipboardCommand_AndEditsTheRealValue()
    {
        var input = new TextInput(new TextInputState("secret", cursor: 6, anchor: 0)) { MaskChar = '*', HasFocus = true };

        var (copied, copyCmd) = input.Update(new KeyMsg(ConsoleKey.C, '\x03', Ctrl: true));
        var (cut, cutCmd) = input.Update(new KeyMsg(ConsoleKey.X, '\x18', Ctrl: true));
        var (typed, typeCmd) = input.Update(new KeyMsg(ConsoleKey.Q, 'q'));

        Assert.Null(copyCmd);
        Assert.Null(cutCmd);
        Assert.Null(typeCmd);
        Assert.Equal("secret", ((TextInput)copied).Value);
        Assert.Equal("secret", ((TextInput)cut).Value);
        Assert.Equal("q", ((TextInput)typed).Value);
        Assert.Equal('*', ((TextInput)typed).MaskChar);
    }
}
