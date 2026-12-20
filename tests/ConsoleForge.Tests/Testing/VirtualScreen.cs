using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using ConsoleForge.Layout;

namespace ConsoleForge.Testing;

/// <summary>
/// The screen model behind <see cref="VirtualTerminal"/>: a small VT decoder that measures
/// text with <see cref="TextUtils"/>, so it encodes exactly what ConsoleForge assumes a
/// terminal does. Differential tests compare it against libghostty-vt; where they
/// disagree, ConsoleForge's assumption is what is being tested.
/// </summary>
/// <remarks>
/// Handles what ConsoleForge emits and the common sequences around it: printing with
/// autowrap and scrolling, CUP and relative cursor moves, EL/ED/ECH (erasing with the
/// current background, as xterm does), SGR, DEC private modes, DECSCUSR, DECSC/DECRC, and
/// string sequences (OSC, DCS, APC, SOS, PM), of which only the OSC 0/2 title and
/// the OSC 8 hyperlink are interpreted. Not thread-safe; <see cref="VirtualTerminal"/> serializes access.
/// </remarks>
internal sealed class VirtualScreen
{
    private struct Cell
    {
        public string Text;   // grapheme; "" for the right half of a wide character
        public int Width;     // 1 or 2; 0 for the right half of a wide character
        public CellStyle Style;

        public static Cell Blank(CellStyle style) => new() { Text = " ", Width = 1, Style = style };
    }

    private Cell[] _primary;
    private Cell[] _alternate;
    private bool _onAlternate;
    private int _row;
    private int _col;
    private bool _pendingWrap;
    private (int Row, int Col, CellStyle Pen)? _savedCursor;
    private CellStyle _pen;
    // The open OSC 8 target. Not part of the pen: SGR 0 does not end a link, and a saved
    // cursor does not carry one.
    private string? _link;
    private CursorShape _shape = CursorShape.Block;
    private readonly Dictionary<int, bool> _decModes = new() { [7] = true, [25] = true };

    // Where the last base character went, so a zero-width rune after it can join it.
    private int _lastCell = -1;

    // Parser state carried between Write calls: a sequence may be split across them.
    private readonly StringBuilder _pending = new();

    public VirtualScreen(int columns, int rows)
    {
        Columns = columns;
        Rows = rows;
        _primary = NewGrid(columns * rows);
        _alternate = NewGrid(columns * rows);
    }

    public int Columns { get; private set; }

    public int Rows { get; private set; }

    public string Title { get; set; } = "";

    private Cell[] Grid => _onAlternate ? _alternate : _primary;

    // ── Direct state changes (ITerminal calls that write no bytes in VirtualTerminal) ──

    public void SetDecMode(int mode, bool on)
    {
        if (mode is 1049 or 1047 or 47)
        {
            SwitchScreen(on, saveCursor: mode == 1049);
        }
        _decModes[mode] = on;
    }

    public void MoveCursor(int row, int col)
    {
        _row = Math.Clamp(row, 0, Rows - 1);
        _col = Math.Clamp(col, 0, Columns - 1);
        _pendingWrap = false;
        _lastCell = -1;
    }

    public void ClearScreen()
    {
        Array.Fill(Grid, Cell.Blank(CellStyle.Default));
        _lastCell = -1;
    }

    public void Resize(int columns, int rows)
    {
        _primary = Resized(_primary, columns, rows);
        _alternate = Resized(_alternate, columns, rows);
        Columns = columns;
        Rows = rows;
        MoveCursor(_row, _col);
    }

    // ── Reading ───────────────────────────────────────────────────────

    public string[] Lines()
    {
        var lines = new string[Rows];
        var sb = new StringBuilder(Columns);
        for (var r = 0; r < Rows; r++)
        {
            sb.Clear();
            for (var c = 0; c < Columns; c++) sb.Append(Grid[r * Columns + c].Text);
            lines[r] = sb.ToString();
        }
        return lines;
    }

    public ScreenSnapshot Snapshot()
    {
        var cells = ImmutableArray.CreateBuilder<SnapshotCell>(Columns * Rows);
        foreach (var cell in Grid) cells.Add(new SnapshotCell(cell.Text, cell.Width, cell.Style));

        var modes = ImmutableSortedDictionary.CreateBuilder<int, bool>();
        foreach (var mode in ScreenSnapshot.TrackedModes) modes[mode] = _decModes.GetValueOrDefault(mode);

        return new ScreenSnapshot(
            Columns, Rows, cells.MoveToImmutable(),
            (_row, _col),
            _decModes.GetValueOrDefault(25),
            _shape,
            _onAlternate ? ScreenBuffer.Alternate : ScreenBuffer.Primary,
            Title,
            modes.ToImmutable());
    }

