using System.Collections.Immutable;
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
            var rows = ReadRows();
            var lines = new string[rows.Count];
            var sb = new StringBuilder();
            for (var r = 0; r < rows.Count; r++)
            {
                sb.Clear();
                foreach (var cell in rows[r]) sb.Append(cell.Grapheme);
                lines[r] = sb.ToString();
            }
            return lines;
        }
    }

    /// <summary>
    /// The active screen as a <see cref="ScreenSnapshot"/>: every cell with its grapheme,
    /// width and style, plus cursor, active screen, title and the tracked modes.
    /// </summary>
    public ScreenSnapshot Snapshot()
    {
        lock (_gate)
        {
            var rows = ReadRows();
            var cells = ImmutableArray.CreateBuilder<SnapshotCell>();
            foreach (var row in rows) cells.AddRange(row);

            int shape;
            GhosttyNative.Check(
                GhosttyNative.ghostty_render_state_get(_renderState, GhosttyRenderStateData.CursorVisualStyle, &shape),
                "ghostty_render_state_get(CURSOR_VISUAL_STYLE)");

            var modes = ImmutableSortedDictionary.CreateBuilder<int, bool>();
            foreach (var mode in ScreenSnapshot.TrackedModes) modes[mode] = GetMode(mode);

            return new ScreenSnapshot(
                Columns, rows.Count, cells.ToImmutable(),
                Cursor,
                CursorVisible,
                (GhosttyCursorStyle)shape switch
                {
                    GhosttyCursorStyle.Bar => CursorShape.Bar,
                    GhosttyCursorStyle.Underline => CursorShape.Underline,
                    GhosttyCursorStyle.BlockHollow => CursorShape.BlockHollow,
                    _ => CursorShape.Block,
                },
                ActiveScreen == GhosttyTerminalScreen.Alternate ? ScreenBuffer.Alternate : ScreenBuffer.Primary,
                Title,
                modes.ToImmutable());
        }
    }

    /// <summary>
    /// Sets a DEC private mode's current value and the value a reset restores, without
    /// writing a sequence (GHOSTTY_TERMINAL_OPT_MODE_DEFAULT).
    /// </summary>
    public void SetModeDefault(int mode, bool value)
    {
        var config = new GhosttyTerminalModeConfig { Mode = (ushort)(mode & 0x7FFF), Value = value ? (byte)1 : (byte)0 };
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(
                GhosttyNative.ghostty_terminal_set(_terminal, GhosttyTerminalOption.ModeDefault, &config),
                "ghostty_terminal_set(MODE_DEFAULT)");
        }
    }

    // Caller holds _gate. Updates the render state and reads every viewport cell.
    private List<SnapshotCell[]> ReadRows()
    {
        ThrowIfDisposed();
        GhosttyNative.Check(GhosttyNative.ghostty_render_state_update(_renderState, _terminal), "ghostty_render_state_update");

        var rows = new List<SnapshotCell[]>();
        var row = new List<SnapshotCell>();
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
                row.Add(ReadCell(utf8));
            rows.Add([.. row]);
        }
        return rows;
    }

    // Caller holds _gate and has positioned _cells on a cell.
    private SnapshotCell ReadCell(Span<byte> scratch)
    {
        ulong raw;
        GhosttyNative.Check(
            GhosttyNative.ghostty_render_state_row_cells_get(_cells, GhosttyRenderStateRowCellsData.Raw, &raw),
            "ghostty_render_state_row_cells_get(RAW)");
        int wide, tag;
        GhosttyNative.Check(GhosttyNative.ghostty_cell_get(raw, GhosttyCellData.Wide, &wide), "ghostty_cell_get(WIDE)");
        GhosttyNative.Check(GhosttyNative.ghostty_cell_get(raw, GhosttyCellData.ContentTag, &tag), "ghostty_cell_get(CONTENT_TAG)");

        GhosttyStyle native;
        GhosttyNative.Check(
            GhosttyNative.ghostty_render_state_row_cells_get(_cells, GhosttyRenderStateRowCellsData.Style, &native),
            "ghostty_render_state_row_cells_get(STYLE)");
        var style = ToCellStyle(native);

        // ghostty says only whether a cell has a link here; the target would take a grid
        // reference per cell. So the snapshot holds a stand-in, and a comparison with
        // another terminal collapses its links the same way (ScreenSnapshot.WithLinksAsPresence).
        byte hasLink;
        GhosttyNative.Check(GhosttyNative.ghostty_cell_get(raw, GhosttyCellData.HasHyperlink, &hasLink), "ghostty_cell_get(HAS_HYPERLINK)");
        if (hasLink != 0) style = style with { Link = ScreenSnapshot.LinkPresent };

        // An erase with a background set leaves no text and no style, only a background
        // color in the cell itself.
        switch ((GhosttyCellContentTag)tag)
        {
            case GhosttyCellContentTag.BgColorPalette:
            {
                byte index;
                GhosttyNative.Check(GhosttyNative.ghostty_cell_get(raw, GhosttyCellData.ColorPalette, &index), "ghostty_cell_get(COLOR_PALETTE)");
                style = style with { Background = CellColor.FromPalette(index) };
                break;
            }
            case GhosttyCellContentTag.BgColorRgb:
            {
                GhosttyColorRgb rgb;
                GhosttyNative.Check(GhosttyNative.ghostty_cell_get(raw, GhosttyCellData.ColorRgb, &rgb), "ghostty_cell_get(COLOR_RGB)");
                style = style with { Background = CellColor.FromRgb(rgb.R, rgb.G, rgb.B) };
                break;
            }
        }

        return (GhosttyCellWide)wide switch
        {
            GhosttyCellWide.SpacerTail => new SnapshotCell("", 0, style),
            // Padding left where a wide character wrapped: shows as a blank column.
            GhosttyCellWide.SpacerHead => new SnapshotCell(" ", 1, style),
            GhosttyCellWide.Wide => new SnapshotCell(CellText(scratch), 2, style),
            _ => new SnapshotCell(CellText(scratch), 1, style),
        };
    }

    private static CellStyle ToCellStyle(GhosttyStyle s) => new(
        ToCellColor(s.Fg),
        ToCellColor(s.Bg),
        ToCellColor(s.Underline),
        (CellAttributes)(s.Flags & 0xFF),
        (UnderlineStyle)((s.Flags >> 8) & 0x7));

    private static CellColor ToCellColor(GhosttyStyleColor c) => c.Tag switch
    {
        1 => CellColor.FromPalette(c.V0),
        2 => CellColor.FromRgb(c.V0, c.V1, c.V2),
        _ => CellColor.Default,
    };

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

    /// <summary>
    /// The bytes this terminal sends for a key, given the modes the application has set on
    /// it (cursor-key mode, the Kitty keyboard flags it pushed, and so on).
    /// </summary>
    /// <param name="key">The physical key.</param>
    /// <param name="mods">Modifiers held.</param>
    /// <param name="text">The text the key produces under the layout, if any: "a", "A", "é".</param>
    /// <param name="unshifted">The key's character without modifiers, for the Kitty protocol; 0 if none.</param>
    public byte[] EncodeKey(GhosttyKey key, GhosttyMods mods = GhosttyMods.None, string? text = null, char unshifted = '\0')
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(GhosttyNative.ghostty_key_event_new(0, out var ev), "ghostty_key_event_new");
            GhosttyNative.Check(GhosttyNative.ghostty_key_encoder_new(0, out var encoder), "ghostty_key_encoder_new");
            using (ev)
            using (encoder)
            {
                GhosttyNative.Check(GhosttyNative.ghostty_key_event_set_action(ev, GhosttyKeyAction.Press), "ghostty_key_event_set_action");
                GhosttyNative.Check(GhosttyNative.ghostty_key_event_set_key(ev, key), "ghostty_key_event_set_key");
                GhosttyNative.Check(GhosttyNative.ghostty_key_event_set_mods(ev, mods), "ghostty_key_event_set_mods");
                if (unshifted != '\0')
                    GhosttyNative.Check(GhosttyNative.ghostty_key_event_set_unshifted_codepoint(ev, unshifted), "ghostty_key_event_set_unshifted_codepoint");

                // The event borrows the text, so it stays pinned until the encode is done.
                var utf8 = text is null ? [] : Encoding.UTF8.GetBytes(text);
                fixed (byte* p = utf8)
                {
                    if (text is not null)
                        GhosttyNative.Check(
                            GhosttyNative.ghostty_key_event_set_utf8(ev, new GhosttyString { Ptr = p, Len = (nuint)utf8.Length }),
                            "ghostty_key_event_set_utf8");
                    GhosttyNative.Check(GhosttyNative.ghostty_key_encoder_set_from_terminal(encoder, _terminal), "ghostty_key_encoder_set_from_terminal");

                    Span<byte> buffer = stackalloc byte[128];
                    fixed (byte* b = buffer)
                    {
                        GhosttyNative.Check(
                            GhosttyNative.ghostty_key_encoder_encode(encoder, ev, b, (nuint)buffer.Length, out var written),
                            "ghostty_key_encoder_encode");
                        return buffer[..(int)written].ToArray();
                    }
                }
            }
        }
    }

    /// <summary>
    /// The bytes this terminal sends for a mouse event at a cell, given the tracking mode
    /// and format the application has set on it. Empty when its modes report nothing.
    /// </summary>
    /// <param name="action">Press, release or motion.</param>
    /// <param name="button">The button, or null for motion with none held.</param>
    /// <param name="column">Zero-based cell column.</param>
    /// <param name="row">Zero-based cell row.</param>
    /// <param name="mods">Modifiers held.</param>
    /// <param name="anyButtonPressed">Whether a button is held, which decides button-motion reporting.</param>
    public byte[] EncodeMouse(
        GhosttyMouseAction action, GhosttyMouseButton? button, int column, int row,
        GhosttyMods mods = GhosttyMods.None, bool anyButtonPressed = false)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(GhosttyNative.ghostty_mouse_event_new(0, out var ev), "ghostty_mouse_event_new");
            GhosttyNative.Check(GhosttyNative.ghostty_mouse_encoder_new(0, out var encoder), "ghostty_mouse_encoder_new");
            using (ev)
            using (encoder)
            {
                GhosttyNative.Check(GhosttyNative.ghostty_mouse_event_set_action(ev, action), "ghostty_mouse_event_set_action");
                GhosttyNative.Check(
                    button is { } b ? GhosttyNative.ghostty_mouse_event_set_button(ev, b) : GhosttyNative.ghostty_mouse_event_clear_button(ev),
                    "ghostty_mouse_event_set_button");
                GhosttyNative.Check(GhosttyNative.ghostty_mouse_event_set_mods(ev, mods), "ghostty_mouse_event_set_mods");
                // The middle of the cell, so no rounding puts it in a neighbour.
                GhosttyNative.Check(
                    GhosttyNative.ghostty_mouse_event_set_position(ev, new GhosttyMousePosition
                    {
                        X = column * CellWidthPx + CellWidthPx / 2f,
                        Y = row * CellHeightPx + CellHeightPx / 2f,
                    }),
                    "ghostty_mouse_event_set_position");

                GhosttyNative.Check(GhosttyNative.ghostty_mouse_encoder_set_from_terminal(encoder, _terminal), "ghostty_mouse_encoder_set_from_terminal");
                var size = new GhosttyMouseEncoderSize
                {
                    Size = (nuint)sizeof(GhosttyMouseEncoderSize),
                    ScreenWidth = (uint)(Get<ushort>(GhosttyTerminalData.Cols) * CellWidthPx),
                    ScreenHeight = (uint)(Get<ushort>(GhosttyTerminalData.Rows) * CellHeightPx),
                    CellWidth = CellWidthPx,
                    CellHeight = CellHeightPx,
                };
                GhosttyNative.Check(GhosttyNative.ghostty_mouse_encoder_set(encoder, GhosttyMouseEncoderOption.Size, &size), "ghostty_mouse_encoder_set(SIZE)");
                byte pressed = anyButtonPressed ? (byte)1 : (byte)0;
                GhosttyNative.Check(GhosttyNative.ghostty_mouse_encoder_set(encoder, GhosttyMouseEncoderOption.AnyButtonPressed, &pressed), "ghostty_mouse_encoder_set(ANY_BUTTON_PRESSED)");

                Span<byte> buffer = stackalloc byte[128];
                fixed (byte* p = buffer)
                {
                    GhosttyNative.Check(
                        GhosttyNative.ghostty_mouse_encoder_encode(encoder, ev, p, (nuint)buffer.Length, out var written),
                        "ghostty_mouse_encoder_encode");
                    return buffer[..(int)written].ToArray();
                }
            }
        }
    }

    /// <summary>
    /// Every Kitty graphics placement in the active screen's image storage, visible or not,
    /// in storage order. Read from the storage rather than the render state on purpose: a
    /// placement stacked exactly under another draws nothing new, but it is still a
    /// placement the terminal composites, so it has to be counted.
    /// </summary>
    public IReadOnlyList<KittyPlacement> KittyPlacements()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            var graphics = KittyGraphics();
            GhosttyNative.Check(
                GhosttyNative.ghostty_kitty_graphics_placement_iterator_new(0, out var iterator),
                "ghostty_kitty_graphics_placement_iterator_new");
            using (iterator)
            {
                var handle = iterator.DangerousGetHandle();
                GhosttyNative.Check(
                    GhosttyNative.ghostty_kitty_graphics_get(graphics, GhosttyKittyGraphicsData.PlacementIterator, &handle),
                    "ghostty_kitty_graphics_get(PLACEMENT_ITERATOR)");

                var placements = new List<KittyPlacement>();
                while (GhosttyNative.ghostty_kitty_graphics_placement_next(iterator))
                {
                    uint imageId = 0, placementId = 0, cols = 0, rows = 0;
                    byte isVirtual = 0;
                    GhosttyNative.Check(GhosttyNative.ghostty_kitty_graphics_placement_get(iterator, GhosttyKittyPlacementData.ImageId, &imageId), "placement_get(IMAGE_ID)");
                    GhosttyNative.Check(GhosttyNative.ghostty_kitty_graphics_placement_get(iterator, GhosttyKittyPlacementData.PlacementId, &placementId), "placement_get(PLACEMENT_ID)");
                    GhosttyNative.Check(GhosttyNative.ghostty_kitty_graphics_placement_get(iterator, GhosttyKittyPlacementData.IsVirtual, &isVirtual), "placement_get(IS_VIRTUAL)");

                    var image = GhosttyNative.ghostty_kitty_graphics_image(graphics, imageId);
                    int col = 0, row = 0;
                    bool onScreen = image != 0
                        && GhosttyNative.ghostty_kitty_graphics_placement_viewport_pos(iterator, image, _terminal, &col, &row) == GhosttyResult.Success;
                    if (image != 0)
                        GhosttyNative.Check(
                            GhosttyNative.ghostty_kitty_graphics_placement_grid_size(iterator, image, _terminal, &cols, &rows),
                            "ghostty_kitty_graphics_placement_grid_size");

                    placements.Add(new KittyPlacement(
                        imageId, placementId, isVirtual != 0,
                        onScreen ? (Row: row, Column: col) : null,
                        (int)cols, (int)rows));
                }
                return placements;
            }
        }
    }

    /// <summary>Whether the active screen's Kitty image storage holds <paramref name="imageId"/>, placed or not.</summary>
    public bool HasKittyImage(uint imageId)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            return GhosttyNative.ghostty_kitty_graphics_image(KittyGraphics(), imageId) != 0;
        }
    }

    /// <summary>
    /// Sets the Kitty image storage quota in bytes (default 10 MB). Past it ghostty evicts
    /// images, those without placements first; zero turns the graphics protocol off.
    /// </summary>
    public void SetKittyStorageLimit(ulong bytes)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            GhosttyNative.Check(
                GhosttyNative.ghostty_terminal_set(_terminal, GhosttyTerminalOption.KittyImageStorageLimit, &bytes),
                "ghostty_terminal_set(KITTY_IMAGE_STORAGE_LIMIT)");
        }
    }

    // Caller holds _gate. Borrowed: valid until the next vt_write.
    private nint KittyGraphics()
    {
        nint graphics = 0;
        GhosttyNative.Check(
            GhosttyNative.ghostty_terminal_get(_terminal, GhosttyTerminalData.KittyGraphics, &graphics),
            "ghostty_terminal_get(KITTY_GRAPHICS)");
        return graphics;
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

/// <summary>
/// One Kitty graphics placement in ghostty's image storage. <see cref="Position"/> is the
/// top-left cell relative to the viewport, null when no part of it is on screen or it is
/// virtual; <see cref="Columns"/> × <see cref="Rows"/> is the grid area it covers.
/// </summary>
internal sealed record KittyPlacement(
    uint ImageId, uint PlacementId, bool IsVirtual, (int Row, int Column)? Position, int Columns, int Rows);
