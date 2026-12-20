using ConsoleForge.Tests.Rendering.Fuzz;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// <see cref="RenderFuzzTests"/> on a real terminal. <see cref="VirtualTerminal"/> measures
/// text as the renderer does, so there a wrong assumption is on both sides and cancels out;
/// here it does not.
/// </summary>
public sealed class RenderFuzzGhosttyTests
{
    [GhosttyFact]
    public void A_diffed_frame_leaves_ghostty_showing_what_a_full_redraw_would() =>
        RenderFuzz.Check(RenderPrograms.Fullscreen, tests: 200, program =>
        {
            var onGhostty = RenderFuzz.AssertMatchesFullRedraw(program, Ghostty);
            var onVirtual = RenderFuzz.AssertMatchesFullRedraw(program, FuzzTerminal.Virtual);

            // Both screens being consistent does not make them the same screen. One column
            // is left out: there ghostty never joins a code point to the cluster before it,
            // since it looks for one only when the cursor is past the first column.
            for (var i = 0; i < onGhostty.Count; i++)
            {
                if (onGhostty[i].Columns == 1) continue;
                RenderFuzz.AssertSame(onVirtual[i].WithLinksAsPresence(), onGhostty[i],
                    $"VirtualTerminal (left) and ghostty (right) differ at frame {i}");
            }
        });

    private static FuzzTerminal Ghostty(int width, int height)
    {
        // Mode 2027 on, as in DifferentialTests.
        var terminal = new GhosttyTerminal(width, height, graphemeClustering: true);
        return new FuzzTerminal(terminal, terminal.Snapshot, terminal.SimulateResize);
    }
}
