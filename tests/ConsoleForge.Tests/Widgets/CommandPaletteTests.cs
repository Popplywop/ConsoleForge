using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

public class CommandPaletteTests
{
    // `left` puts the palette away from the screen's edge, as a dialog in the middle of a window is.
    private sealed class GridContext(int width, int height, int left = 0) : IRenderContext
    {
        public Region Region { get; } = new(left, 0, width, height);
        public Theme Theme => Theme.Default;
        public ColorProfile ColorProfile => ColorProfile.TrueColor;
        public ResolvedLayout Layout { get; } = new();
        public CursorDescriptor? Cursor { get; private set; }

        private readonly char[][] _grid = Enumerable.Range(0, height).Select(_ => Enumerable.Repeat(' ', width).ToArray()).ToArray();
        private readonly Style[][] _styles = Enumerable.Range(0, height).Select(_ => new Style[width]).ToArray();

        public string Row(int row) => new string(_grid[row]).TrimEnd();
        public Style StyleAt(int col, int row) => _styles[row][col];

        public void Write(int col, int row, string text, Style style)
        {
            col -= left;
            for (int i = 0; i < text.Length; i++)
            {
                Assert.InRange(col + i, 0, width - 1);
                _grid[row][col + i] = text[i];
                _styles[row][col + i] = style;
            }
        }

        public void WriteRawEscape(Region region, IRawEscapePayload payload) { }
        public void SetCursorDescriptor(CursorDescriptor cursor) => Cursor = cursor;
    }

    private static CommandPaletteState State(int rows = 8) => CommandPaletteState.From(
        new KeyMap()
            .On(new KeyBinding("ctrl+s", "Save file", KeyPattern.WithCtrl(ConsoleKey.S)), Cmd.Quit())
            .On(new KeyBinding("q", "Quit", KeyPattern.OfChar('q')), Cmd.Quit()),
        rows);

    private static GridContext Render(CommandPalette p, int w = 30, int h = 6)
    {
        var ctx = new GridContext(w, h);
        p.Render(ctx);
        return ctx;
    }

    [Fact]
    public void Draws_the_query_then_description_and_key_rows()
    {
        var ctx = Render(new CommandPalette(State()));
        Assert.Equal(">", ctx.Row(0));
        Assert.Equal(" Save file             ctrl+s", ctx.Row(1));
        Assert.Equal(" Quit                       q", ctx.Row(2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(25)]
    [InlineData(200)]
    public void A_command_without_a_key_is_drawn_whole_wherever_the_palette_is(int left)
    {
        var state = CommandPaletteState.From([new CommandPaletteEntry("", "switch database, the whole", Cmd.Quit()), new CommandPaletteEntry("F6", "switch pane", Cmd.Quit())]);
        var ctx = new GridContext(28, 3, left);
        new CommandPalette(state).Render(ctx);
        Assert.Equal(" switch database, the whole", ctx.Row(1));
        Assert.Equal(" switch pane             F6", ctx.Row(2));
    }

    [Fact]
    public void Highlights_the_selected_row()
    {
        var state = CommandPaletteState.From(new KeyMap()
            .On(new KeyBinding("a", "Alpha", KeyPattern.OfChar('a')), Cmd.Quit())
            .On(new KeyBinding("b", "Beta", KeyPattern.OfChar('b')), Cmd.Quit())).Handle(new KeyMsg(ConsoleKey.DownArrow, null)).Next!;

        var ctx = Render(new CommandPalette(state));
        var expected = Style.Default.Reverse(true).Inherit(Theme.Default.BaseStyle);
        Assert.NotEqual(expected, ctx.StyleAt(2, 1));
        Assert.Equal(expected, ctx.StyleAt(2, 2));
    }

    [Fact]
    public void Reverses_text_selected_in_the_query()
    {
        var state = State().WithQuery("save");
        state = state.Handle(new KeyMsg(ConsoleKey.LeftArrow, null, Shift: true)).Next!;
        state = state.Handle(new KeyMsg(ConsoleKey.LeftArrow, null, Shift: true)).Next!;

        var ctx = Render(new CommandPalette(state));
        Assert.Equal("> save", ctx.Row(0));
        var reversed = Style.Default.Inherit(Theme.Default.BaseStyle).Reverse();
        Assert.NotEqual(reversed, ctx.StyleAt(3, 0));
        Assert.Equal(reversed, ctx.StyleAt(4, 0));
        Assert.Equal(reversed, ctx.StyleAt(5, 0));
    }

    [Fact]
    public void Shows_only_matches_and_the_cursor_after_the_query()
    {
        var state = State().Handle(new KeyMsg(ConsoleKey.NoName, 'q')).Next!;
        var ctx = Render(new CommandPalette(state));
        Assert.Equal("> q", ctx.Row(0));
        Assert.Equal(" Quit                       q", ctx.Row(1));
        Assert.Equal("", ctx.Row(2));
        Assert.Equal(3, ctx.Cursor!.Value.Col);
    }

    [Fact]
    public void Says_so_when_nothing_matches()
    {
        var state = State().Handle(new KeyMsg(ConsoleKey.NoName, 'z')).Next!;
        Assert.Equal(" no matches", Render(new CommandPalette(state)).Row(1));
    }

    [Fact]
    public void Draws_the_scrolled_window()
    {
        var entries = Enumerable.Range(0, 10).Select(i => new CommandPaletteEntry("", $"item {i}", Cmd.Quit())).ToList();
        var state = CommandPaletteState.From(entries, visibleRows: 3);
        for (int i = 0; i < 5; i++) state = state.Handle(new KeyMsg(ConsoleKey.DownArrow, null)).Next!;

        var ctx = Render(new CommandPalette(state), h: 4);
        Assert.Equal(" item 3", ctx.Row(1));
        Assert.Equal(" item 5", ctx.Row(3));
    }

    [Fact]
    public void Measures_the_query_row_plus_the_visible_rows()
    {
        var size = new CommandPalette(State()).Measure(80, 40);
        Assert.Equal(3, size.Height);
        Assert.Equal(" Save file  ctrl+s ".Length, size.Width);
        Assert.Equal(2, new CommandPalette(State()).Measure(80, 2).Height);
    }

    [Fact]
    public void Tiny_regions_do_not_throw()
    {
        foreach (var (w, h) in new[] { (0, 0), (1, 1), (3, 2), (8, 1) })
            Render(new CommandPalette(State()), w, h);
    }
}
