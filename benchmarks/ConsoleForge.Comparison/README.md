# ConsoleForge.Comparison

Cross-framework render benchmark. What it measures, the results and every caveat are in
[docs/benchmarks.md](../../docs/benchmarks.md).

```bash
dotnet run -c Release --project benchmarks/ConsoleForge.Comparison -- --filter '*'
```

This project is deliberately **not** in `ConsoleForge.slnx`: it references four third-party UI
libraries that the normal build and CI should not depend on. Build it by path.
