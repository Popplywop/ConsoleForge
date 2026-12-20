using System.Collections.Immutable;
using System.Text;

namespace ConsoleForge.Testing;

/// <summary>Which of a terminal's two screens is showing.</summary>
public enum ScreenBuffer
{
    Primary,
    Alternate,
}

/// <summary>Cursor shape, as DECSCUSR sets it.</summary>
public enum CursorShape
{
    Block,
    Underline,
    Bar,
    BlockHollow,
}

/// <summary>Underline style; the numbering is SGR 4:n (and libghostty-vt's GhosttySgrUnderline).</summary>
public enum UnderlineStyle
{
    None = 0,
    Single = 1,
    Double = 2,
    Curly = 3,
    Dotted = 4,
    Dashed = 5,
}

/// <summary>On/off text attributes. Bit values match libghostty-vt's GHOSTTY_STYLE_FLAG_*.</summary>
[Flags]
public enum CellAttributes : ushort
{
    None = 0,
    Bold = 1 << 0,
    Italic = 1 << 1,
    Faint = 1 << 2,
    Blink = 1 << 3,
    Inverse = 1 << 4,
    Invisible = 1 << 5,
    Strikethrough = 1 << 6,
    Overline = 1 << 7,
}

/// <summary>How a <see cref="CellColor"/> is specified.</summary>
public enum CellColorKind : byte
{
    /// <summary>Not set: the terminal's default.</summary>
    Default,
    /// <summary>An index into the 256-color palette (0-15 are the ANSI colors).</summary>
    Palette,
    Rgb,
}

/// <summary>A color as the terminal stores it, before palette lookup.</summary>
public readonly record struct CellColor(CellColorKind Kind, byte Index, byte R, byte G, byte B)
{
    public static CellColor Default => default;

    public static CellColor FromPalette(int index) => new(CellColorKind.Palette, (byte)index, 0, 0, 0);

    public static CellColor FromRgb(byte r, byte g, byte b) => new(CellColorKind.Rgb, 0, r, g, b);

    public override string ToString() => Kind switch
    {
        CellColorKind.Palette => $"palette {Index}",
        CellColorKind.Rgb => $"#{R:X2}{G:X2}{B:X2}",
        _ => "default",
    };
}

/// <summary>How a cell is drawn: colors, attributes, underline style and hyperlink.</summary>
/// <param name="Link">The OSC 8 target the cell belongs to, or null. Left null by the ghostty host, which does not read it back.</param>
public readonly record struct CellStyle(
    CellColor Foreground,
    CellColor Background,
    CellColor UnderlineColor,
    CellAttributes Attributes,
    UnderlineStyle Underline,
    string? Link = null)
{
    public static CellStyle Default => default;

    public override string ToString()
    {
        if (this == Default) return "default";
        var parts = new List<string>();
        if (Foreground != CellColor.Default) parts.Add($"fg {Foreground}");
        if (Background != CellColor.Default) parts.Add($"bg {Background}");
        if (UnderlineColor != CellColor.Default) parts.Add($"ul-color {UnderlineColor}");
        if (Attributes != CellAttributes.None) parts.Add(Attributes.ToString());
        if (Underline != UnderlineStyle.None) parts.Add($"underline {Underline}");
        if (Link is not null) parts.Add($"link {Link}");
        return string.Join(", ", parts);
    }
}

/// <summary>
/// One column of a row. A wide character is a cell of <see cref="Width"/> 2 followed by a
/// spacer of width 0 and empty <see cref="Grapheme"/>; a blank cell is a space of width 1.
/// </summary>
public readonly record struct SnapshotCell(string Grapheme, int Width, CellStyle Style)
{
    public static SnapshotCell Blank => new(" ", 1, CellStyle.Default);

    public bool IsSpacer => Width == 0;
}

/// <summary>
/// An immutable picture of a terminal: every cell of the active screen, the cursor, which
/// screen is showing, the title and a fixed set of modes. Produced by
/// <see cref="VirtualTerminal.Snapshot"/> (ConsoleForge's own assumptions about a terminal)
/// and by the ghostty host (a real terminal), so the two can be compared cell by cell.
/// </summary>
public sealed class ScreenSnapshot
{
    /// <summary>
    /// DEC private modes captured in <see cref="Modes"/>: the ones ConsoleForge sets.
    /// 25 cursor visible, 1000/1002/1003 mouse tracking, 1006 SGR mouse, 1004 focus reports, 1049 alternate
    /// screen, 2004 bracketed paste, 2026 synchronized output.
    /// </summary>
    public static ImmutableArray<int> TrackedModes { get; } = [25, 1000, 1002, 1003, 1004, 1006, 1049, 2004, 2026];

