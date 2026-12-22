using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

/// <summary>
/// Frames of titled BorderBoxes and of a Modal over a busy layout: the two widgets whose
/// Render changed when border titles and the backdrop dim arrived. Written against the
/// API that existed before them, so one run on the old tree and one on the new answers
/// whether the options cost anything while off.
/// </summary>
[MemoryDiagnoser]
public class BorderBoxRenderBenchmarks
{
    private IWidget _titled = null!;
    private IWidget _modalOverLayout = null!;
    private Renderer _coldTitled = null!, _warmTitled = null!;
    private Renderer _coldModal = null!, _warmModal = null!;

    [GlobalSetup]
    public void Setup()
    {
        // Six titled boxes side by side: a title per edge is where the per-frame cost is.
        _titled = new Container(Axis.Horizontal, [.. Enumerable.Range(0, 6).Select(i =>
            (IWidget)new BorderBox($"Panel {i}", new TextBlock($"body {i}"),
                Style.Default.BorderForeground(Color.Cyan)))]);

        var rows = new Container(Axis.Vertical, [.. Enumerable.Range(0, 20)
            .Select(i => (IWidget)new TextBlock($"Item {i:D2} of the layout behind the dialog",
                style: Style.Default.Foreground(Color.Green)))]);
        _modalOverLayout = new ZStack([rows,
            new Modal("Confirm", new TextBlock("Are you sure?"), dialogWidth: 40, dialogHeight: 8)]);

        _coldTitled = Prime(_titled);
        _warmTitled = Prime(_titled);
        _coldModal  = Prime(_modalOverLayout);
        _warmModal  = Prime(_modalOverLayout);
    }

    private static Renderer Prime(IWidget root)
    {
        var renderer = new Renderer();
        renderer.Render(root, 120, 30, Theme.Default, ColorProfile.TrueColor);
        return renderer;
    }

    private static string Cold(Renderer renderer, IWidget root)
    {
        renderer.Invalidate();
        return renderer.Render(root, 120, 30, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>Cold: six titled BorderBoxes.</summary>
    [Benchmark(Baseline = true)]
    public string TitledBoxes_Cold() => Cold(_coldTitled, _titled);

    /// <summary>Warm-steady: six titled BorderBoxes, nothing changed.</summary>
    [Benchmark]
    public string TitledBoxes_WarmSteady() =>
        _warmTitled.Render(_titled, 120, 30, Theme.Default, ColorProfile.TrueColor).Content;

    /// <summary>Cold: a Modal stacked over twenty rows of text.</summary>
    [Benchmark]
    public string ModalOverLayout_Cold() => Cold(_coldModal, _modalOverLayout);

    /// <summary>Warm-steady: the same Modal stack, nothing changed.</summary>
    [Benchmark]
    public string ModalOverLayout_WarmSteady() =>
        _warmModal.Render(_modalOverLayout, 120, 30, Theme.Default, ColorProfile.TrueColor).Content;
}

/// <summary>
/// What the opt-in edge text and the dimmed backdrop cost when they are on. No baseline on
/// the old tree exists for these; read them against <see cref="BorderBoxRenderBenchmarks"/>.
/// </summary>
[MemoryDiagnoser]
public class BorderBoxEdgeBenchmarks
{
    private IWidget _edges = null!, _styledEdges = null!, _dimmed = null!;
    private Renderer _coldEdges = null!, _coldStyled = null!, _coldDimmed = null!;

    [GlobalSetup]
    public void Setup()
    {
        _edges = new Container(Axis.Horizontal, [.. Enumerable.Range(0, 6).Select(i =>
            (IWidget)new BorderBox($"Panel {i}", new TextBlock($"body {i}"),
                Style.Default.BorderForeground(Color.Cyan))
            { TitleRight = "50 rows", Footer = "Ln 3", FooterRight = "UTF-8", TitlePadding = 1,
              TitleStyle = Style.Default.Bold() })]);
        _styledEdges = new Container(Axis.Horizontal, [.. Enumerable.Range(0, 6).Select(i =>
            (IWidget)new BorderBox("", new TextBlock($"body {i}"))
            { StyledTitle = StyledText.Of(new StyledSpan("Panel ", Style.Default.Bold()), new StyledSpan($"{i}")),
              StyledTitleRight = StyledText.Of(new StyledSpan("50 rows", Style.Default.Faint())) })]);
        var rows = new Container(Axis.Vertical, [.. Enumerable.Range(0, 20)
            .Select(i => (IWidget)new TextBlock($"Item {i:D2} of the layout behind the dialog",
                style: Style.Default.Foreground(Color.Green)))]);
        _dimmed = new ZStack([rows,
            new Modal("Confirm", new TextBlock("Are you sure?"), dialogWidth: 40, dialogHeight: 8)
            { Backdrop = ModalBackdrop.Dim }]);
        _coldEdges = Prime(_edges);
        _coldStyled = Prime(_styledEdges);
        _coldDimmed = Prime(_dimmed);
    }

    private static Renderer Prime(IWidget root)
    {
        var renderer = new Renderer();
        renderer.Render(root, 120, 30, Theme.Default, ColorProfile.TrueColor);
        return renderer;
    }

    private static string Cold(Renderer renderer, IWidget root)
    {
        renderer.Invalidate();
        return renderer.Render(root, 120, 30, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>Cold: six boxes with both titles, both footers, padding and a title style.</summary>
    [Benchmark(Baseline = true)]
    public string PlainEdgeText_Cold() => Cold(_coldEdges, _edges);

    /// <summary>Cold: six boxes with styled left and right titles.</summary>
    [Benchmark]
    public string StyledEdgeText_Cold() => Cold(_coldStyled, _styledEdges);

    /// <summary>Cold: the Modal stack with its backdrop dimmed.</summary>
    [Benchmark]
    public string DimmedModal_Cold() => Cold(_coldDimmed, _dimmed);
}
