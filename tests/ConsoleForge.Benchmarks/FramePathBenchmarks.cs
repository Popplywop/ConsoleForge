using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

/// <summary>
/// The two ways a steady-state frame gets produced, measured against each other.
/// </summary>
/// <remarks>
/// <para>
/// Every other render benchmark drives <see cref="ViewDescriptor.From"/>, which no
/// framework code calls: <see cref="Renderer"/> builds its descriptor directly. So the
/// path an application actually runs was unmeasured, and a change that removed the
/// per-frame layout allocation from it moved no benchmark at all.
/// </para>
/// <para>
/// Both variants live here with a baseline so BenchmarkDotNet computes the ratio against
/// identical machine state — the two-run diff that prompted this class put a 30-55% swing
/// on benchmarks the change could not reach.
/// </para>
/// </remarks>
[MemoryDiagnoser]
public class FramePathBenchmarks
{
    private const int Rows = 20;
    private const int W = 80;
    private const int H = 24;

    private IWidget _tree = null!;
    private RenderContext _ctx = null!;
    private Renderer _renderer = null!;
    private Renderer _inlineRenderer = null!;

    // Renderer.Flush into a real AnsiTerminal discarding its bytes: once with a terminal
    // that never answered the synchronized-output query, once with one that said it
    // supports mode 2026, so every frame is wrapped.
    private Renderer _flushRenderer = null!;
    private Renderer _syncRenderer = null!;
    private AnsiTerminal _plainTerminal = null!;
    private AnsiTerminal _syncTerminal = null!;

    [GlobalSetup]
    public void Setup()
    {
        _tree = new Container(Axis.Vertical, [.. Enumerable.Range(0, Rows)
            .Select(i => (IWidget)new TextBlock($"Item {i:D2}") { Height = SizeConstraint.Flex(1) })]);

        // Both paths start warm: a primed context for one, a renderer that has already
        // drawn a frame for the other. Cold-start costs are measured elsewhere.
        var layout = LayoutEngine.Resolve(_tree, W, H);
        var region = layout.GetRegion(_tree) ?? new Region(0, 0, W, H);
        _ctx = new RenderContext(region, Theme.Default, ColorProfile.TrueColor, layout);
        _tree.Render(_ctx);
        _ctx.ToAnsiFrame();

        _renderer = new Renderer();
        _renderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor);

        _inlineRenderer = new Renderer();
        _inlineRenderer.UseInlineViewport();
        _inlineRenderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor);

        _flushRenderer = new Renderer();
        _flushRenderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor);
        _syncRenderer = new Renderer();
        _syncRenderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor);

        _plainTerminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = Stream.Null, Input = Stream.Null, GetSize = () => new Size(W, H),
        });
        // The input stream holds a DECRPM saying 2026 is supported (reset); entering raw
        // mode starts the reader that takes it in, and the stream then ends.
        _syncTerminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = Stream.Null,
            Input = new MemoryStream("\x1b[?2026;2$y"u8.ToArray()),
            GetSize = () => new Size(W, H),
            OwnsRawMode = false,
        }) { KittyKeyboard = false };
        _syncTerminal.EnterRawMode();
        _syncTerminal.InputThread?.Join();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _plainTerminal.Dispose();
        _syncTerminal.Dispose();
    }

    /// <summary>What the benchmark suite has been measuring: a fresh layout every frame.</summary>
    [Benchmark(Baseline = true)]
    public string Frame_ViaViewDescriptor()
        => ViewDescriptor.From(_tree, existingCtx: _ctx, width: W, height: H).Content;

    /// <summary>What an application runs: the renderer's ping-ponged layout buffers.</summary>
    [Benchmark]
    public string Frame_ViaRenderer()
        => _renderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor).Content;

    /// <summary>The same, into an inline viewport: rows reached by relative cursor moves.</summary>
    [Benchmark]
    public string Frame_ViaRendererInline()
        => _inlineRenderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor).Content;

    /// <summary>A steady frame rendered and flushed to a terminal without mode 2026.</summary>
    [Benchmark]
    public void FrameAndFlush_Unsynchronized()
    {
        _flushRenderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor);
        _flushRenderer.Flush(_plainTerminal);
    }

    /// <summary>The same, to a terminal that supports mode 2026: every frame is wrapped.</summary>
    [Benchmark]
    public void FrameAndFlush_Synchronized()
    {
        _syncRenderer.Render(_tree, W, H, Theme.Default, ColorProfile.TrueColor);
        _syncRenderer.Flush(_syncTerminal);
    }
}
