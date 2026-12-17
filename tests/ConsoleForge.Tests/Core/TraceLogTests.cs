using System.Diagnostics;
using System.Text;
using ConsoleForge.Core;
using Microsoft.Extensions.Time.Testing;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// Pins what <see cref="TraceLog.ToFile"/> writes. <see cref="Trace.Listeners"/> is
/// process-wide, so these tests share a collection that xUnit runs alone: no other test
/// class runs beside them to see their lines, and no listener of theirs sees another's.
/// </summary>
[Collection(TraceLogCollection.Name)]
public sealed class TraceLogTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"traceLog-{Guid.NewGuid():N}.log");

    // 2026-03-04 12:00:00 UTC, drawn as 14:00 at +02:00 to show the local time is used.
    private readonly FakeTimeProvider _time = NewClock();

    private static FakeTimeProvider NewClock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 4, 12, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2"));
        return clock;
    }

    public void Dispose()
    {
        File.Delete(_path);
        GC.SuppressFinalize(this);
    }

    // Reads as `tail -f` would: the writer still has the file open.
    private string Read()
    {
        using var stream = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static readonly string Nl = Environment.NewLine;

    [Fact]
    public void WriteLine_is_prefixed_with_the_local_time_from_the_provider()
    {
        using (TraceLog.ToFile(_path, _time))
            Trace.WriteLine("hello");

        Assert.Equal("2026-03-04 14:00:00.000 hello" + Nl, Read());
    }

    [Fact]
    public void Each_line_takes_the_time_it_was_written_at()
    {
        using var log = TraceLog.ToFile(_path, _time);
        Trace.WriteLine("one");
        _time.Advance(TimeSpan.FromMilliseconds(1234));
        Trace.WriteLine("two");

        Assert.Equal(
            "2026-03-04 14:00:00.000 one" + Nl + "2026-03-04 14:00:01.234 two" + Nl, Read());
    }

    [Fact]
    public void Information_warning_and_error_name_their_level()
    {
        using var log = TraceLog.ToFile(_path, _time);
        Trace.TraceInformation("i");
        Trace.TraceWarning("w");
        Trace.TraceError("e");
        Trace.TraceError("{0} of {1}", 1, 2);

        Assert.Equal(
            "2026-03-04 14:00:00.000 Information: i" + Nl +
            "2026-03-04 14:00:00.000 Warning: w" + Nl +
            "2026-03-04 14:00:00.000 Error: e" + Nl +
            "2026-03-04 14:00:00.000 Error: 1 of 2" + Nl,
            Read());
    }

    [Fact]
    public void Write_then_WriteLine_make_one_line_with_one_prefix()
    {
        using var log = TraceLog.ToFile(_path, _time);
        Trace.Write("a");
        Trace.Write("b");
        Assert.Equal("", Read()); // not a line yet, so nothing is written
        Trace.WriteLine("c");

        Assert.Equal("2026-03-04 14:00:00.000 abc" + Nl, Read());
    }

    [Fact]
    public void Multi_line_text_keeps_its_breaks_and_has_one_prefix()
    {
        using var log = TraceLog.ToFile(_path, _time);
        Trace.WriteLine("first\nsecond\r\nthird");

        Assert.Equal("2026-03-04 14:00:00.000 first\nsecond\r\nthird" + Nl, Read());
    }

    [Fact]
    public void A_line_is_on_disk_before_the_log_is_disposed()
    {
        using var log = TraceLog.ToFile(_path, _time);
        Trace.WriteLine("now");

        Assert.Equal("2026-03-04 14:00:00.000 now" + Nl, Read());
    }

    [Fact]
    public void It_appends_to_an_existing_file()
    {
        File.WriteAllText(_path, "earlier" + Nl);

        using (TraceLog.ToFile(_path, _time))
            Trace.WriteLine("later");

        Assert.Equal("earlier" + Nl + "2026-03-04 14:00:00.000 later" + Nl, Read());
    }

    [Fact]
    public void It_writes_utf8_without_a_byte_order_mark()
    {
        using (TraceLog.ToFile(_path, _time))
            Trace.WriteLine("naïve ✓");

        var bytes = File.ReadAllBytes(_path);
        Assert.Equal((byte)'2', bytes[0]);
        Assert.Equal("2026-03-04 14:00:00.000 naïve ✓" + Nl, Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void A_missing_directory_throws_from_ToFile_and_adds_no_listener()
    {
        var before = Trace.Listeners.Count;
        var path = Path.Combine(Path.GetTempPath(), $"no-such-{Guid.NewGuid():N}", "app.log");

        Assert.ThrowsAny<IOException>(() => TraceLog.ToFile(path, _time));

        Assert.Equal(before, Trace.Listeners.Count);
    }

    [Fact]
    public void Disposing_removes_the_listener_and_stops_logging()
    {
        var before = Trace.Listeners.Count;
        var log = TraceLog.ToFile(_path, _time);
        Assert.Equal(before + 1, Trace.Listeners.Count);

        log.Dispose();
        Trace.WriteLine("after");

        Assert.Equal(before, Trace.Listeners.Count);
        Assert.Equal("", Read());
    }

    [Fact]
    public void Disposing_closes_the_file()
    {
        TraceLog.ToFile(_path, _time).Dispose();

        File.Delete(_path); // fails with an IOException if a handle is still open
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public void Disposing_twice_is_harmless()
    {
        var log = TraceLog.ToFile(_path, _time);
        log.Dispose();
        log.Dispose();
    }

    [Fact]
    public void A_stale_reference_written_to_after_Dispose_does_not_throw()
    {
        // A thread that fetched the listener before it was removed may still write to it.
        var log = TraceLog.ToFile(_path, _time);
        var listener = Assert.IsAssignableFrom<TraceListener>(log);
        log.Dispose();

        listener.WriteLine("late");
        listener.TraceEvent(null, "src", TraceEventType.Error, 0, "late");

        Assert.Equal("", Read());
    }

    [Fact]
    public void Concurrent_writers_do_not_tear_lines_even_without_the_global_lock()
    {
        const int threads = 8, perThread = 300;
        var useGlobalLock = Trace.UseGlobalLock;
        Trace.UseGlobalLock = false;
        try
        {
            using var log = TraceLog.ToFile(_path, _time);
            using var start = new Barrier(threads);
            // Own threads, not the pool: the barrier needs all of them running at once.
            var workers = Enumerable.Range(0, threads).Select(t => new Thread(() =>
            {
                start.SignalAndWait();
                for (var i = 0; i < perThread; i++)
                {
                    // Written in pieces on purpose: the pieces of two threads must not mix.
                    Trace.Write($"t{t}");
                    Trace.Write(" #");
                    Trace.WriteLine(i.ToString());
                    Trace.TraceWarning("w{0} #{1}", t, i);
                }
            })).ToArray();
            foreach (var w in workers) w.Start();
            foreach (var w in workers) w.Join();
        }
        finally
        {
            Trace.UseGlobalLock = useGlobalLock;
        }

        var lines = Read().Split(Nl, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(threads * perThread * 2, lines.Length);
        var shape = new System.Text.RegularExpressions.Regex(
            @"^2026-03-04 14:00:00\.000 (t\d+ #\d+|Warning: w\d+ #\d+)$");
        Assert.All(lines, l => Assert.Matches(shape, l));
        for (var t = 0; t < threads; t++)
        {
            Assert.Equal(perThread, lines.Count(l => l.Contains($" t{t} #")));
            Assert.Equal(perThread, lines.Count(l => l.Contains($" w{t} #")));
        }
    }
}

/// <summary>Defines the collection xUnit runs by itself, apart from every other test.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TraceLogCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Trace listeners";
}
