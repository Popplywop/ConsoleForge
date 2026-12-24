# Benchmarks

How long five .NET terminal UI libraries take to turn the same screen into terminal output.

> [!NOTE]
> These are microseconds, and a frame at 60 fps has 16,000 of them. Speed here is rarely what makes an app feel slow. Read the [caveats](#caveats) too: the libraries do different jobs.

## Results

Lower is better. **Cold** draws the whole screen; **changed** redraws after one row changes.

### Table (80x24, 20 rows)

| Framework | Cold | Cold alloc | Changed row | Changed alloc |
|---|---:|---:|---:|---:|
| ConsoleForge | 69 µs | 68 KB | 51 µs | 9.8 KB |
| Spectre.Console | 436 µs | 277 KB | 439 µs | 277 KB |
| SharpConsoleUI | 540 µs | 137 KB | 1,609 µs | 120 KB |
| XenoAtom.Terminal.UI | 667 µs | 83 KB | 768 µs | 17 KB |
| Terminal.Gui | 3,265 µs | 589 KB | 2,610 µs | 418 KB |

### Text (80x24, 20 lines)

| Framework | Cold | Cold alloc | Changed row | Changed alloc |
|---|---:|---:|---:|---:|
| ConsoleForge | 60 µs | 62 KB | 23 µs | 4.1 KB |
| Spectre.Console | 136 µs | 114 KB | 148 µs | 114 KB |
| SharpConsoleUI | 392 µs | 29 KB | 251 µs | 14 KB |
| XenoAtom.Terminal.UI | 542 µs | 62 KB | 396 µs | 9.4 KB |
| Terminal.Gui | 2,769 µs | 1,467 KB | 1,920 µs | 1,303 KB |

ConsoleForge isn't lightest everywhere: on a cold text frame SharpConsoleUI allocates less than half as much.

Machine: Intel Core i5-6500, 31 GB, Ubuntu 24.04, .NET 10.0.15, BenchmarkDotNet 0.15.8. Standard deviation is under 4%, so ignore differences under about 10%.

## What is timed

Building the output **string** for one 80x24 frame, layout and drawing included. Not timed: writing to a terminal, input, and the terminal's own painting.

- **Table:** a bordered table, three columns, 20 rows, one column coloured.
- **Text:** 20 lines of 60 characters in two colours.

| Library | Version | Driven through |
|---|---|---|
| ConsoleForge | This repository | `ViewDescriptor.From`, public API |
| Terminal.Gui | 2.6.0 | Its ANSI driver writing to memory; one internal constructor by reflection |
| Spectre.Console | 0.57.2 | `AnsiConsole.Create` on a `StringWriter`, public API |
| XenoAtom.Terminal.UI | 3.13.0 | Its own test harness, public API |
| SharpConsoleUI | 2.13.0 | A small custom driver, public API |

## Caveats

**About the libraries**

- **Spectre.Console** prints once and isn't made for redrawing, so "changed" costs the same as "cold". That is no criticism of it.
- **Terminal.Gui** redraws the whole table when a row changes. A cleverer setup may do better.
- **SharpConsoleUI** pays for a swapped output writer on each frame. Its slow changed-row table was not investigated.
- **XenoAtom** and **SharpConsoleUI** show 19 rows instead of 20 and size columns to content.

**About ConsoleForge**

- It is measured through its public frame path. A running app uses an internal one; in an earlier run the two were within about 15%.
- Cold includes creating a new render context.

**About the whole thing**

- One machine, one screen size, default settings, set up by the person who knows ConsoleForge best. Faster setups for other libraries are welcome as pull requests.
- Output sizes and encodings differ, and no terminal parses the result.

## Run it yourself

```bash
dotnet run -c Release --project benchmarks/ConsoleForge.Comparison -- --filter '*'
```

Add `--job short` for a quick look. Each setup checks that the library really drew the text, so one that stops producing output fails instead of looking fast.

To add a library, write an adapter in [`benchmarks/ConsoleForge.Comparison`](https://github.com/Popplywop/ConsoleForge/tree/main/benchmarks/ConsoleForge.Comparison) and register it in `ComparisonBase.Setup`.
