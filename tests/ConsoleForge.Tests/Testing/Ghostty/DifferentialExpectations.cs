namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// Known differences between <see cref="VirtualTerminal"/> and libghostty-vt. Every entry
/// names a case from <see cref="DifferentialCases"/> and says why. Adding one is a
/// decision that the difference is acceptable, so it needs a reason a reviewer can check.
/// </summary>
internal static class DifferentialExpectations
{
    /// <summary>
    /// Cases allowed to differ. An allowlisted case that agrees fails, so a fixed
    /// difference cannot leave a stale entry behind.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Allowlist = new Dictionary<string, string>
    {
        ["width/devanagari-conjunct"] = ".NET segmentation: .NET 10's StringInfo, like .NET 8's, lacks the Indic conjunct rule (GB9c), so क्षि is two clusters to TextUtils (क् and षि, 3 columns) and one 2-column cluster to ghostty.",
    };

    /// <summary>
    /// Cases that differ while a decision is open. They are skipped with the reason as
    /// the skip message: neither failing CI nor silently accepted.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Pending = new Dictionary<string, string>
    {
    };
}
