using Microsoft.Extensions.Time.Testing;

namespace ConsoleForge.Testing;

/// <summary>
/// A fake clock that counts how often <c>App</c>'s timers wake it, for tests that drive the frame timer through
/// <c>App.RunWithFrameClock</c>. Advancing it runs a due timer on the calling thread, so the frame it draws is on the
/// terminal when <see cref="FakeTimeProvider.Advance"/> returns.
/// </summary>
internal sealed class FrameClock : FakeTimeProvider
{
    /// <summary>One frame at the 30 fps the tests run at.</summary>
    public static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(33);

    private readonly SemaphoreSlim _starts = new(0);
    private int _oneShotFirings;
    private int _periodicFirings;

    /// <summary>Times a one-shot timer fired: the frame timer.</summary>
    public int OneShotFirings => Volatile.Read(ref _oneShotFirings);

    /// <summary>Times a repeating timer fired: the size check.</summary>
    public int PeriodicFirings => Volatile.Read(ref _periodicFirings);

    /// <summary>Wait for the next start of a one-shot timer nobody has waited for yet.</summary>
    public Task TimerStarted(TimeSpan patience, CancellationToken ct) =>
        _starts.WaitAsync(ct).WaitAsync(patience, ct);

    /// <summary>Forget the starts so far, so <see cref="TimerStarted"/> waits for a new one.</summary>
    public void ForgetStarts()
    {
        while (_starts.Wait(0)) { }
    }

    /// <summary>Called once, right after the next read of the clock: time passing between that read and the one after it.</summary>
    public Action? AfterNextRead { get; set; }

    public override long GetTimestamp()
    {
        long now = base.GetTimestamp();
        if (AfterNextRead is { } then)
        {
            AfterNextRead = null;
            then();
        }
        return now;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        bool periodic = period != Timeout.InfiniteTimeSpan;
        var inner = base.CreateTimer(s =>
        {
            Interlocked.Increment(ref periodic ? ref _periodicFirings : ref _oneShotFirings);
            callback(s);
        }, state, dueTime, period);
        return new CountedTimer(this, inner);
    }

    private sealed class CountedTimer(FrameClock clock, ITimer inner) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            bool changed = inner.Change(dueTime, period);
            clock._starts.Release();
            return changed;
        }

        public void Dispose() => inner.Dispose();
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
