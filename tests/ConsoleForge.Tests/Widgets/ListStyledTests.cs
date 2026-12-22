using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;
using List = ConsoleForge.Widgets.List;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="List.StyledItems"/>: items drawn span by span, under the row's style.</summary>
public class ListStyledTests
{
    private static readonly Style Bold = Style.Default.Bold(true);

    private static readonly List Styled = new()
    {
        StyledItems = [StyledText.Of("one ", new StyledSpan("ERR", Bold)), StyledText.Of("two"), StyledText.Of("three")],
        SelectedIndex = 0,
    };

    private static ScreenSnapshot Draw(IWidget widget, int width = 12, int height = 3)
    {
        var terminal = new VirtualTerminal(width, height);
        var renderer = new Renderer();
        renderer.Render(widget, width, height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return terminal.Snapshot();
    }

    private static string Text(ScreenSnapshot screen, int row, int from, int count) =>
        string.Concat(Enumerable.Range(from, count).Select(c => screen[row, c].Grapheme));

    [Fact]
    public void A_styled_span_keeps_the_selected_rows_highlight()
    {
        var screen = Draw(Styled);

        Assert.Equal("one ERR", Text(screen, 0, 1, 7));
        var plain = screen[0, 1].Style.Attributes;
        var bold  = screen[0, 5].Style.Attributes;
        // The Dark theme's selected row is a background, not reverse video: the span keeps its own look.
        Assert.False(plain.HasFlag(CellAttributes.Inverse));
        Assert.False(plain.HasFlag(CellAttributes.Bold));
        Assert.False(bold.HasFlag(CellAttributes.Inverse));
        Assert.True(bold.HasFlag(CellAttributes.Bold));
        Assert.Equal(CellColor.FromRgb(0x2E, 0x3B, 0x52), screen[0, 1].Style.Background);
        Assert.Equal(CellColor.FromRgb(0x2E, 0x3B, 0x52), screen[0, 5].Style.Background);
    }

    [Fact]
    public void Styled_items_replace_Items()
    {
        var screen = Draw(Styled with { Items = ["x", "y", "z"] });
        Assert.Equal(["one ERR", "two    ", "three  "], Enumerable.Range(0, 3).Select(r => Text(screen, r, 1, 7)));
    }

    [Fact]
    public void An_item_is_cut_at_the_text_width()
    {
        var screen = Draw(Styled, width: 6);
        Assert.Equal("one E", Text(screen, 0, 1, 5));
    }

    [Fact]
    public async Task Enter_selects_the_items_plain_text()
    {
        var (_, cmd) = Styled.Update(new KeyMsg(ConsoleKey.Enter, null));
        var msg = Assert.IsType<ListItemSelectedMsg>(await cmd!());
        Assert.Equal("one ERR", msg.Item);
    }

    [Fact]
    public void Navigation_counts_the_styled_items()
    {
        var (next, _) = Styled.Update(new KeyMsg(ConsoleKey.End, null));
        Assert.Equal(2, ((List)next).SelectedIndex);
    }
}
