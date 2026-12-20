namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// Drives the same <see cref="ConsoleForge.Terminal.ITerminal"/> calls into
/// <see cref="VirtualTerminal"/>, which encodes ConsoleForge's assumptions about a
/// terminal (widths from TextUtils), and into libghostty-vt through the production
/// AnsiTerminal, then compares the two screens cell by cell. A disagreement fails unless
/// <see cref="DifferentialExpectations"/> lists the case.
/// </summary>
public sealed class DifferentialTests
{
    public static IEnumerable<TheoryDataRow<string>> Cases() =>
        DifferentialCases.All.Select(c => new TheoryDataRow<string>(c.Id)
        {
            Skip = DifferentialExpectations.Pending.GetValueOrDefault(c.Id),
        });

    [GhosttyTheory]
    [MemberData(nameof(Cases))]
    public void VirtualTerminal_agrees_with_ghostty(string caseId)
    {
        var diffs = Compare(DifferentialCases.Get(caseId));

        if (DifferentialExpectations.Allowlist.TryGetValue(caseId, out var reason))
        {
            Assert.True(diffs.Count > 0,
                $"{caseId} now agrees with ghostty; remove its allowlist entry ({reason})");
            return;
        }
        Assert.True(diffs.Count == 0,
            $"VirtualTerminal (left) and ghostty (right) disagree on {caseId}:\n  " + string.Join("\n  ", diffs));
    }

    [GhosttyFact]
    public void Every_expectation_names_a_case()
    {
        var ids = DifferentialCases.All.Select(c => c.Id).ToHashSet();
        var unknown = DifferentialExpectations.Allowlist.Keys.Concat(DifferentialExpectations.Pending.Keys)
            .Where(id => !ids.Contains(id)).ToList();
        Assert.True(unknown.Count == 0, $"expectations for unknown cases: {string.Join(", ", unknown)}");
        Assert.Empty(DifferentialExpectations.Allowlist.Keys.Intersect(DifferentialExpectations.Pending.Keys));
    }

    internal static IReadOnlyList<string> Compare(DifferentialCase c)
    {
        var expected = new VirtualTerminal(c.Width, c.Height);
        c.Drive(expected);
        expected.Flush();

        // Mode 2027 on only: it is Ghostty the app's default, and the only mode
        // ConsoleForge's model targets (TextUtils measures a grapheme cluster as one
        // cell), so what disagrees here is a gap in TextUtils.
        using var actual = new GhosttyTerminal(c.Width, c.Height, graphemeClustering: true);
        c.Drive(actual);
        actual.Flush();

        return expected.Snapshot().WithLinksAsPresence().Diff(actual.Snapshot());
    }
}
