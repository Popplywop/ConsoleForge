using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// One libghostty-vt terminal: bytes in through <see cref="Write(ReadOnlySpan{byte})"/>,
/// screen state out through the readers.
/// </summary>
/// <remarks>
/// libghostty-vt terminals are not thread-safe, and a test host feeds output from the app
/// thread while the test reads from its own, so every native call goes through one lock.
/// Replies the terminal writes back (device status, Kitty graphics acknowledgements) are
/// collected for <see cref="TakeReplies"/>; they are produced synchronously inside
/// <c>ghostty_terminal_vt_write</c>, so they are complete when <see cref="Write(ReadOnlySpan{byte})"/>
/// returns.
/// </remarks>
internal sealed unsafe class GhosttyScreen : IDisposable
{
    /// <summary>Cell size reported to the terminal, which image placement and size reports use.</summary>
    public const int CellWidthPx = 10;

    /// <inheritdoc cref="CellWidthPx"/>
    public const int CellHeightPx = 20;

    private readonly object _gate = new();
    private readonly GhosttyTerminalHandle _terminal;
    private readonly GhosttyFormatterHandle _formatter;
    private readonly GhosttyRenderStateHandle _renderState;
    private readonly GhosttyRowIteratorHandle _rows;
    private readonly GhosttyRowCellsHandle _cells;
    private readonly List<byte> _replies = [];
    private GCHandle _self;
    private bool _disposed;

    public GhosttyScreen(int columns, int rows)
    {
        GhosttyNative.EnsureAvailable();

        GhosttyNative.Check(
            GhosttyNative.ghostty_terminal_new(0, out _terminal, checked((ushort)columns), checked((ushort)rows)),
            "ghostty_terminal_new");
        try
        {
            // ghostty_terminal_new takes no pixel size; the cell size only arrives with a resize.
            GhosttyNative.Check(
                GhosttyNative.ghostty_terminal_resize(_terminal, (ushort)columns, (ushort)rows, CellWidthPx, CellHeightPx),
                "ghostty_terminal_resize");

            // Weak: the callback only runs inside Write, while this instance is reachable,
            // and a strong handle would keep an undisposed screen alive forever.
            _self = GCHandle.Alloc(this, GCHandleType.Weak);
            GhosttyNative.Check(
                GhosttyNative.ghostty_terminal_set(_terminal, GhosttyTerminalOption.Userdata, (void*)GCHandle.ToIntPtr(_self)),
                "ghostty_terminal_set(USERDATA)");
            delegate* unmanaged<nint, nint, byte*, nuint, void> writePty = &OnWritePty;
            GhosttyNative.Check(
                GhosttyNative.ghostty_terminal_set(_terminal, GhosttyTerminalOption.WritePty, writePty),
                "ghostty_terminal_set(WRITE_PTY)");

            GhosttyNative.Check(
                GhosttyNative.ghostty_formatter_terminal_new(0, out _formatter, _terminal),
                "ghostty_formatter_terminal_new");
            _formatter.PinTerminal(_terminal);

            GhosttyNative.Check(GhosttyNative.ghostty_render_state_new(0, out _renderState), "ghostty_render_state_new");
            GhosttyNative.Check(GhosttyNative.ghostty_render_state_row_iterator_new(0, out _rows), "ghostty_render_state_row_iterator_new");
            GhosttyNative.Check(GhosttyNative.ghostty_render_state_row_cells_new(0, out _cells), "ghostty_render_state_row_cells_new");
        }
        catch
        {
            _cells?.Dispose();
            _rows?.Dispose();
            _renderState?.Dispose();
            _formatter?.Dispose();
            _terminal.Dispose();
            if (_self.IsAllocated) _self.Free();
            throw;
        }
    }

