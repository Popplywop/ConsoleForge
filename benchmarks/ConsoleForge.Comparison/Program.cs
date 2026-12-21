using BenchmarkDotNet.Running;

namespace ConsoleForge.Comparison;

public static class Program
{
    public static void Main(string[] args) =>
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
