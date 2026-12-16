using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Rendering.Fuzz;

/// <summary>
/// Random sequences of frames through one renderer. <see cref="IncrementalRedrawTests"/>
/// checks the same invariant on pairs of frames someone thought of; these look for the ones
/// nobody did.
/// </summary>
/// <remarks>
/// A failure prints the shrunk program as C#. Keep it as a test of its own here, passed to
/// <see cref="RenderFuzz.AssertMatchesFullRedraw"/>: the random programs change whenever the
/// generator does.
/// </remarks>
public sealed class RenderFuzzTests
{
    private const int Tests = 2000;

    [Fact]
    public void A_diffed_frame_leaves_the_screen_a_full_redraw_would() =>
        RenderFuzz.Check(RenderPrograms.Fullscreen, Tests,
            program => RenderFuzz.AssertMatchesFullRedraw(program, FuzzTerminal.Virtual));

    /// <summary>
    /// Emitting too much looks the same on screen, so the test above cannot see it: a
    /// renderer that repainted every cell every frame would pass.
    /// </summary>
    [Fact]
    public void Drawing_an_unchanged_view_again_emits_nothing() =>
        RenderFuzz.Check(RenderPrograms.Fullscreen, Tests, program =>
        {
            var run = new FuzzRun(program);
            using var terminal = FuzzTerminal.Virtual(program.Width, program.Height);
            foreach (var step in (Step[])[new Redraw(), .. program.Steps])
            {
                run.Apply(step, terminal);
                run.Draw(run.Renderer, terminal.Terminal);
                Assert.Equal("", run.Draw(run.Renderer, terminal.Terminal));
            }
        });

    /// <summary>
    /// An inline viewport as tall as its content, some rows down a screen with text above
    /// it: every frame must leave that text alone, or scroll it up by exactly the rows the
    /// viewport needs, and leave nothing of a taller frame below.
    /// </summary>
    [Fact]
    public void An_inline_frame_changes_only_its_own_rows() =>
        RenderFuzz.Check(RenderPrograms.Inline, Tests, program =>
        {
            const int screenRows = 10;
            var run = new FuzzRun(program);
            run.Renderer.UseInlineViewport(sizeToContent: true);
            using var terminal = FuzzTerminal.Virtual(program.Width, screenRows);

            // As many rows as the program has steps, so viewports start at different heights.
            var above = Enumerable.Range(0, program.Steps.Length).Select(i => $"row {i}").ToList();
            foreach (string line in above) terminal.Terminal.Write(line + "\r\n");

            Frame("the first frame");
            for (var i = 0; i < program.Steps.Length; i++)
            {
                run.Apply(program.Steps[i], terminal);
                if (i % 3 == 2)
                {
                    run.Renderer.PrintAbove(StyledText.Of($"line {i}"), ColorProfile.TrueColor);
                    above.Add($"line {i}");
                }
                Frame($"step {i}, {program.Steps[i]}");
            }

            void Frame(string when)
            {
                run.Draw(run.Renderer, terminal.Terminal);

                // Rows scrolled off the top do not come back when a later frame is shorter.
                Assert.True(run.Renderer.TryGetLastFrame(out var root, out var layout));
                int height = layout.GetRegion(root)!.Value.Height;
                above.RemoveRange(0, Math.Max(0, above.Count - (screenRows - height)));

                using var blank = FuzzTerminal.Virtual(program.Width, screenRows);
                foreach (string line in above) blank.Terminal.Write(line + "\r\n");
                var fresh = new Renderer();
                fresh.UseInlineViewport(sizeToContent: true);
                run.Draw(fresh, blank.Terminal);

                RenderFuzz.AssertSame(blank.Snapshot(), terminal.Snapshot(),
                    $"a first frame (left) and the diffed frame (right) differ after {when}");
            }
        });
}
