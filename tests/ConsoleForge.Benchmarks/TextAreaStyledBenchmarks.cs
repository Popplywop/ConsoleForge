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
    private TextArea _highlighted = null!;
    private TextArea _marked = null!;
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

        // Every "col" a match, the first of them current, over a selection and the cursor line.
        var matches = Enumerable.Range(0, lines.Length).Select(i => new TextHighlight(i, 11, 15 + i.ToString().Length)).ToArray();
        _highlighted = _styledSelected with { Highlights = matches, CurrentHighlight = 4, HighlightCursorLine = true };

        // The same, with a mark under part of every line and one to the edge on every other, as a
        // debugger's statement and a diagnostic would draw.
        var stopped = Style.Default.Background(Color.FromHex("#3D3410"));
        var marks = new List<TextMark>();
        for (int i = 0; i < lines.Length; i++)
        {
            marks.Add(new TextMark(i, 4, 10, stopped));
            if (i % 2 == 1) marks.Add(new TextMark(i, 20, TextMark.ToEnd, stopped));
        }
        _marked = _highlighted with { Marks = marks };
    }

    private string Cold(IWidget root, Theme? theme = null)
    {
        _renderer.Invalidate();
        return _renderer.Render(root, 80, 24, theme ?? Theme.Default, ColorProfile.TrueColor).Content;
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

    /// <summary>The same frame under a theme with highlight backgrounds, which merge a style per run.</summary>
    [Benchmark]
    public string StyledSelectedScrolled_Dark_Cold() => Cold(_styledSelected, Theme.Dark);

    /// <summary>Selection, a match on every line (one current) and the cursor line, under a theme.</summary>
    [Benchmark]
    public string SelectedWithMatchesAndCursorLine_Dark_Cold() => Cold(_highlighted, Theme.Dark);

    /// <summary>As above, with marks under the matches on every line.</summary>
    [Benchmark]
    public string SelectedWithMatchesMarksAndCursorLine_Dark_Cold() => Cold(_marked, Theme.Dark);
}
