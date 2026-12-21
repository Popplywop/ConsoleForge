using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Benchmarks;

/// <summary>
/// A table wider than its region, the shape of a query result: 1,000 rows by 40 columns in
/// 80x24. The baseline is fixed widths from column 0 with no cursor; the others add what
/// horizontal scrolling costs per frame — measuring auto columns over the visible rows,
/// finding the first column, and drawing the cursor cell and edge markers. Driven through
/// <see cref="Renderer"/>, the path an application runs.
/// </summary>
[MemoryDiagnoser]
public class WideTableBenchmarks
{
    private IWidget _fixed = null!;
    private IWidget _scrolled = null!;
    private IWidget _auto = null!;
    private Renderer _warmFixed = null!;
    private Renderer _warmScrolled = null!;
    private Renderer _warmAuto = null!;
    private Renderer _cold = null!;

    [GlobalSetup]
    public void Setup()
    {
        var rows = Enumerable.Range(0, 1000)
            .Select(r => (IReadOnlyList<string>)[.. Enumerable.Range(0, 40).Select(c => $"{r:D3}.{c:D2}")])
            .ToArray();
        // Equal widths: "000.00" and a padding column each side.
        _fixed = new Table([.. Enumerable.Range(0, 40).Select(c => new TableColumn($"h{c}", 8))], rows, selectedIndex: 3);
        _scrolled = new Table([.. Enumerable.Range(0, 40).Select(c => new TableColumn($"h{c}", 8))], rows, selectedIndex: 3)
        {
            SelectedColumn = 17,
            ColumnOffset = 12,
        };
        _auto = new Table([.. Enumerable.Range(0, 40).Select(c => TableColumn.Auto($"h{c}"))], rows, selectedIndex: 3)
        {
            SelectedColumn = 17,
            ColumnOffset = 12,
        };
        _warmFixed = Prime(_fixed);
        _warmScrolled = Prime(_scrolled);
        _warmAuto = Prime(_auto);
        _cold = Prime(_fixed);
    }

    private static Renderer Prime(IWidget root)
    {
        var renderer = new Renderer();
        renderer.Render(root, 80, 24, Theme.Default, ColorProfile.TrueColor);
        return renderer;
    }

    private static string Frame(Renderer renderer, IWidget root) =>
        renderer.Render(root, 80, 24, Theme.Default, ColorProfile.TrueColor).Content;

    private static string Cold(Renderer renderer, IWidget root)
    {
        renderer.Invalidate();
        return Frame(renderer, root);
    }

    /// <summary>Cold frame, fixed widths from the first column.</summary>
    [Benchmark(Baseline = true)]
    public string Cold_Fixed() => Cold(_cold, _fixed);

    /// <summary>Cold frame, fixed widths, scrolled with a cursor cell and markers.</summary>
    [Benchmark]
    public string Cold_Scrolled() => Cold(_cold, _scrolled);

    /// <summary>Cold frame, auto-width columns, scrolled with a cursor cell and markers.</summary>
    [Benchmark]
    public string Cold_AutoScrolled() => Cold(_cold, _auto);

    /// <summary>Nothing changed: the render pass still runs, the diff emits nothing.</summary>
    [Benchmark]
    public string Warm_Fixed() => Frame(_warmFixed, _fixed);

    /// <summary>Nothing changed, scrolled with a cursor.</summary>
    [Benchmark]
    public string Warm_Scrolled() => Frame(_warmScrolled, _scrolled);

    /// <summary>Nothing changed, auto-width and scrolled.</summary>
    [Benchmark]
    public string Warm_AutoScrolled() => Frame(_warmAuto, _auto);
}
