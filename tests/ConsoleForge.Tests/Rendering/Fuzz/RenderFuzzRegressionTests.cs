using ConsoleForge.Layout;

namespace ConsoleForge.Tests.Rendering.Fuzz;

/// <summary>Programs the fuzzer shrank to, kept as tests of their own: the random ones change with the generator.</summary>
public sealed class RenderFuzzRegressionTests
{
    /// <summary>
    /// A dimming Modal's cells are the layer beneath, faint. A frame that replayed the Modal's
    /// panel from the cache kept the dim of content a step had since replaced.
    /// </summary>
    [Fact]
    public void A_dimmed_backdrop_is_not_replayed_over_content_that_changed() =>
        RenderFuzz.AssertMatchesFullRedraw(
            new RenderProgram(3, 1, 0, [new Stack(Axis.Vertical, [new Dialog(new Text("", 0, true), 0, 0, false, true)], 0, false, 0, 0, 0)],
                new Layers([new Stack(Axis.Vertical, [new Grid([0, 5, 8, 4, 3, 0], ["a", "b", "c"], 0, 0, 0, 0, false, 0, false)], 0, false, 0, 0, 0), new Panel(0)]),
                [
                    new Replace(2, new Text("x", 0, true)),
                ]),
            FuzzTerminal.Virtual);
}
