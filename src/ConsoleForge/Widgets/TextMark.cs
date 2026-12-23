using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A range of one line of a <see cref="TextArea"/> drawn in a style of the model's choosing,
/// as a model passes it in <see cref="TextArea.Marks"/>: Vim's <c>matchaddpos</c> with a
/// highlight group. A debugger's current statement, a diagnostic, a diff hunk. Plain data.
/// </summary>
/// <param name="Row">Zero-based line index, as <see cref="TextArea.CursorRow"/> counts.</param>
/// <param name="StartCol">Zero-based UTF-16 index of the first character.</param>
/// <param name="EndCol">
/// Index just past the last character: the range is half open, as a selection is. Clipped to
/// the line, except <see cref="ToEnd"/>, which runs on past the text to the area's right edge.
/// </param>
/// <param name="Style">
/// Laid over the text's own style: what it sets wins, what it leaves unset (normally the
/// foreground) stays the syntax colour's. See <see cref="Theme.ResolveMark"/> for how it is
/// drawn below 256 colours.
/// </param>
public sealed record TextMark(int Row, int StartCol, int EndCol, Style Style)
{
    /// <summary>
    /// An <see cref="EndCol"/> that fills the row from <see cref="StartCol"/> to the area's
    /// right edge, past the end of the text, as <see cref="TextArea.HighlightCursorLine"/> does.
    /// </summary>
    public const int ToEnd = int.MaxValue;

    /// <summary>The whole of line <paramref name="row"/>, to the area's right edge.</summary>
    /// <param name="row">Zero-based line index.</param>
    /// <param name="style">The style to draw it in.</param>
    public static TextMark Line(int row, Style style) => new(row, 0, ToEnd, style);

    /// <summary>True when the mark runs past its line's text to the right edge.</summary>
    public bool FillsToEdge => EndCol == ToEnd;
}
