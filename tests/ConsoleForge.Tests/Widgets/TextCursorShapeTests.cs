using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using Shape = ConsoleForge.Layout.CursorShape;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// <see cref="TextInput"/> and <see cref="TextArea"/> pass their cursor shape and blink on
/// to the <see cref="CursorDescriptor"/> they place while focused.
/// </summary>
public class TextCursorShapeTests
{
    private static CursorDescriptor CursorOf(IWidget widget) =>
        new Renderer().Render(widget, 10, 3, Theme.Dark, ColorProfile.TrueColor).Cursor;

    private static TextInput Input => new("abc", cursorPosition: 2) { Height = SizeConstraint.Fixed(1) };
    private static TextArea Area => new(["abc"], cursorRow: 0, cursorCol: 2);

    [Fact]
    public void TextInput_passes_shape_and_blink_through()
    {
        var cursor = CursorOf(Input with { HasFocus = true, CursorShape = Shape.Bar, CursorBlink = true });

        Assert.Equal(Shape.Bar, cursor.Shape);
        Assert.True(cursor.Blink);
        Assert.True(cursor.Visible);
        Assert.Equal(2, cursor.Col);
    }

    [Fact]
    public void TextArea_passes_shape_and_blink_through()
    {
        var cursor = CursorOf(Area with { HasFocus = true, CursorShape = Shape.Underline, CursorBlink = true });

        Assert.Equal(Shape.Underline, cursor.Shape);
        Assert.True(cursor.Blink);
        Assert.True(cursor.Visible);
        Assert.Equal(2, cursor.Col);
    }

    [Fact]
    public void Defaults_leave_the_descriptor_as_it_was()
    {
        Assert.Equal(new CursorDescriptor(true, 2, 0), CursorOf(Input with { HasFocus = true }));
        Assert.Equal(new CursorDescriptor(true, 2, 0), CursorOf(Area with { HasFocus = true }));
        Assert.Equal(Shape.Default, Input.CursorShape);
        Assert.False(Input.CursorBlink);
        Assert.Equal(Shape.Default, Area.CursorShape);
        Assert.False(Area.CursorBlink);
    }

    [Fact]
    public void Unfocused_widgets_set_no_cursor_whatever_the_shape()
    {
        Assert.False(CursorOf(Input with { CursorShape = Shape.Bar, CursorBlink = true }).Visible);
        Assert.False(CursorOf(Area with { CursorShape = Shape.Bar, CursorBlink = true }).Visible);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Changing_only_the_shape_between_frames_sends_the_new_shape(bool area)
    {
        IWidget Make(Shape shape) => area
            ? Area with { HasFocus = true, CursorShape = shape }
            : Input with { HasFocus = true, CursorShape = shape };

        var terminal = new VirtualTerminal(10, 3);
        var renderer = new Renderer();
        foreach (var shape in new[] { Shape.Bar, Shape.Block })
        {
            renderer.Render(Make(shape), 10, 3, Theme.Dark, ColorProfile.TrueColor);
            renderer.Flush(terminal);
        }

        Assert.Equal([(Shape.Bar, false), (Shape.Block, false)], terminal.CursorShapeCalls);
    }
}
