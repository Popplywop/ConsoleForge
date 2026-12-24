namespace ConsoleForge.Tests.Performance;

/// <summary>What an operation allocates, for the Tier 1 budgets. Use it with <c>using static</c>.</summary>
internal static class Allocations
{
    private const int Batches = 5;

    /// <summary>
    /// Bytes <paramref name="action"/> allocates on this thread per call, once warm: the average over several batches
    /// without the largest of them, rounded up, so that 0 means that not a byte was allocated in the others.
    /// </summary>
    /// <remarks>
    /// A single batch failed now and then in full runs, for code that allocates nothing, because something allocated once on
    /// the thread while it ran. That spoils one batch, the one left out. The least batch would not do: a list that grows by an
    /// item a call allocates only when it doubles, and an allocation every hundredth call misses most batches; either is in
    /// more than one of them, so it counts here.
    /// </remarks>
    public static long AllocatedPerCall(Action action, int warmup = 20, int iterations = 50)
    {
        for (int i = 0; i < warmup; i++) action();

        long total = 0, largest = 0;
        for (int batch = 0; batch < Batches; batch++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < iterations; i++) action();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            total += bytes;
            largest = Math.Max(largest, bytes);
        }
        long calls = (Batches - 1) * iterations;
        return (total - largest + calls - 1) / calls;
    }
}
