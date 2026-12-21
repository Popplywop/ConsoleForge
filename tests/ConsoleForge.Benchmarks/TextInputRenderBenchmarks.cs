using BenchmarkDotNet.Attributes;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

/// <summary>
/// Cold frames of a focused <see cref="TextInput"/> at 80x1: plain, with a selection, and masked.
/// The plain path is what <c>MaskChar</c> must leave as it was.
/// </summary>
[MemoryDiagnoser]
public class TextInputRenderBenchmarks
{
    private TextInput _plain = null!;
    private TextInput _selected = null!;
    private TextInput _masked = null!;
    private readonly Renderer _renderer = new();

    [GlobalSetup]
    public void Setup()
    {
        var value = string.Join(' ', Enumerable.Range(0, 20).Select(i => $"word{i}"));
        _plain = new TextInput(value, "", 30) { HasFocus = true };
        _selected = new TextInput(new TextInputState(value, 40, 10)) { HasFocus = true };
        _masked = _plain with { MaskChar = '*' };
    }

    private string Cold(IWidget root)
    {
        _renderer.Invalidate();
        return _renderer.Render(root, 80, 1, Theme.Default, ColorProfile.TrueColor).Content;
    }

    /// <summary>No selection, no scroll, no mask.</summary>
    [Benchmark(Baseline = true)]
    public string Plain_Cold() => Cold(_plain);

    /// <summary>A selection, so three runs are written.</summary>
    [Benchmark]
    public string Selected_Cold() => Cold(_selected);

    /// <summary>The plain frame masked.</summary>
    [Benchmark]
    public string Masked_Cold() => Cold(_masked);
}