    // ── Decoding ──────────────────────────────────────────────────────

    public void Apply(string text)
    {
        if (_pending.Length > 0)
        {
            text = _pending + text;
            _pending.Clear();
        }

        int i = 0;
        while (i < text.Length)
        {
            char ch = text[i];
            if (ch == '\x1b')
            {
                int consumed = Escape(text, i);
                if (consumed < 0)
                {
                    // Incomplete: keep it for the next write.
                    _pending.Append(text, i, text.Length - i);
                    return;
                }
                i += consumed;
                continue;
            }

            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 >= text.Length)
                {
                    _pending.Append(ch);
                    return;
                }
                if (char.IsLowSurrogate(text[i + 1]))
                {
                    Print(new Rune(ch, text[i + 1]));
                    i += 2;
                }
                else
                {
                    Print(Rune.ReplacementChar); // unpaired
                    i++;
                }
                continue;
            }

            if (char.IsLowSurrogate(ch))
            {
                Print(Rune.ReplacementChar); // unpaired
                i++;
                continue;
            }

            if (ch < 0x20 || ch == 0x7F)
                Control(ch);
            else
                Print(new Rune(ch));
            i++;
        }
    }

    private void Control(char ch)
    {
        switch (ch)
        {
            case '\r':
                _col = 0;
                _pendingWrap = false;
                break;
            case '\n':
            case '\v':
            case '\f':
                LineFeed();
                break;
            case '\b':
                if (_col > 0) _col--;
                _pendingWrap = false;
                break;
            case '\t':
                _col = Math.Min(Columns - 1, (_col / 8 + 1) * 8);
                _pendingWrap = false;
                break;
        }
        _lastCell = -1;
    }

    private void LineFeed()
    {
        _pendingWrap = false;
        if (_row == Rows - 1) ScrollUp();
        else _row++;
    }

    private void ScrollUp()
    {
        var grid = Grid;
        Array.Copy(grid, Columns, grid, 0, Columns * (Rows - 1));
        Array.Fill(grid, Cell.Blank(EraseStyle), Columns * (Rows - 1), Columns);
    }

    // ── Printing ──────────────────────────────────────────────────────

    private void Print(Rune rune)
    {
        if (ContinuesCluster(rune))
        {
            Join(rune);
            return;
        }

        string text = rune.ToString();
        int width = TextUtils.ClusterWidth(text);
        if (width == 0) return; // a mark with no base: RenderContext draws nothing

        if (_pendingWrap)
        {
            _col = 0;
            LineFeed();
        }

        if (width == 2 && _col == Columns - 1)
        {
            // No room for both halves: the last column stays blank and the glyph wraps.
            Displace(_row * Columns + _col);
            Grid[_row * Columns + _col] = Cell.Blank(_pen);
            _col = 0;
            LineFeed();
        }

        int idx = _row * Columns + _col;
        Displace(idx);
        if (width == 2) Displace(idx + 1);

        var drawn = _pen with { Link = _link };
        Grid[idx] = new Cell { Text = text, Width = width, Style = drawn };
        if (width == 2) Grid[idx + 1] = new Cell { Text = "", Width = 0, Style = drawn };
        _lastCell = idx;

        if (_col + width >= Columns)
        {
            _col = Columns - 1;
            _pendingWrap = true;
        }
        else
        {
            _col += width;
        }
    }

    /// <summary>
    /// Whether <paramref name="rune"/> extends the grapheme cluster in the last printed
    /// cell, as a terminal with mode 2027 decides it: by the cluster rule TextUtils
    /// measures with, .NET's segmentation as tailored to ghostty's.
    /// </summary>
    private bool ContinuesCluster(Rune rune)
    {
        // Nothing below U+0300 extends a cluster (CR LF never reaches Print).
        if (_lastCell < 0 || rune.Value < 0x300) return false;
        string text = Grid[_lastCell].Text + rune.ToString();
        return TextUtils.NextCluster(text, out _) == text.Length;
    }

    /// <summary>
    /// A rune that continues the last cell's cluster joins it, and the cell takes the
    /// cluster's width by TextUtils' rule: a narrow cell widens to two columns when the
    /// rune is VS16 or otherwise takes room (a spacing mark, a ZWJ-joined pictograph, an
    /// emoji modifier), and a wide one narrows with VS15. A selector after a code point
    /// that takes none is not stored, as ghostty does not store it.
    /// </summary>
    private void Join(Rune rune)
    {
        ref var cell = ref Grid[_lastCell];
        if (rune.Value is 0xFE0E or 0xFE0F)
        {
            var last = cell.Text.EnumerateRunes().Last();
            if (!TextUtils.IsEmojiVariationBase(last)) return;
        }
        cell.Text += rune.ToString();

        int width = TextUtils.ClusterWidth(cell.Text);
        int col = _lastCell % Columns;
        if (width == 1 && cell.Width == 2)
        {
            // VS15 narrowed it: the right half goes, and the cursor follows the cell.
            cell.Width = 1;
            Grid[_lastCell + 1] = Cell.Blank(cell.Style);
            _pendingWrap = false;
            _col = col + 1;
            return;
        }

        if (cell.Width != 1 || width != 2) return;
        if (col == Columns - 1) return; // no room for a right half
        Displace(_lastCell + 1);
        cell.Width = 2;
        Grid[_lastCell + 1] = new Cell { Text = "", Width = 0, Style = cell.Style };
        // Nothing has moved the cursor since the base was printed (a move forgets
        // _lastCell), so it sits just after the base; move it past the right half.
        _pendingWrap = col + 2 >= Columns;
        _col = _pendingWrap ? Columns - 1 : col + 2;
    }

    /// <summary>Before overwriting cell <paramref name="idx"/>, blank whatever half of a wide character it breaks.</summary>
    private void Displace(int idx)
    {
        var grid = Grid;
        int rowStart = idx / Columns * Columns;
        if (grid[idx].Width == 0 && idx > rowStart && grid[idx - 1].Width == 2)
            grid[idx - 1] = Cell.Blank(grid[idx - 1].Style);
        else if (grid[idx].Width == 2 && idx + 1 < rowStart + Columns)
            grid[idx + 1] = Cell.Blank(grid[idx + 1].Style);
    }

    // ── Escape sequences ──────────────────────────────────────────────

    /// <summary>Handles the sequence starting at <paramref name="start"/>; returns its length, or -1 if incomplete.</summary>
    private int Escape(string s, int start)
    {
        if (start + 1 >= s.Length) return -1;
        char kind = s[start + 1];
        switch (kind)
        {
            case '[':
                return Csi(s, start);
            case ']': // OSC
            case 'P': // DCS
            case '_': // APC
            case 'X': // SOS
            case '^': // PM
                return StringSequence(s, start, kind);
            case '7':
                _savedCursor = (_row, _col, _pen);
                return 2;
            case '8':
                if (_savedCursor is { } saved) { _row = saved.Row; _col = saved.Col; _pen = saved.Pen; }
                _pendingWrap = false;
                return 2;
            default:
                // Other escapes: intermediates (0x20-0x2F) then one final byte.
                int j = start + 1;
                while (j < s.Length && s[j] is >= ' ' and <= '/') j++;
                return j < s.Length ? j - start + 1 : -1;
        }
    }

    // A string sequence runs to BEL (OSC only, by convention any) or ST (ESC \).
    private int StringSequence(string s, int start, char kind)
    {
        for (int j = start + 2; j < s.Length; j++)
        {
            int end;
            if (s[j] == '\a') end = j + 1;
            else if (s[j] == '\x1b' && j + 1 < s.Length && s[j + 1] == '\\') end = j + 2;
            else if (s[j] == '\x1b' && j + 1 >= s.Length) return -1;
            else continue;

            if (kind == ']') Osc(s[(start + 2)..j]);
            return end - start;
        }
        return -1;
    }

    private void Osc(string body)
    {
        int semi = body.IndexOf(';');
        if (semi < 0) return;
        if (body[..semi] is "0" or "2") Title = body[(semi + 1)..];
        else if (body[..semi] == "8")
        {
            // 8 ; params ; URI. An empty URI ends the link.
            int uri = body.IndexOf(';', semi + 1);
            if (uri < 0) return;
            _link = uri + 1 < body.Length ? body[(uri + 1)..] : null;
        }
    }

    private int Csi(string s, int start)
    {
        int j = start + 2;
        while (j < s.Length && s[j] is < '@' or > '~') j++;
        if (j >= s.Length) return -1;

        char final = s[j];
        string body = s[(start + 2)..j];
        char prefix = body.Length > 0 && body[0] is '?' or '>' or '<' or '=' ? body[0] : '\0';
        if (prefix != '\0') body = body[1..];
        string intermediates = new(body.Where(c => c is >= ' ' and <= '/').ToArray());
        string paramText = new(body.Where(c => c is not (>= ' ' and <= '/')).ToArray());

        if (prefix == '?')
        {
            if (final is 'h' or 'l')
                foreach (var p in Params(paramText)) SetDecMode(p, final == 'h');
        }
        else if (prefix == '\0' && intermediates == " " && final == 'q')
        {
            _shape = Arg(paramText, 0, 0) switch
            {
                3 or 4 => CursorShape.Underline,
                5 or 6 => CursorShape.Bar,
                _ => CursorShape.Block,
            };
        }
        else if (prefix == '\0' && intermediates.Length == 0)
        {
            Command(final, paramText);
        }
        return j - start + 1;
    }

    private void Command(char final, string paramText)
    {
        int n = Math.Max(1, Arg(paramText, 0, 1));
        switch (final)
        {
            case 'H':
            case 'f':
                MoveCursor(Arg(paramText, 0, 1) - 1, Arg(paramText, 1, 1) - 1);
                return;
            case 'A': MoveCursor(_row - n, _col); return;
            case 'B': MoveCursor(_row + n, _col); return;
            case 'C': MoveCursor(_row, _col + n); return;
            case 'D': MoveCursor(_row, _col - n); return;
            case 'E': MoveCursor(_row + n, 0); return;
            case 'F': MoveCursor(_row - n, 0); return;
            case 'G': MoveCursor(_row, n - 1); return;
            case 'd': MoveCursor(n - 1, _col); return;
            case 'K': EraseLine(Arg(paramText, 0, 0)); return;
            case 'J': EraseDisplay(Arg(paramText, 0, 0)); return;
            case 'X': Erase(_row * Columns + _col, Math.Min(n, Columns - _col)); return;
            case 'm': Sgr(paramText); return;
            case 's': _savedCursor = (_row, _col, _pen); return;
            case 'u':
                if (_savedCursor is { } saved) MoveCursor(saved.Row, saved.Col);
                return;
        }
    }

    // ── Erasing ───────────────────────────────────────────────────────

    // Erased cells keep only the background of the current pen (xterm's "bce").
    private CellStyle EraseStyle => CellStyle.Default with { Background = _pen.Background };

    private void Erase(int from, int count)
    {
        if (count <= 0) return;
        var grid = Grid;
        Displace(from);
        Displace(from + count - 1);
        Array.Fill(grid, Cell.Blank(EraseStyle), from, count);
        _pendingWrap = false;
        _lastCell = -1;
    }

    private void EraseLine(int mode)
    {
        int rowStart = _row * Columns;
        switch (mode)
        {
            case 0: Erase(rowStart + _col, Columns - _col); break;
            case 1: Erase(rowStart, _col + 1); break;
            case 2: Erase(rowStart, Columns); break;
        }
    }

    private void EraseDisplay(int mode)
    {
        int here = _row * Columns + _col;
        switch (mode)
        {
            case 0: Erase(here, Columns * Rows - here); break;
            case 1: Erase(0, here + 1); break;
            case 2:
            case 3: Erase(0, Columns * Rows); break;
        }
    }

    // ── SGR ───────────────────────────────────────────────────────────

    private void Sgr(string paramText)
    {
        // Each ';' group may carry ':' sub-parameters (4:3, 38:2::r:g:b).
        var groups = paramText.Length == 0 ? [""] : paramText.Split(';');
        for (int g = 0; g < groups.Length; g++)
        {
            var sub = groups[g].Split(':');
            int code = sub[0].Length == 0 ? 0 : int.Parse(sub[0]);
            switch (code)
            {
                case 0: _pen = CellStyle.Default; break;
                case 1: Attr(CellAttributes.Bold, true); break;
                case 2: Attr(CellAttributes.Faint, true); break;
                case 3: Attr(CellAttributes.Italic, true); break;
                case 4:
                    _pen = _pen with { Underline = sub.Length > 1 && int.TryParse(sub[1], out var u) ? (UnderlineStyle)u : UnderlineStyle.Single };
                    break;
                case 5: Attr(CellAttributes.Blink, true); break;
                case 7: Attr(CellAttributes.Inverse, true); break;
                case 8: Attr(CellAttributes.Invisible, true); break;
                case 9: Attr(CellAttributes.Strikethrough, true); break;
                case 21: _pen = _pen with { Underline = UnderlineStyle.Double }; break;
                case 22: Attr(CellAttributes.Bold | CellAttributes.Faint, false); break;
                case 23: Attr(CellAttributes.Italic, false); break;
                case 24: _pen = _pen with { Underline = UnderlineStyle.None }; break;
                case 25: Attr(CellAttributes.Blink, false); break;
                case 27: Attr(CellAttributes.Inverse, false); break;
                case 28: Attr(CellAttributes.Invisible, false); break;
                case 29: Attr(CellAttributes.Strikethrough, false); break;
                case 53: Attr(CellAttributes.Overline, true); break;
                case 55: Attr(CellAttributes.Overline, false); break;
                case >= 30 and <= 37: _pen = _pen with { Foreground = CellColor.FromPalette(code - 30) }; break;
                case >= 90 and <= 97: _pen = _pen with { Foreground = CellColor.FromPalette(code - 90 + 8) }; break;
                case 39: _pen = _pen with { Foreground = CellColor.Default }; break;
                case >= 40 and <= 47: _pen = _pen with { Background = CellColor.FromPalette(code - 40) }; break;
                case >= 100 and <= 107: _pen = _pen with { Background = CellColor.FromPalette(code - 100 + 8) }; break;
                case 49: _pen = _pen with { Background = CellColor.Default }; break;
                case 59: _pen = _pen with { UnderlineColor = CellColor.Default }; break;
                case 38 or 48 or 58:
                {
                    var color = ExtendedColor(groups, ref g, sub);
                    if (color is not { } c) break;
                    _pen = code switch
                    {
                        38 => _pen with { Foreground = c },
                        48 => _pen with { Background = c },
                        _ => _pen with { UnderlineColor = c },
                    };
                    break;
                }
            }
        }
    }

    // 38;5;n / 38;2;r;g;b, or the colon forms 38:5:n / 38:2::r:g:b / 38:2:r:g:b.
    private static CellColor? ExtendedColor(string[] groups, ref int g, string[] sub)
    {
        string[] args;
        if (sub.Length > 1)
        {
            args = sub[1..];
            if (args[0] == "2" && args.Length == 5) args = ["2", args[2], args[3], args[4]]; // drop colorspace id
        }
        else
        {
            int kindAt = g + 1;
            if (kindAt >= groups.Length) return null;
            int take = groups[kindAt] == "5" ? 2 : groups[kindAt] == "2" ? 4 : 1;
            args = groups[kindAt..Math.Min(groups.Length, kindAt + take)];
            g += args.Length;
        }

        static byte B(string s) => (byte)Math.Clamp(s.Length == 0 ? 0 : int.Parse(s), 0, 255);
        return args switch
        {
            ["5", var n] => CellColor.FromPalette(B(n)),
            ["2", var r, var gr, var b] => CellColor.FromRgb(B(r), B(gr), B(b)),
            _ => null,
        };
    }

    private void Attr(CellAttributes attr, bool on) =>
        _pen = _pen with { Attributes = on ? _pen.Attributes | attr : _pen.Attributes & ~attr };

    // ── Helpers ───────────────────────────────────────────────────────

    private void SwitchScreen(bool alternate, bool saveCursor)
    {
        if (alternate == _onAlternate) return;
        if (alternate)
        {
            if (saveCursor) _savedCursor = (_row, _col, _pen);
            _onAlternate = true;
            Array.Fill(_alternate, Cell.Blank(CellStyle.Default));
        }
        else
        {
            _onAlternate = false;
            if (saveCursor && _savedCursor is { } saved)
            {
                _row = saved.Row;
                _col = saved.Col;
                _pen = saved.Pen;
            }
        }
        _pendingWrap = false;
        _lastCell = -1;
    }

    private static IEnumerable<int> Params(string paramText) =>
        paramText.Split(';').Select(p => int.TryParse(p, out var v) ? v : 0);

    private static int Arg(string paramText, int index, int fallback)
    {
        var parts = paramText.Split(';');
        return index < parts.Length && int.TryParse(parts[index], out var v) && v != 0 ? v : fallback;
    }

    private static Cell[] NewGrid(int size)
    {
        var grid = new Cell[size];
        Array.Fill(grid, Cell.Blank(CellStyle.Default));
        return grid;
    }

    private Cell[] Resized(Cell[] grid, int columns, int rows)
    {
        var next = NewGrid(columns * rows);
        for (int r = 0; r < Math.Min(rows, Rows); r++)
            for (int c = 0; c < Math.Min(columns, Columns); c++)
                next[r * columns + c] = grid[r * Columns + c];
        // A wide character cut at the new right edge loses its right half.
        if (columns < Columns)
            for (int r = 0; r < Math.Min(rows, Rows); r++)
                if (next[r * columns + columns - 1].Width == 2)
                    next[r * columns + columns - 1] = Cell.Blank(next[r * columns + columns - 1].Style);
        return next;
    }
}
