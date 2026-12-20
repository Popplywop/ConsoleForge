using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// A real terminal's reading of the OSC 8 runs the renderer emits: which cells it takes as a
/// link, across a wrap, a change of target and a diffed frame. ghostty reports whether a
/// cell has a link, not where it leads, so the snapshot holds a stand-in for the target.
/// </summary>
public sealed class GhosttyHyperlinkTests
{
    private static readonly Style A = Style.Default.Link("https://example.com/a");
    private static readonly Style B = Style.Default.Link("https://example.com/b");

    private static bool[] LinkedColumns(ScreenSnapshot screen, int row) =>
        [.. Enumerable.Range(0, screen.Columns).Select(c => screen[row, c].Style.Link is not null)];

    private static ScreenSnapshot Draw(Renderer renderer, GhosttyTerminal terminal, IWidget root)
    {
        renderer.Render(root, terminal.Width, terminal.Height, Theme.Default, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        terminal.Flush();
        return terminal.Snapshot();
    }

    [GhosttyFact]
    public void Only_the_linked_cells_are_links()
    {
        using var terminal = new GhosttyTerminal(12, 2, graphemeClustering: true);
        terminal.EnterAlternateScreen();
        var screen = Draw(new Renderer(), terminal,
            new TextBlock(StyledText.Of("see ", new StyledSpan("docs", A), " now")));

        Assert.Equal(
            [false, false, false, false, true, true, true, true, false, false, false, false],
            LinkedColumns(screen, 0));
    }

    [GhosttyFact]
    public void A_link_on_wrapped_text_stops_at_the_row_end_and_resumes_on_the_next()
    {
        using var terminal = new GhosttyTerminal(5, 3, graphemeClustering: true);
        terminal.EnterAlternateScreen();
        var screen = Draw(new Renderer(), terminal, new TextBlock(StyledText.Of("ab ", new StyledSpan("cdef", A), " gh")));

        Assert.Equal([false, false, false, true, true], LinkedColumns(screen, 0));
        Assert.Equal([true, true, false, false, false], LinkedColumns(screen, 1));
    }

    [GhosttyFact]
    public void A_diffed_frame_that_changes_only_the_target_keeps_the_cells_linked_and_removing_it_clears_them()
    {
        using var terminal = new GhosttyTerminal(8, 1, graphemeClustering: true);
        terminal.EnterAlternateScreen();
        var renderer = new Renderer();
        Draw(renderer, terminal, new TextBlock("ab", A));
        var changed = Draw(renderer, terminal, new TextBlock("ab", B));
        Assert.Equal([true, true, false, false, false, false, false, false], LinkedColumns(changed, 0));

        var removed = Draw(renderer, terminal, new TextBlock("ab"));
        Assert.DoesNotContain(true, LinkedColumns(removed, 0));
    }
}
