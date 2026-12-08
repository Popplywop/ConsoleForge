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
        ["width/zwj"] = "WISHLIST 32: TextUtils measures a ZWJ family per emoji (6 columns); ghostty with 2027 draws one 2-column cluster, so the drawn row ends 4 columns early and its last 4 cells stay unstyled.",
        ["width/skin-tone"] = "WISHLIST 32: TextUtils gives a skin-tone modifier its own 2 columns (4 in total); ghostty with 2027 joins it to the base (2), so the drawn row ends 2 columns early and its last 2 cells stay unstyled.",
        ["width/flag"] = "WISHLIST 32: same width (2), but TextUtils puts a flag's two regional indicators in two 1-column cells where ghostty with 2027 draws one 2-column cluster.",
    };

    /// <summary>
    /// Cases that differ while a decision is open. They are skipped with the reason as
    /// the skip message: neither failing CI nor silently accepted.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Pending = new Dictionary<string, string>
    {
    };
}
