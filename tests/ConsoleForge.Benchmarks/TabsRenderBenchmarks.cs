using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

/// <summary>
/// Frames of a <see cref="Tabs"/> with a keyed <see cref="List"/> body under a header, at
/// 80x24: cold (full redraw), and warm (the same tree again, so the widget cache is what is
/// measured). Tabs body layout moved into <c>ComputeBodyRegion</c>, so both paths run it.
/// </summary>
[MemoryDiagnoser]
public class TabsRenderBenchmarks
{
    private IWidget _tree = null!;
    private readonly Renderer _cold = new();
    private readonly Renderer _warm = new();

    [GlobalSetup]
    public void Setup()
    {
        var items = Enumerable.Range(0, 100).Select(i => $"Item {i:D3}").ToArray();
        _tree = new Container(Axis.Vertical,
        [
            new TextBlock("header") { Height = SizeConstraint.Fixed(1) },
            new Tabs(["One", "Two", "Three"], 1, new List(items) { FocusKey = "items" }) { FocusKey = "tabs" },
        ]);
        _warm.Render(_tree, 80, 24, Theme.Default, ColorProfile.TrueColor);
    }

    /// <summary>Everything redrawn.</summary>
    [Benchmark(Baseline = true)]
    public string Frame_Cold()
    {
        _cold.Invalidate();
        return _cold.Render(_tree, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>The same tree as the last frame.</summary>
    [Benchmark]
    public string Frame_Warm()
        => _warm.Render(_tree, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;
}
