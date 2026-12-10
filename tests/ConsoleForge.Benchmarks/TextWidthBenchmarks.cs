using BenchmarkDotNet.Attributes;
using ConsoleForge.Layout;

/// <summary>
/// <see cref="TextUtils.VisualWidth(string)"/> and <see cref="TextUtils.MeasureWrapped"/>,
/// which layout calls for every Auto text widget on every frame. ASCII is the baseline:
/// the fast path that skips rune and cluster walking entirely.
/// </summary>
[MemoryDiagnoser]
public class TextWidthBenchmarks
{
    private const string Ascii    = "Item 07 - a plain ASCII label of ordinary length";
    private const string NonAscii = "項目 07 — café naïve ▀▀▀ 日本語のテキスト";
    private const string Clusters =
        "item 07 \U0001F468\u200D\U0001F469\u200D\U0001F467 \U0001F44D\U0001F3FD \U0001F1EF\U0001F1F5 e\u0301 \u2764\uFE0F \u0E01\u0E33";
    // Hindi with conjuncts: every virama is where .NET's segmentation and ghostty's differ.
    private const string Indic = "\u0939\u093F\u0928\u094D\u0926\u0940 \u0915\u094D\u0937\u0924\u094D\u0930\u093F\u092F \u092A\u094D\u0930\u0936\u094D\u0928 07";

    [Benchmark(Baseline = true)]
    public int VisualWidth_Ascii() => TextUtils.VisualWidth(Ascii);

    [Benchmark]
    public int VisualWidth_NonAscii() => TextUtils.VisualWidth(NonAscii);

    [Benchmark]
    public int VisualWidth_Clusters() => TextUtils.VisualWidth(Clusters);

    [Benchmark]
    public int VisualWidth_Indic() => TextUtils.VisualWidth(Indic);

    [Benchmark]
    public int MeasureWrapped_NonAscii() => TextUtils.MeasureWrapped(NonAscii, 12, out _);

    [Benchmark]
    public int MeasureWrapped_Clusters() => TextUtils.MeasureWrapped(Clusters, 12, out _);
}
