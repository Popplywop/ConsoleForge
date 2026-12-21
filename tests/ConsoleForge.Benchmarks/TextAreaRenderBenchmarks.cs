using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

/// <summary>
/// Cold frames of a <see cref="TextArea"/> at 80x24: plain lines, and with a selection and a
/// sideways scroll. The plain path is what <c>StyledLines</c> must leave as it was.
/// </summary>
[MemoryDiagnoser]
public class TextAreaRenderBenchmarks
{
    private TextArea _plain = null!;
    private TextArea _selected = null!;
    private TextArea _gutter = null!;
    private readonly Renderer _renderer = new();

    [GlobalSetup]
    public void Setup()
    {
        var lines = Enumerable.Range(0, 60)
            .Select(i => $"    select col{i}, 'a string {i}' from dbo.table{i} where id = {i} -- trailing comment")
            .ToArray();
        _plain = new TextArea(lines, 5, 12, 0) { HasFocus = true };
        _selected = new TextArea(lines, 9, 70, 3) { HasFocus = true, SelectionAnchor = (4, 10) };
        _gutter = _plain with { LineNumbers = true, GutterMarkers = new Dictionary<int, StyledText> { [7] = StyledText.Of("!") } };
    }

    private string Cold(IWidget root)
    {
        _renderer.Invalidate();
        return _renderer.Render(root, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>Plain lines, no selection, no sideways scroll.</summary>
    [Benchmark(Baseline = true)]
    public string Plain_Cold() => Cold(_plain);

    /// <summary>Plain lines with a selection and the cursor past the width, so every line shifts.</summary>
    [Benchmark]
    public string PlainSelectedScrolled_Cold() => Cold(_selected);

    /// <summary>The plain frame with a line-number gutter and one marker: the opt-in path's cost.</summary>
    [Benchmark]
    public string Gutter_Cold() => Cold(_gutter);
}
