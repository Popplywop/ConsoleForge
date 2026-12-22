using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

/// <summary>
/// Frames of a keyed <see cref="Tree"/> of 10,100 open rows at 80x30, through <see cref="Renderer"/>:
/// cold (full redraw), warm (the same widget again), and moving (the selection steps between
/// two states, so the widget differs every frame, as it does while the user holds Down).
/// The baseline of each group is a <see cref="List"/> of the same number of rows, which does the
/// same work per visible row without guides, glyphs or details.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class TreeRenderBenchmarks
{
    private IWidget _tree = null!;
    private IWidget _treeNext = null!;
    private IWidget _list = null!;
    private IWidget _listNext = null!;
    private readonly Renderer _coldTree = new(), _warmTree = new(), _movingTree = new();
    private readonly Renderer _coldList = new(), _warmList = new(), _movingList = new();
    private bool _flip;

    [GlobalSetup]
    public void Setup()
    {
        var roots = Enumerable.Range(0, 100).Select(r => new TreeNode($"r{r}", $"Root {r}")
        {
            Children = [.. Enumerable.Range(0, 100).Select(c => new TreeNode($"r{r}/c{c}", $"Child {c}") { Detail = $"{c}%" })],
        }).ToArray();
        var state = new TreeState(Enumerable.Range(0, 100).Select(r => $"r{r}"), "r50/c10").WithViewport(30, roots);
        var next = state.HandleKey(new KeyMsg(ConsoleKey.DownArrow, null), roots).State;
        _tree = new Tree(roots, state) { FocusKey = "t", HasFocus = true };
        _treeNext = new Tree(roots, next) { FocusKey = "t", HasFocus = true };

        var items = Enumerable.Range(0, 10_100).Select(i => $"Item {i:D5}").ToArray();
        int at = state.Rows(roots).IndexOf("r50/c10");
        _list = new List(items, at, scrollOffset: state.ScrollOffset) { FocusKey = "t", HasFocus = true };
        _listNext = new List(items, at + 1, scrollOffset: next.ScrollOffset) { FocusKey = "t", HasFocus = true };

        Render(_warmTree, _tree);
        Render(_warmList, _list);
        Render(_movingTree, _tree);
        Render(_movingList, _list);
    }

    private static string Render(Renderer r, IWidget w) => r.Render(w, 80, 30, Theme.Default, ColorProfile.TrueColor).Content;

    [Benchmark(Baseline = true), BenchmarkCategory("Cold")]
    public string Cold_List() { _coldList.Invalidate(); return Render(_coldList, _list); }

    [Benchmark, BenchmarkCategory("Cold")]
    public string Cold_Tree() { _coldTree.Invalidate(); return Render(_coldTree, _tree); }

    [Benchmark(Baseline = true), BenchmarkCategory("Warm")]
    public string Warm_List() => Render(_warmList, _list);

    [Benchmark, BenchmarkCategory("Warm")]
    public string Warm_Tree() => Render(_warmTree, _tree);

    [Benchmark(Baseline = true), BenchmarkCategory("Moving")]
    public string Moving_List() => Render(_movingList, (_flip = !_flip) ? _listNext : _list);

    [Benchmark, BenchmarkCategory("Moving")]
    public string Moving_Tree() => Render(_movingTree, (_flip = !_flip) ? _treeNext : _tree);
}
