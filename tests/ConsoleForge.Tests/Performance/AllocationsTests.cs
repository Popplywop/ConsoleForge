using static ConsoleForge.Tests.Performance.Allocations;

namespace ConsoleForge.Tests.Performance;

/// <summary>The measuring helper itself: it must see what a budget is there to catch, and only that.</summary>
public class AllocationsTests
{
    private static object? _kept;

    // The warm-ups and iterations the budget tests use.
    public static TheoryData<int, int> Shapes => new() { { 20, 50 }, { 30, 100 }, { 50, 200 } };

    [Theory, MemberData(nameof(Shapes))]
    public void NothingAllocated_ReadsZero(int warmup, int iterations)
    {
        int n = 0;
        Assert.Equal(0, AllocatedPerCall(() => n++, warmup, iterations));
        Assert.Equal(warmup + 5 * iterations, n);
    }

    [Theory, MemberData(nameof(Shapes))]
    public void AnAllocationPerCall_ReadsItsSize(int warmup, int iterations) =>
        Assert.Equal(24, AllocatedPerCall(() => _kept = new object(), warmup, iterations));

    [Theory, MemberData(nameof(Shapes))]
    public void AListThatGrowsOnEveryCall_IsSeen(int warmup, int iterations)
    {
        var list = new List<int>();
        Assert.True(AllocatedPerCall(() => list.Add(1), warmup, iterations) > 0);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    public void AnAllocationEverySoManyCalls_IsSeen(int every)
    {
        int n = 0;
        Assert.True(AllocatedPerCall(() => { if (++n % every == 0) _kept = new object(); }) > 0);
    }

    [Theory]
    [InlineData(21)]   // in the first batch, right after the warm-up
    [InlineData(150)]
    [InlineData(270)]  // the last call
    public void AOneOff_IsNot(int at)
    {
        int n = 0;
        Assert.Equal(0, AllocatedPerCall(() => { if (++n == at) _kept = new byte[10_000]; }));
    }
}