    /// <summary>Feeds raw VT bytes to the terminal.</summary>
    public void Write(ReadOnlySpan<byte> bytes)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            fixed (byte* p = bytes)
                GhosttyNative.ghostty_terminal_vt_write(_terminal, p, (nuint)bytes.Length);
        }
    }

    /// <summary>Feeds <paramref name="text"/> encoded as UTF-8.</summary>
    public void Write(string text) => Write(Encoding.UTF8.GetBytes(text));

    /// <summary>Resizes the grid, keeping the fixed cell size.</summary>
    public void Resize(int columns, int rows)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(
                GhosttyNative.ghostty_terminal_resize(_terminal, checked((ushort)columns), checked((ushort)rows), CellWidthPx, CellHeightPx),
                "ghostty_terminal_resize");
        }
    }

    public int Columns => Get<ushort>(GhosttyTerminalData.Cols);

    public int Rows => Get<ushort>(GhosttyTerminalData.Rows);

    /// <summary>Zero-based cursor position within the active area.</summary>
    public (int Row, int Column) Cursor
    {
        get
        {
            lock (_gate)
                return (Get<ushort>(GhosttyTerminalData.CursorY), Get<ushort>(GhosttyTerminalData.CursorX));
        }
    }

    /// <summary>DECTCEM (mode 25).</summary>
    public bool CursorVisible => Get<byte>(GhosttyTerminalData.CursorVisible) != 0;

    public GhosttyTerminalScreen ActiveScreen => (GhosttyTerminalScreen)Get<int>(GhosttyTerminalData.ActiveScreen);

    /// <summary>The title set by OSC 0/2, or empty when none was set.</summary>
    public string Title
    {
        get
        {
            lock (_gate)
            {
                // Borrowed until the next mutating call, which the lock keeps out until it is copied.
                var s = Get<GhosttyString>(GhosttyTerminalData.Title);
                return s.Len == 0 ? "" : Encoding.UTF8.GetString(s.Ptr, checked((int)s.Len));
            }
        }
    }

    /// <summary>Reads a mode: a DEC private mode (<c>?n</c>) unless <paramref name="ansi"/> is set.</summary>
    public bool GetMode(int mode, bool ansi = false)
    {
        // GhosttyMode packs the number in bits 0-14 and the ANSI flag in bit 15
        // (ghostty_mode_new is a static inline in modes.h, so it is not exported).
        var config = new GhosttyTerminalModeConfig { Mode = (ushort)((mode & 0x7FFF) | (ansi ? 0x8000 : 0)) };
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(
                GhosttyNative.ghostty_terminal_get(_terminal, GhosttyTerminalData.Mode, &config),
                "ghostty_terminal_get(MODE)");
        }
        return config.Value != 0;
    }

    /// <summary>
    /// The active screen as plain text from libghostty-vt's PLAIN formatter: rows joined by
    /// <c>\n</c>, trailing spaces trimmed, trailing blank rows dropped.
    /// </summary>
    public string PlainText()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(
                GhosttyNative.ghostty_formatter_format_alloc(_formatter, 0, out var ptr, out var len),
                "ghostty_formatter_format_alloc");
            try
            {
                return len == 0 ? "" : Encoding.UTF8.GetString(ptr, checked((int)len));
            }
            finally
            {
                GhosttyNative.ghostty_free(0, ptr, len);
            }
        }
    }

    /// <summary>
    /// The active screen, one string per row, every row present. Each cell contributes its
    /// grapheme cluster, or a space when it holds no text; the right half of a wide
    /// character contributes nothing, so a row holding wide characters is shorter in
    /// <see cref="string.Length"/> than <see cref="Columns"/> although it fills every column.
    /// </summary>
    /// <remarks>
    /// Read from the render state rather than the PLAIN formatter: PLAIN drops trailing
    /// blank rows and trailing spaces, so it cannot say which row a line was on.
    /// </remarks>
    public string[] Lines()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(GhosttyNative.ghostty_render_state_update(_renderState, _terminal), "ghostty_render_state_update");

            var lines = new List<string>();
            var row = new StringBuilder();
            Span<byte> utf8 = stackalloc byte[64];

            var rowsHandle = _rows.DangerousGetHandle();
            GhosttyNative.Check(
                GhosttyNative.ghostty_render_state_get(_renderState, GhosttyRenderStateData.RowIterator, &rowsHandle),
                "ghostty_render_state_get(ROW_ITERATOR)");

            while (GhosttyNative.ghostty_render_state_row_iterator_next(_rows))
            {
                var cellsHandle = _cells.DangerousGetHandle();
                GhosttyNative.Check(
                    GhosttyNative.ghostty_render_state_row_get(_rows, GhosttyRenderStateRowData.Cells, &cellsHandle),
                    "ghostty_render_state_row_get(CELLS)");

                row.Clear();
                while (GhosttyNative.ghostty_render_state_row_cells_next(_cells))
                {
                    ulong raw;
                    GhosttyNative.Check(
                        GhosttyNative.ghostty_render_state_row_cells_get(_cells, GhosttyRenderStateRowCellsData.Raw, &raw),
                        "ghostty_render_state_row_cells_get(RAW)");
                    int wide;
                    GhosttyNative.Check(GhosttyNative.ghostty_cell_get(raw, GhosttyCellData.Wide, &wide), "ghostty_cell_get(WIDE)");

                    switch ((GhosttyCellWide)wide)
                    {
                        case GhosttyCellWide.SpacerTail:
                            continue;
                        case GhosttyCellWide.SpacerHead:
                            row.Append(' ');
                            continue;
                    }
                    row.Append(CellText(utf8));
                }
                lines.Add(row.ToString());
            }
            return [.. lines];
        }
    }

    // Caller holds _gate and has positioned _cells on a cell.
    private string CellText(Span<byte> scratch)
    {
        fixed (byte* p = scratch)
        {
            var buffer = new GhosttyBuffer { Ptr = p, Cap = (nuint)scratch.Length };
            var result = GhosttyNative.ghostty_render_state_row_cells_get(_cells, GhosttyRenderStateRowCellsData.GraphemesUtf8, &buffer);
            if (result == GhosttyResult.Success)
                return buffer.Len == 0 ? " " : Encoding.UTF8.GetString(p, (int)buffer.Len);
            if (result != GhosttyResult.OutOfSpace)
                GhosttyNative.Check(result, "ghostty_render_state_row_cells_get(GRAPHEMES_UTF8)");

            // A cluster longer than the scratch buffer: len now holds the size it needs.
            var large = new byte[(int)buffer.Len];
            fixed (byte* q = large)
            {
                buffer = new GhosttyBuffer { Ptr = q, Cap = (nuint)large.Length };
                GhosttyNative.Check(
                    GhosttyNative.ghostty_render_state_row_cells_get(_cells, GhosttyRenderStateRowCellsData.GraphemesUtf8, &buffer),
                    "ghostty_render_state_row_cells_get(GRAPHEMES_UTF8)");
                return Encoding.UTF8.GetString(q, (int)buffer.Len);
            }
        }
    }

    /// <summary>Returns and clears the bytes the terminal has written back since the last call.</summary>
    public byte[] TakeReplies()
    {
        lock (_gate)
        {
            var bytes = _replies.ToArray();
            _replies.Clear();
            return bytes;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            // Row data points into the render state, so iterators go first. The formatter
            // holds a reference on the terminal handle, so the terminal is freed only after
            // the formatter, whichever Dispose runs first.
            _cells.Dispose();
            _rows.Dispose();
            _renderState.Dispose();
            _formatter.Dispose();
            _terminal.Dispose();
            _self.Free();
        }
        GC.SuppressFinalize(this);
    }

    // The SafeHandles free the native objects on their own; only the GCHandle needs this.
    ~GhosttyScreen()
    {
        if (_self.IsAllocated) _self.Free();
    }

    private T Get<T>(GhosttyTerminalData key) where T : unmanaged
    {
        T value = default;
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(GhosttyNative.ghostty_terminal_get(_terminal, key, &value), $"ghostty_terminal_get({key})");
        }
        return value;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    // Runs on the thread inside ghostty_terminal_vt_write, which already holds _gate.
    // It must not call back into the terminal: libghostty-vt is not reentrant.
    [UnmanagedCallersOnly]
    private static void OnWritePty(nint terminal, nint userdata, byte* data, nuint len)
    {
        if (GCHandle.FromIntPtr(userdata).Target is GhosttyScreen screen)
            screen._replies.AddRange(new ReadOnlySpan<byte>(data, checked((int)len)));
    }
}
