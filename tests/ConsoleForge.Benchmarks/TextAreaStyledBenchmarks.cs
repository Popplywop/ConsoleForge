using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

/// <summary>Cold frames of a <see cref="TextArea"/> drawn from <c>StyledLines</c>, as the plain ones in <see cref="TextAreaRenderBenchmarks"/>.</summary>
[MemoryDiagnoser]
public class TextAreaStyledBenchmarks
{
    private TextArea _plain = null!;
    private TextArea _styled = null!;
    private TextArea _styledSelected = null!;
    private readonly Renderer _renderer = new();

    [GlobalSetup]
    public void Setup()
    {
        var lines = Enumerable.Range(0, 60)
            .Select(i => $"    select col{i}, 'a string {i}' from dbo.table{i} where id = {i} -- trailing comment")
            .ToArray();
        var text = string.Join('\n', lines);
        var spans = new List<(int, int, Style)>();
        int at = 0;
        foreach (var line in lines)
        {
            spans.Add((at + 4, 6, Style.Default.Foreground(Color.Cyan).Bold()));
            spans.Add((at + 20, 12, Style.Default.Foreground(Color.Green)));
            spans.Add((at + line.IndexOf("--"), line.Length - line.IndexOf("--"), Style.Default.Italic()));
            at += line.Length + 1;
        }
        var styled = StyledText.Lines(text, spans);
        _plain = new TextArea(lines, 5, 12, 0) { HasFocus = true };
        _styled = _plain with { StyledLines = styled };
        _styledSelected = new TextArea(lines, 9, 70, 3) { HasFocus = true, SelectionAnchor = (4, 10), StyledLines = styled };
    }

    private string Cold(IWidget root)
    {
        _renderer.Invalidate();
        return _renderer.Render(root, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>The plain frame, for the ratio.</summary>
    [Benchmark(Baseline = true)]
    public string Plain_Cold() => Cold(_plain);

    /// <summary>The same text, highlighted.</summary>
    [Benchmark]
    public string Styled_Cold() => Cold(_styled);

    /// <summary>Highlighted, with a selection and a sideways scroll.</summary>
    [Benchmark]
    public string StyledSelectedScrolled_Cold() => Cold(_styledSelected);
}
