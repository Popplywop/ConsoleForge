using BenchmarkDotNet.Attributes;

namespace ConsoleForge.Comparison;

/// <summary>
/// Each benchmark class builds every framework in GlobalSetup, checks that its output really
/// contains the workload, and then measures. The check exists because several of these
/// libraries are driven through test hooks, and a hook that silently stops producing output
/// would otherwise read as an impossibly fast library.
/// </summary>
public abstract class ComparisonBase
{
    IFrameSource _consoleForge = null!, _spectre = null!, _terminalGui = null!, _xenoAtom = null!, _sharpConsoleUi = null!;

    private protected abstract Workload Workload { get; }
    private protected abstract string[] Needles { get; }

    [GlobalSetup]
    public void Setup()
    {
        _consoleForge = Check("ConsoleForge", new ConsoleForgeAdapter(Workload), diffs: true);
        _spectre = Check("Spectre.Console", new SpectreAdapter(Workload), diffs: false);
        _terminalGui = Check("Terminal.Gui", new TerminalGuiAdapter(Workload), diffs: false);
        _xenoAtom = Check("XenoAtom.Terminal.UI", new XenoAtomAdapter(Workload), diffs: true);
        _sharpConsoleUi = Check("SharpConsoleUI", new SharpConsoleUiAdapter(Workload), diffs: true);
    }

    IFrameSource Check(string name, IFrameSource source, bool diffs)
    {
        var cold = source.Cold();
        foreach (var needle in Needles)
            if (!cold.Contains(needle, StringComparison.Ordinal))
                throw new InvalidOperationException($"{name} ({Workload}): cold frame ({cold.Length} chars) does not contain '{needle}'. The adapter is not measuring a real render.");

        // diffs: false means the framework is not expected to emit less than a full frame for one
        // changed row (Spectre re-prints everything; Terminal.Gui marks every cell of a redrawn
        // view dirty even when its text is unchanged). The sizes are printed so that shows.
        // Two changed frames, so both flip directions are checked, not only the first.
        for (int i = 0; i < 2; i++)
        {
            var changed = source.Changed();
            if (changed.Length == 0)
                throw new InvalidOperationException($"{name} ({Workload}): changed frame {i} is empty. The adapter is not measuring a real render.");
            if (diffs && changed.Length >= cold.Length)
                throw new InvalidOperationException($"{name} ({Workload}): changed frame {i} ({changed.Length} chars) is not smaller than the cold frame ({cold.Length} chars); it is not diffing.");
        }
        var visible = System.Text.RegularExpressions.Regex.Matches(cold, @"(report_\d\d|Line \d\d)").Select(m => m.Value).Distinct().Count();
        Console.WriteLine($"[sanity] {Workload,-5} {name,-22} distinct rows visible={visible}");
        Console.WriteLine($"[sanity] {Workload,-5} {name,-22} cold={cold.Length,6} chars, changed={source.Changed().Length,6} chars");
        return source;
    }

    [Benchmark] public string ConsoleForge_Cold() => _consoleForge.Cold();
    [Benchmark] public string ConsoleForge_Changed() => _consoleForge.Changed();
    [Benchmark] public string TerminalGui_Cold() => _terminalGui.Cold();
    [Benchmark] public string TerminalGui_Changed() => _terminalGui.Changed();
    [Benchmark] public string XenoAtom_Cold() => _xenoAtom.Cold();
    [Benchmark] public string XenoAtom_Changed() => _xenoAtom.Changed();
    [Benchmark] public string SharpConsoleUI_Cold() => _sharpConsoleUi.Cold();
    [Benchmark] public string SharpConsoleUI_Changed() => _sharpConsoleUi.Changed();
    [Benchmark] public string Spectre_Cold() => _spectre.Cold();
    [Benchmark] public string Spectre_Changed() => _spectre.Changed();
}

[MemoryDiagnoser]
public class TableBenchmarks : ComparisonBase
{
    private protected override Workload Workload => Workload.Table;
    private protected override string[] Needles => ["Name", "Size", "Modified", "report_10.txt"];
}

[MemoryDiagnoser]
public class TextBenchmarks : ComparisonBase
{
    private protected override Workload Workload => Workload.Text;
    private protected override string[] Needles => ["Line 00", "Line 10"];
}
