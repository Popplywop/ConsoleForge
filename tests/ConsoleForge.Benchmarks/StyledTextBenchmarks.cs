using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

/// <summary>
/// A <see cref="TextBlock"/> drawn from <see cref="StyledText"/> against the same
/// characters drawn as plain text, in one class so the ratio is computed against identical
/// machine state.
/// </summary>
/// <remarks>
/// The styled path wraps by ranges and writes one run per span per line, so its cost over
/// plain text is the span bookkeeping and the extra writes. Twenty paragraphs that wrap
/// make both of those show; a single short line would hide them under frame overhead.
/// </remarks>
[MemoryDiagnoser]
public class StyledTextBenchmarks
{
    private const int W = 80;
    private const int H = 24;

    private IWidget _plain = null!;
    private IWidget _styled = null!;
    private IWidget _unstyled = null!;
    private IWidget _wordWrapped = null!;
    private Renderer _wordWrappedRenderer = null!;
    private Renderer _plainRenderer = null!;
    private Renderer _styledRenderer = null!;
    private Renderer _unstyledRenderer = null!;

    [GlobalSetup]
    public void Setup()
    {
        var bold = Style.Default.Bold();
        var red = Style.Default.Foreground(Color.Red);

        var plainRows = new List<IWidget>();
        var styledRows = new List<IWidget>();
        var unstyledRows = new List<IWidget>();
        var wordRows = new List<IWidget>();
        for (int i = 0; i < 12; i++)
        {
            var styled = StyledText.Of(
                $"Build {i:D2} ", new StyledSpan("failed", red), " in ",
                new StyledSpan("ConsoleForge.Tests", bold),
                " after 1329 tests; see the log for the full output of the run");
            styledRows.Add(new TextBlock(styled) { Height = SizeConstraint.Fixed(2) });
            unstyledRows.Add(new TextBlock(new StyledText(styled.Spans.Select(s => new StyledSpan(s.Text))))
                { Height = SizeConstraint.Fixed(2) });
            wordRows.Add(new TextBlock(styled.PlainText) { WordWrap = true, Height = SizeConstraint.Fixed(2) });
            plainRows.Add(new TextBlock(styled.PlainText) { Height = SizeConstraint.Fixed(2) });
        }

        _plain = new Container(Axis.Vertical, [.. plainRows]);
        _styled = new Container(Axis.Vertical, [.. styledRows]);
        _unstyled = new Container(Axis.Vertical, [.. unstyledRows]);
        _wordWrapped = new Container(Axis.Vertical, [.. wordRows]);
        _wordWrappedRenderer = new Renderer();
        _plainRenderer = new Renderer();
        _unstyledRenderer = new Renderer();
        _styledRenderer = new Renderer();
    }

    private static string ColdFrame(Renderer renderer, IWidget root)
    {
        renderer.Invalidate();
        return renderer.Render(root, W, H, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>Twelve wrapping paragraphs as plain text.</summary>
    [Benchmark(Baseline = true)]
    public string Plain_Cold() => ColdFrame(_plainRenderer, _plain);

    /// <summary>
    /// The same five spans with no styles: the span bookkeeping alone, without the colour
    /// and bold changes that make the styled frame longer.
    /// </summary>
    [Benchmark]
    public string Unstyled_Cold() => ColdFrame(_unstyledRenderer, _unstyled);

    /// <summary>The same paragraphs with five spans each, two of them styled.</summary>
    [Benchmark]
    public string Styled_Cold() => ColdFrame(_styledRenderer, _styled);

    /// <summary>The plain paragraphs with <c>WordWrap</c> on: the same frame, broken at spaces.</summary>
    [Benchmark]
    public string WordWrap_Cold() => ColdFrame(_wordWrappedRenderer, _wordWrapped);
}
