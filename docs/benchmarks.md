# Comparison benchmarks

How long it takes ConsoleForge and four other .NET terminal UI libraries to turn the same
screen into terminal output. The benchmark is in
[`benchmarks/ConsoleForge.Comparison`](https://github.com/Popplywop/ConsoleForge/tree/main/benchmarks/ConsoleForge.Comparison)
so you can run it yourself and check the harness for each library.

Read the [caveats](#caveats) before the numbers. This is a microbenchmark of one stage of a
frame, not a measurement of how an application feels.

## What is measured

Each benchmark builds a UI once, then times producing the **output string a terminal would
receive** for one frame. Layout and drawing are included; writing to a real terminal, input
handling and the terminal's own parsing and painting are not.

Two workloads, both at 80x24, 20 rows of data:

- **Table**: a bordered table with a header and three columns (Name, Size, Modified); the Size
  column is cyan.
- **Text**: 20 lines of 60 characters, alternating orange and cyan foreground.

Two cases for each:

- **Cold**: every cell is drawn and emitted, as on the first frame or after a resize.
- **Changed**: the text of one row changes between the previous frame and this one (the two
  texts alternate every iteration) and the next frame is produced. A library that diffs
  against the previous frame should emit only that row.

## Running it

```bash
dotnet run -c Release --project benchmarks/ConsoleForge.Comparison -- --filter '*'
```

Use `--job short` for a faster run with wider error bars. Run with nothing else using the
machine. The project is not part of `ConsoleForge.slnx`, so `dotnet build ConsoleForge.slnx`
never restores the other libraries.

Each framework's setup renders once and throws if the output does not contain the workload's
text (`Name`, `report_10.txt` or `Line 10`), if a changed frame is empty, or, for libraries
expected to diff, if a changed frame is not smaller than a cold one. A harness that stops
producing output fails instead of reporting an impossibly fast library.

## Versions

| Library | Version | How it is driven |
|---|---|---|
| ConsoleForge | this repository | `ViewDescriptor.From` with a persistent `RenderContext`; public API only |
| Terminal.Gui | 2.6.0 | Pure-ANSI driver writing to memory; one internal constructor reached by reflection |
| Spectre.Console | 0.57.2 | `AnsiConsole.Create` writing to a `StringWriter`; public API only |
| XenoAtom.Terminal.UI | 3.13.0 | `TerminalApp` on a `VirtualTerminalBackend` with our writer, stepped by its `TerminalAppDriver` test harness; public API only |
| SharpConsoleUI | 2.13.0 | `ConsoleWindowSystem` with a small custom `IConsoleDriver` over the public `ConsoleBuffer`; public API only |

BenchmarkDotNet 0.15.8, .NET 10.0.15.

## Results

> **Provisional.** These come from a `--job short` run (3 warmup, 3 measured iterations, one
> launch) on a shared development machine, so the error bars are wide. A full run on a quiet
> machine replaces them before anything is published. Treat differences under about 2x as
> unproven, and use allocations (exact, not sampled) as the steadier column.

Machine: Intel Core i5-6500 (4 cores, 3.2 GHz), 31 GB, Ubuntu 24.04, .NET 10.0.15.

### Table (80x24, 20 rows)

| Framework | Cold | Cold alloc | Changed row | Changed alloc |
|---|---:|---:|---:|---:|
| ConsoleForge | 67 µs | 68 KB | 59 µs | 9.8 KB |
| Spectre.Console | 479 µs | 277 KB | 465 µs | 277 KB |
| SharpConsoleUI | 516 µs | 137 KB | 1,749 µs | 120 KB |
| XenoAtom.Terminal.UI | 673 µs | 83 KB | 827 µs | 17 KB |
| Terminal.Gui | 3,135 µs | 589 KB | 2,668 µs | 418 KB |

### Text (80x24, 20 lines)

| Framework | Cold | Cold alloc | Changed row | Changed alloc |
|---|---:|---:|---:|---:|
| ConsoleForge | 56 µs | 62 KB | 28 µs | 4.1 KB |
| Spectre.Console | 159 µs | 114 KB | 150 µs | 114 KB |
| SharpConsoleUI | 382 µs | 29 KB | 247 µs | 14 KB |
| XenoAtom.Terminal.UI | 544 µs | 62 KB | 409 µs | 9.4 KB |
| Terminal.Gui | 2,814 µs | 1,467 KB | 1,938 µs | 1,303 KB |

Output size of the changed frame, from the setup check, for reference (characters; cold in
brackets). Table: ConsoleForge 24 (2,527), XenoAtom 61 (5,916), SharpConsoleUI 108 (9,403),
Terminal.Gui 3,077 (3,077), Spectre 2,408 (2,408). Text: ConsoleForge 109 (2,519), XenoAtom 99
(2,851), SharpConsoleUI 284 (5,241), Terminal.Gui 118 (2,709), Spectre 1,660 (1,660).

## Caveats

These are the known ways the comparison is not apples to apples. Where it flatters
ConsoleForge it says so.

1. **Different jobs.** Spectre.Console is a print-once renderer with no frame diff; "changed"
   re-prints the whole widget, so it measures the same as cold. It is not designed for
   repeated redraw and this is not a criticism of it. The others are retained UIs that diff.
2. **Terminal.Gui table "changed" is not a diff.** Redrawing a table marks every cell dirty
   and it emits the whole table (3,077 characters, the same as cold). The benchmark also marks
   the table's subviews as needing a draw by hand, because the data source changes underneath
   it. A cleverer integration may do less work. Its text workload, which changes one label,
   does diff.
3. **ConsoleForge is measured through its public frame path, not the one an app uses.**
   `ViewDescriptor.From` lays out and draws, then emits a diff against the previous frame. A
   running `App` uses an internal `Renderer` that reuses layout buffers and the widget render
   cache. In an earlier run of the same workloads through the internal `Renderer`, the numbers were
   within about 15% of these (table cold 70 µs, changed 51 µs; text cold 55 µs, changed 27 µs),
   but the two are not identical. The benchmark does not add a layout cache or any
   internal hook.
4. **ConsoleForge's cold case uses a fresh `RenderContext`** (an empty previous frame), which
   includes allocating it; the changed case reuses one context.
5. **Terminal.Gui is driven through one reflection call.** Its public API does not let you
   supply your own output (`Application.Create().Init(name)` accepts only its three built-in
   drivers), so the adapter calls the internal `ApplicationImpl(IComponentFactory)`
   constructor. Everything after that is public API, and the adapter throws if the
   constructor is missing. Calling `LayoutAndDraw` and `Driver.Refresh` directly is what its
   main loop does per iteration but skips input polling and its idle wait.
6. **SharpConsoleUI uses a custom driver.** Its `HeadlessConsoleDriver` discards the
   output it builds, so a small `IConsoleDriver` wraps the public `ConsoleBuffer` with output
   enabled; the buffer writes to `Console.Out`, which is swapped for an in-memory writer for
   each frame. The swap costs a few allocations per frame that the others do not pay, Its table
   also draws a blank row above the border. Its changed-row table case is slow relative to its
   own text case; the cause was not investigated.
7. **XenoAtom.Terminal.UI is stepped by its test harness** (`TerminalAppDriver.Tick`) rather
   than its real run loop, and its output is read from a writer we give the backend.
8. **Visible rows are not identical.** Table: ConsoleForge, Spectre.Console and Terminal.Gui
   show all 20 rows; XenoAtom and SharpConsoleUI show 19 in 24 lines because their borders and
   headers take more space. Column widths are fixed (30, 12, rest) for ConsoleForge, Spectre
   and Terminal.Gui; XenoAtom and SharpConsoleUI size columns to content.
9. **Output encodings differ.** Each library emits its own mix of cursor moves, colour codes
   and resets, so output sizes are not comparable as "bytes on the wire", and the
   returned string is not parsed or painted by a terminal in any case.
10. **Defaults, not tuning.** Each library is used the way its documentation suggests for this
    workload, by one person who knows ConsoleForge best. A maintainer of another library may
    well find a faster configuration; pull requests that do are welcome.
11. **Short job, one machine, one terminal size.** See the note above the results. The CPU is
    an older desktop part; absolute numbers will differ elsewhere and ratios may as well.
12. **Microseconds per frame are rarely the bottleneck.** At 60 frames a second a frame has
    16,000 µs, and a real terminal's own parsing and painting usually costs more than any
    number in these tables.

## Reproducing and extending

Adapters live one per file in `benchmarks/ConsoleForge.Comparison`, each behind a two-method
`IFrameSource`. The workloads' data are in `Workloads.cs`. To add a library, write an adapter,
add it to `ComparisonBase.Setup` and give it the two benchmark methods.
