namespace ConsoleForge.Terminal;

/// <summary>An answer to the OSC 11 background colour query, as 8-bit components.</summary>
internal sealed record BackgroundColorEvent(byte R, byte G, byte B) : InputEvent
{
    /// <summary>Whether this colour counts as dark; see <see cref="TerminalBackground.IsDark"/>.</summary>
    internal bool IsDark => TerminalBackground.IsDark(R, G, B);
}

/// <summary>
/// The OSC 11 background colour query: what to send, how to read the answer, and how to turn
/// a colour into the light-or-dark verdict <see cref="TerminalCapabilities.HasDarkBackground"/> holds.
/// </summary>
internal static class TerminalBackground
{
    /// <summary>
    /// <c>ESC ] 11 ; ? BEL</c>. A terminal that knows OSC 11 answers with the same
    /// terminator it was asked with; one that does not ignores the sequence.
    /// </summary>
    internal const string Query = "\x1b]11;?\a";

    /// <summary>
    /// Read the colour spec of an OSC 11 reply, <c>rgb:R/G/B</c> (X11 colour syntax): each
    /// component is one to four hex digits, scaled to its own width, so <c>f</c>, <c>ff</c>,
    /// <c>fff</c> and <c>ffff</c> are all full intensity. Anything else, including a
    /// component of no digits, of five or more, or with a non-hex character, is rejected.
    /// </summary>
    internal static bool TryParse(ReadOnlySpan<char> spec, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (!spec.StartsWith("rgb:", StringComparison.OrdinalIgnoreCase)) return false;
        spec = spec[4..];

        int first = spec.IndexOf('/');
        if (first < 0) return false;
        var rest = spec[(first + 1)..];
        int second = rest.IndexOf('/');
        if (second < 0) return false;

        return TryComponent(spec[..first], out r)
            && TryComponent(rest[..second], out g)
            && TryComponent(rest[(second + 1)..], out b);
    }

    private static bool TryComponent(ReadOnlySpan<char> digits, out byte value)
    {
        value = 0;
        if (digits.Length is < 1 or > 4) return false;
        foreach (char c in digits)
            if (!char.IsAsciiHexDigit(c)) return false;

        int raw = int.Parse(digits, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture);
        int max = (1 << (4 * digits.Length)) - 1;
        value = (byte)((raw * 255 + max / 2) / max);
        return true;
    }

    /// <summary>
    /// Whether a background of this colour is dark: its relative luminance (Rec. 709
    /// weights over the encoded values, 0 to 1) is under one half. Mid grey (128) is light.
    /// </summary>
    internal static bool IsDark(byte r, byte g, byte b) =>
        (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0 < 0.5;

    /// <summary>
    /// A guess from <c>COLORFGBG</c> (<c>fg;bg</c> or <c>fg;default;bg</c>, ANSI indices),
    /// which rxvt-family terminals and some others set. Null when absent or unreadable.
    /// Indices 0 to 6 and 8 are dark backgrounds; 7 and 9 to 15 light ones.
    /// </summary>
    internal static bool? FromColorFgBg(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var last = value.AsSpan(value.LastIndexOf(';') + 1);
        if (!int.TryParse(last, out int index) || index is < 0 or > 15) return null;
        return index is <= 6 or 8;
    }
}
