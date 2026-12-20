using System.Collections.Concurrent;

namespace ConsoleForge.Styling;

/// <summary>
/// OSC 8 hyperlinks: what a link target may be, and the sequences that wrap a cell in one.
/// </summary>
internal static class Hyperlink
{
    /// <summary><c>ESC ] 8 ; ;</c>, up to the URI.</summary>
    internal const string OpenPrefix = "\x1b]8;;";

    /// <summary>String terminator, <c>ESC \</c>. Used rather than BEL because the terminal never has to guess where a URI ends.</summary>
    internal const string Terminator = "\x1b\\";

    /// <summary>The sequence that ends a link: <c>ESC ] 8 ; ; ESC \</c>.</summary>
    internal const string Close = "\x1b]8;;\x1b\\";

    /// <summary>
    /// Longest target accepted, in characters. VTE and several other terminals ignore a link
    /// past 2083 bytes, so a longer one would silently not be a link.
    /// </summary>
    internal const int MaxLength = 2083;

    /// <summary>
    /// The text to put between <see cref="OpenPrefix"/> and <see cref="Terminator"/> for
    /// <paramref name="target"/>. It is the URI's canonical absolute form, in which spaces,
    /// non-ASCII text and control characters are percent-encoded, and it is checked once more
    /// to be printable ASCII, so no target can carry an escape sequence to the terminal.
    /// </summary>
    /// <exception cref="ArgumentException">Not an absolute URI, or too long.</exception>
    internal static string Validate(Uri target, string paramName)
    {
        ArgumentNullException.ThrowIfNull(target, paramName);
        if (!target.IsAbsoluteUri)
            throw new ArgumentException("A link target must be an absolute URI.", paramName);

        return Checked(target, paramName);
    }

    /// <summary>
    /// <see cref="Validate(Uri, string)"/> for text. Control characters (C0, DEL and C1) are
    /// refused before the text is parsed, not escaped: a target that holds one is a mistake
    /// or an attack, and a link that quietly goes somewhere else is worse than an exception.
    /// </summary>
    internal static string Validate(string target, string paramName)
    {
        ArgumentNullException.ThrowIfNull(target, paramName);
        foreach (char c in target)
            if (c < 0x20 || c is >= (char)0x7F and <= (char)0x9F)
                throw new ArgumentException("A link target must not contain control characters.", paramName);

        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri))
            throw new ArgumentException("A link target must be an absolute URI.", paramName);

        return Checked(uri, paramName);
    }

    private static string Checked(Uri uri, string paramName)
    {
        // On Unix "/etc/passwd" parses as an absolute file URI, and so does a UNC path on
        // Windows. A path is a mistake here, not a link: name the scheme.
        if (uri.IsFile && !uri.OriginalString.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A link target must name its scheme: use file:/// for a path.", paramName);

        var text = uri.AbsoluteUri;
        if (text.Length > MaxLength)
            throw new ArgumentException($"A link target is limited to {MaxLength} characters.", paramName);
        foreach (char c in text)
            if (c is < (char)0x21 or > (char)0x7E)
                throw new ArgumentException("A link target must be printable ASCII once escaped.", paramName);
        return text;
    }

    // Cells of the same link and glyph are the same string, so they are built once. Bounded
    // like the style caches: a screen of changing links would otherwise grow it for good.
    private const int MaxEntries = 16_384;
    private static readonly ConcurrentDictionary<(string Target, string Cell), string> _cells = new();
    private static int _count;

    /// <summary>
    /// <paramref name="cell"/> inside an open and a close of <paramref name="target"/>. A cell
    /// carries its own link, so the diff compares it like any other and a changed target is a
    /// changed cell; the frame merges the runs (<c>RenderContext.AppendCell</c>).
    /// </summary>
    internal static string Wrap(string target, string cell)
    {
        var key = (target, cell);
        if (_cells.TryGetValue(key, out var cached)) return cached;

        var wrapped = string.Concat(OpenPrefix, target, Terminator, cell, Close);
        if (_cells.TryAdd(key, wrapped) && Interlocked.Increment(ref _count) > MaxEntries)
        {
            _cells.Clear();
            Interlocked.Exchange(ref _count, 0);
        }
        return wrapped;
    }
}
