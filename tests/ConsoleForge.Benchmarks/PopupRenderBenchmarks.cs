using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

/// <summary>
/// Frames of a <see cref="Popup"/> anchored by key and by text position to a
/// <see cref="TextArea"/>, over a layout, at 80x24: cold (full redraw) and warm (the same
/// tree again), against the same screen with no popup. The popup is laid out after the
/// rest of the tree and drawn afresh every frame, so the warm frame is where its cost shows.
/// </summary>
[MemoryDiagnoser]
public class PopupRenderBenchmarks
{
    private IWidget _withPopup = null!;
    private IWidget _without = null!;
    private readonly Renderer _cold = new();
    private readonly Renderer _warm = new();
    private readonly Renderer _warmWithout = new();

    [GlobalSetup]
    public void Setup()
    {
        var lines = Enumerable.Range(0, 60).Select(i => $"select column{i}, other{i} from table{i} where id = {i}").ToArray();
        IWidget Page() => new Container(Axis.Vertical,
        [
            new TextBlock("header") { Height = SizeConstraint.Fixed(1) },
            new Container(Axis.Horizontal,
            [
                new TextArea(lines) { FocusKey = "editor", HasFocus = true, CursorRow = 5, CursorCol = 12, LineNumbers = true },
                new List(lines) { Width = SizeConstraint.Fixed(24) },
            ]),
        ]);

        _without = new ZStack([Page()]);
        _withPopup = new ZStack([
            Page(),
            new Popup(new BorderBox(body: new List(["alpha", "beta", "gamma", "delta", "epsilon"], 1)), "editor")
            {
                AnchorText = (5, 7),
                AnchorCol = -1,
                ChildWidth = 16,
                ChildHeight = 7,
            },
        ]);
        _warm.Render(_withPopup, 80, 24, Theme.Default, ColorProfile.TrueColor);
        _warmWithout.Render(_without, 80, 24, Theme.Default, ColorProfile.TrueColor);
    }

    /// <summary>Everything redrawn, popup included.</summary>
    [Benchmark(Baseline = true)]
    public string Frame_Cold()
    {
        _cold.Invalidate();
        return _cold.Render(_withPopup, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>The same tree as the last frame, popup open.</summary>
    [Benchmark]
    public string Frame_Warm()
        => _warm.Render(_withPopup, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;

    /// <summary>The same tree as the last frame with no popup, for what the popup adds to a warm frame.</summary>
    [Benchmark]
    public string Frame_Warm_NoPopup()
        => _warmWithout.Render(_without, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;
}
