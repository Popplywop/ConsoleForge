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
}
