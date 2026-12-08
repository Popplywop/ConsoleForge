using System.Runtime.CompilerServices;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// A fact that needs libghostty-vt. Skipped when the library cannot be loaded, unless
/// <c>CONSOLEFORGE_REQUIRE_GHOSTTY=1</c>: then the test runs and fails on the missing library,
/// so CI cannot go green by silently skipping every ghostty test.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class GhosttyFactAttribute : FactAttribute
{
    public GhosttyFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!GhosttyNative.IsAvailable && !GhosttyNative.IsRequired)
            Skip = $"libghostty-vt not loadable ({GhosttyNative.LoadError}); run tools/ghostty/fetch.sh";
    }
}

/// <summary>A theory that needs libghostty-vt; skips and fails exactly as <see cref="GhosttyFactAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class GhosttyTheoryAttribute : TheoryAttribute
{
    public GhosttyTheoryAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!GhosttyNative.IsAvailable && !GhosttyNative.IsRequired)
            Skip = $"libghostty-vt not loadable ({GhosttyNative.LoadError}); run tools/ghostty/fetch.sh";
    }
}