    public ScreenSnapshot(
        int columns,
        int rows,
        ImmutableArray<SnapshotCell> cells,
        (int Row, int Column) cursor,
        bool cursorVisible,
        CursorShape cursorShape,
        ScreenBuffer activeScreen,
        string title,
        ImmutableSortedDictionary<int, bool> modes)
    {
        if (cells.Length != columns * rows)
            throw new ArgumentException($"expected {columns * rows} cells, got {cells.Length}", nameof(cells));
        Columns = columns;
        Rows = rows;
        Cells = cells;
        Cursor = cursor;
        CursorVisible = cursorVisible;
        CursorShape = cursorShape;
        ActiveScreen = activeScreen;
        Title = title;
        Modes = modes;
    }

    /// <summary>What a cell's link is when only whether it has one is known: see <see cref="WithLinksAsPresence"/>.</summary>
    public const string LinkPresent = "(link)";

    /// <summary>
    /// This snapshot with every link target replaced by <see cref="LinkPresent"/>, to compare
    /// with a terminal that can say which cells are links but not where they lead.
    /// </summary>
    public ScreenSnapshot WithLinksAsPresence() => new(
        Columns, Rows,
        [.. Cells.Select(c => c.Style.Link is null ? c : c with { Style = c.Style with { Link = LinkPresent } })],
        Cursor, CursorVisible, CursorShape, ActiveScreen, Title, Modes);

    public int Columns { get; }

    public int Rows { get; }

    /// <summary>Row-major, <see cref="Columns"/> × <see cref="Rows"/>.</summary>
    public ImmutableArray<SnapshotCell> Cells { get; }

    public SnapshotCell this[int row, int column] => Cells[row * Columns + column];

    /// <summary>Zero-based.</summary>
    public (int Row, int Column) Cursor { get; }

    public bool CursorVisible { get; }

    public CursorShape CursorShape { get; }

    public ScreenBuffer ActiveScreen { get; }

    public string Title { get; }

    /// <summary>The <see cref="TrackedModes"/> and whether each is set.</summary>
    public ImmutableSortedDictionary<int, bool> Modes { get; }

    /// <summary>The text of row <paramref name="row"/>: every cell's grapheme, spacers contributing nothing.</summary>
    public string RowText(int row)
    {
        var sb = new StringBuilder(Columns);
        for (var c = 0; c < Columns; c++) sb.Append(this[row, c].Grapheme);
        return sb.ToString();
    }

    /// <summary>All rows' text joined with newlines.</summary>
    public string Text => string.Join("\n", Enumerable.Range(0, Rows).Select(RowText));

    /// <summary>
    /// Every way <paramref name="other"/> differs from this snapshot, one line each, in a
    /// stable order; empty when they agree. Cell differences are capped per kind so a
    /// shifted row reports where it starts rather than every column after it.
    /// </summary>
    public IReadOnlyList<string> Diff(ScreenSnapshot other, int maxCellDiffs = 20)
    {
        var diffs = new List<string>();
        if ((Columns, Rows) != (other.Columns, other.Rows))
        {
            diffs.Add($"size: {Columns}x{Rows} vs {other.Columns}x{other.Rows}");
            return diffs;
        }

        int cellDiffs = 0;
        for (var r = 0; r < Rows; r++)
        {
            for (var c = 0; c < Columns; c++)
            {
                var a = this[r, c];
                var b = other[r, c];
                if (a == b) continue;
                if (++cellDiffs > maxCellDiffs) continue;
                var what = new List<string>();
                if (a.Grapheme != b.Grapheme) what.Add($"grapheme {Show(a.Grapheme)} vs {Show(b.Grapheme)}");
                if (a.Width != b.Width) what.Add($"width {a.Width} vs {b.Width}");
                if (a.Style != b.Style) what.Add($"style [{a.Style}] vs [{b.Style}]");
                diffs.Add($"cell ({r},{c}): {string.Join("; ", what)}");
            }
        }
        if (cellDiffs > maxCellDiffs) diffs.Add($"... {cellDiffs - maxCellDiffs} more differing cells");

        if (Cursor != other.Cursor) diffs.Add($"cursor: {Cursor} vs {other.Cursor}");
        if (CursorVisible != other.CursorVisible) diffs.Add($"cursor visible: {CursorVisible} vs {other.CursorVisible}");
        if (CursorShape != other.CursorShape) diffs.Add($"cursor shape: {CursorShape} vs {other.CursorShape}");
        if (ActiveScreen != other.ActiveScreen) diffs.Add($"active screen: {ActiveScreen} vs {other.ActiveScreen}");
        if (Title != other.Title) diffs.Add($"title: {Show(Title)} vs {Show(other.Title)}");
        foreach (var mode in TrackedModes)
        {
            var a = Modes.GetValueOrDefault(mode);
            var b = other.Modes.GetValueOrDefault(mode);
            if (a != b) diffs.Add($"mode ?{mode}: {a} vs {b}");
        }
        return diffs;
    }

    private static string Show(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (var rune in s.EnumerateRunes())
        {
            if (rune.Value is >= 0x20 and < 0x7F) sb.Append((char)rune.Value);
            else sb.Append($"\\u{{{rune.Value:X}}}");
        }
        return sb.Append('"').ToString();
    }
}
