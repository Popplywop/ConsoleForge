using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Styling;

public class ColorProfilesTests
{
    [Theory]
    [InlineData("xterm-256color", "truecolor", ColorProfile.TrueColor)]
    [InlineData("xterm-256color", "24bit", ColorProfile.TrueColor)]
    [InlineData("xterm", "TrueColor", ColorProfile.TrueColor)]      // case-insensitive
    [InlineData(null, "truecolor", ColorProfile.TrueColor)]         // COLORTERM alone is enough
    [InlineData("xterm-256color", null, ColorProfile.Ansi256)]
    [InlineData("screen-256color", "", ColorProfile.Ansi256)]
    [InlineData("tmux-256color", "yes", ColorProfile.Ansi256)]      // an unknown COLORTERM says nothing
    [InlineData("xterm", null, ColorProfile.Ansi)]
    [InlineData("vt100", "", ColorProfile.Ansi)]
    [InlineData("dumb", null, ColorProfile.NoColor)]
    [InlineData("DUMB", null, ColorProfile.NoColor)]
    [InlineData("", "", ColorProfile.NoColor)]
    [InlineData(null, null, ColorProfile.NoColor)]
    public void FromEnvironment(string? term, string? colorTerm, ColorProfile expected)
    {
        Assert.Equal(expected, ColorProfiles.FromEnvironment(term, colorTerm));
    }
}
