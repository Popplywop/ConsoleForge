namespace ConsoleForge.Styling;

/// <summary>Helpers for choosing a <see cref="ColorProfile"/>.</summary>
public static class ColorProfiles
{
    /// <summary>
    /// The colour profile a terminal advertises through its <c>TERM</c> and
    /// <c>COLORTERM</c> environment variables. Pure: it reads only its arguments, so a host
    /// can pass the values a remote client reported (an SSH <c>pty-req</c> and <c>env</c>
    /// requests, a handshake line) and set the result as
    /// <see cref="Terminal.AnsiTerminalOptions.ColorProfile"/>.
    /// </summary>
    /// <param name="term">
    /// The terminal type, such as <c>xterm-256color</c>. Null or empty means unknown, and
    /// <c>dumb</c> means a terminal that takes no escape sequences.
    /// </param>
    /// <param name="colorTerm">
    /// <c>truecolor</c> or <c>24bit</c> for 24-bit colour; anything else adds nothing.
    /// </param>
    /// <returns>
    /// <see cref="ColorProfile.TrueColor"/> when <paramref name="colorTerm"/> says so;
    /// otherwise <see cref="ColorProfile.Ansi256"/> for a <paramref name="term"/>
    /// containing <c>256color</c>, <see cref="ColorProfile.NoColor"/> for an empty or
    /// <c>dumb</c> one, and <see cref="ColorProfile.Ansi"/> for any other.
    /// </returns>
    public static ColorProfile FromEnvironment(string? term, string? colorTerm)
    {
        if (string.Equals(colorTerm, "truecolor", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(colorTerm, "24bit", StringComparison.OrdinalIgnoreCase))
            return ColorProfile.TrueColor;

        if (string.IsNullOrEmpty(term) || term.Equals("dumb", StringComparison.OrdinalIgnoreCase))
            return ColorProfile.NoColor;

        return term.Contains("256color", StringComparison.OrdinalIgnoreCase)
            ? ColorProfile.Ansi256
            : ColorProfile.Ansi;
    }
}
