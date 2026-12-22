namespace ConsoleForge.Layout;

/// <summary>
/// Implemented by a widget that shows text and can say where a position in it is drawn:
/// what <c>Popup</c> asks of the widget it is anchored to when given a line and column
/// rather than a cell. The answer takes in everything that moves text on screen —
/// scrolling, a gutter, characters wider than one cell — so the caller needs none of it.
/// </summary>
public interface ITextLocator : IWidget
{
    /// <summary>
    /// The cell where the character at (<paramref name="row"/>, <paramref name="col"/>) is
    /// drawn, relative to the top-left of <paramref name="region"/>, the widget's own
    /// allocated region. It may lie outside the region — text scrolled out of view — and
    /// the caller decides what that means. A column past the end of the line is the cell
    /// just after the line's last character.
    /// </summary>
    /// <param name="row">Zero-based line index.</param>
    /// <param name="col">Zero-based UTF-16 index into that line, as a cursor column is.</param>
    /// <param name="region">The region the widget was allocated.</param>
    (int Col, int Row) LocateText(int row, int col, Region region);
}
