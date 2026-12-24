namespace ConsoleForge.Tests.Styling;

/// <summary>
/// Tests that fill or count the style caches every thread shares, and the allocation budgets that render
/// through them: run apart from all others, so a cache emptied at its bound is never refilled mid-measurement.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StyleCacheCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Style caches";
}
