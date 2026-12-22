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

    /// <summary>
    /// A popup whose anchor key is nowhere draws nothing, so nothing marked the panel around
    /// it as depending on the layout; when a step brought the keyed widget in, the panel was
    /// replayed from the frame without the popup.
    /// </summary>
    [Fact]
    public void A_popup_in_a_stored_panel_appears_when_its_anchor_does() =>
        RenderFuzz.AssertMatchesFullRedraw(
            new RenderProgram(1, 2, 0, [new Text("", 0, true), new Editor("", 0, null, false, 0, 0, null), new Stack(Axis.Vertical, [new Hover(new Text("a", 0, true), 3, -1, 0, 0, 0, false, 0)], 0, false, 0, 0, 0)],
                new Box("", new Text("", 0, true), 0, true, "x", "", "ab", 9, 0, true),
                [
                    new Cover(new Stack(Axis.Horizontal, [new Panel(2)], 0, false, 0, 0, 0)),
                    new Replace(6, new Panel(1)),
                ]),
            FuzzTerminal.Virtual);

    /// <summary>
    /// A search match that ends between the two halves of a flag (two regional indicators, four
    /// UTF-16 units) cut the glyph in two writes; the screen then kept a cell the frame believed
    /// it had painted. A run now ends at a cluster boundary.
    /// </summary>
    [Fact]
    public void A_match_ending_inside_a_flag_does_not_split_it() =>
        RenderFuzz.AssertMatchesFullRedraw(
            new RenderProgram(5, 1, 1, [],
                new Editor("\uD83C\uDDEF\uD83C\uDDF5", 0, null, false, 0, 0, null, 1, -1, false),
                [
                    new Show(new Text("", 0, true, false)),
                ]),
            FuzzTerminal.Virtual);
}
