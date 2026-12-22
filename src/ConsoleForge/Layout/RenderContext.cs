using System.Text;
using ConsoleForge.Styling;

namespace ConsoleForge.Layout;

/// <summary>
/// Concrete implementation of <see cref="IRenderContext"/> backed by a
/// cell buffer where each cell stores a pre-rendered ANSI string for one character.
/// <para>
/// Supports double-buffering: <see cref="ToAnsiFrame"/> diffs the current cell buffer
/// against the previous frame and emits only changed cells, then swaps the buffers.
/// On the first frame (no previous buffer) all cells are emitted.
/// </para>
/// <para>
/// Call <see cref="Reset"/> before each frame to clear the current buffer and update
/// the region. The previous buffer is untouched until <see cref="ToAnsiFrame"/> swaps.
/// </para>
/// </summary>
public sealed class RenderContext : IRenderContext
{
    // Sentinel stored in the cell immediately to the right of any wide (2-column) glyph.
    // Using a dedicated reference-identical object lets ToAnsiFrame detect wide-char
    // right-halves with ReferenceEquals — no string comparison, no ambiguity with a
    // styled space that happens to contain a literal " ".
    internal static readonly string WideCharSpacer = new(' ', 1);

    // Sentinel written into every cell covered by a WriteRawEscape region.
    // ToAnsiFrame skips these cells entirely — the pixel-graphics protocol paints
    // over them visually; emitting a styled space would corrupt the image.
    // Using a distinct reference-identical object ensures ReferenceEquals detection
    // with zero string comparison cost.
    internal static readonly string RawRegionSpacer = new(' ', 1);

    // Double buffer: _cells = current frame being written; _prev = last emitted frame.
    private string[] _cells;
    private string[]? _prev; // null = no previous frame (first render)
    private int _prevWidth;
    private int _prevHeight;

    // Raw escape region side-channel: payloads registered via WriteRawEscape this frame
    // and the previous frame. Used by ToAnsiFrame for emit, hash-skip, and cleanup.
    private readonly record struct RawEntry(Region Region, IRawEscapePayload Payload, int Hash);
    private List<RawEntry>? _rawRegions;     // current frame
    private List<RawEntry>? _prevRawRegions; // previous frame (cleanup + hash-skip)

    // Payloads the terminal holds that are not on screen: transmitted by Preload and not
    // yet placed, or placed earlier and since gone (when the protocol keeps the content
    // after its placement is deleted). Their next appearance costs Place, not Encode, and
    // takes them out of the set; from then on the frame-to-frame tracking above covers
    // them. Capped at HeldLimitBytes, oldest freed first. Freed on resize, with everything
    // else the terminal is assumed to hold: the cost of being wrong is one re-upload.
    private HeldPayloads? _held;

    // Sequences freeing held content, written at the start of the next frame's raw
    // payloads, ahead of any upload that reuses an id they free.
    private StringBuilder? _pendingRelease;
    private StringBuilder? _frameBuilder;

    /// <summary>
    /// The most image data, in bytes, kept in the terminal for payloads that are off screen.
    /// Instance state so tests can lower it; the framework never changes it.
    /// </summary>
    internal long HeldLimitBytes { get; set; } = HeldPayloads.DefaultLimitBytes;

    // Hashes of payloads the terminal reported it no longer holds — evicted past its
    // storage quota. The next frame encodes them in full, wherever the tracking above
    // says they were already uploaded. Cleared by that frame.
    private HashSet<int>? _forgotten;

    // Write stamps: _stamps[i] is the sequence number of the write that last touched
    // cell i this frame (0 = untouched). Every Write, raw-escape fill and cursor
    // placement takes the next number. A widget's cached cells are the ones stamped
    // inside the span of its own render, so the cache can tell what the widget drew
    // from what was drawn under it before, or over it afterwards — an overlay that
    // was open last frame, or a neighbour that overflowed. Reset rewinds _seq.
    private int[]? _stamps; // allocated by the first cache lookup; null while nothing asks
    private int[]? _prevStamps;
    private int _seq;
    private int _cursorStamp;

    // Whether any wide glyph is in the buffer this frame (and was, last frame). Until
    // one is, no write can land on half of one, so Displace has nothing to do — which
    // keeps it off the per-cell cost of the common all-narrow screen.
    private bool _anyWide, _prevAnyWide;

    // One widget the cache may serve next frame: where it rendered, the stamps its own
    // render took, the raw payloads it registered and the cursor it placed. The last
    // two are side channels outside the cell buffer, replayed on a hit — copying the
    // cells alone would drop the cursor and let the frame delete the widget's images.
    private struct CacheEntry
    {
        public IWidget Widget;
        public Region Region;
        public Region Visible;         // the part of Region its render could write to
        public int SeqStart, SeqEnd;   // SeqStart < 0: render span unknown, never served
        public int RawStart, RawEnd;   // range in that frame's _rawRegions
        public CursorDescriptor? Cursor;
    }

    // Renders in progress: pushed by a cache miss, popped by the RegisterWidget that
    // follows it, so a registration knows where its widget's render began.
    private struct PendingRender
    {
        public IWidget Widget;
        // SeqStart is negative (its complement) once a Dim ran inside this render: its
        // cells then depend on what was beneath, which the cache does not see change, so
        // it is registered as never served. Folded into the field rather than a flag of
        // its own, which would pad every entry of the array a frame allocates.
        public int SeqStart, RawStart;
    }

    // Widget render cache: flat arrays for widget→entry map from previous frame.
    // Used by Container.Render to skip re-rendering unchanged model-stored widgets.
    // Flat arrays are cheaper than Dictionary for typical widget counts (<100).
    // Two buffers that ping-pong in Reset. The previous frame's map must stay
    // readable for the whole frame, so RegisterWidget may never consume it.
    private CacheEntry[]? _prevEntries;
    private int           _prevWidgetCount;
    // Lazy-allocated on first RegisterWidget call — leaf widgets (TextBlock,
    // TextInput, ProgressBar, etc.) never call Register so they pay nothing.
    private CacheEntry[]? _curEntries;
    private int           _curWidgetCount;
    // Lazy like _curEntries: only a cache miss pushes here, so a context that renders
    // nothing but leaves never allocates it.
    private PendingRender[]? _pending;
    private int              _pendingCount;

    /// <inheritdoc/>
    public Region         Region       { get; private set; }
    /// <summary>Active theme for style inheritance. Updated by <see cref="Reset"/>.</summary>
    public Theme          Theme        { get; private set; }
    /// <inheritdoc/>
    public ColorProfile   ColorProfile { get; private set; }

    /// <summary>
    /// Whether the terminal's background is dark; null when unknown. Resolves
    /// <see cref="AdaptiveColor"/> as each cell is written: unknown draws as dark.
    /// </summary>
    public bool?          HasDarkBackground { get; private set; }
    /// <inheritdoc/>
    public ResolvedLayout Layout       { get; private set; }

    /// <inheritdoc/>
    public CursorDescriptor? Cursor    { get; private set; }

    /// <summary>
    /// Initialises a fresh render context for a single full-redraw frame.
    /// </summary>
    /// <param name="region">The terminal region this context covers.</param>
    /// <param name="theme">Active visual theme.</param>
    /// <param name="colorProfile">ANSI color output profile.</param>
    /// <param name="layout">Pre-resolved widget-to-region layout map.</param>
    /// <param name="hasDarkBackground">
    /// Whether the terminal's background is dark, for <see cref="AdaptiveColor"/>; null when unknown.
    /// </param>
    public RenderContext(Region region, Theme theme, ColorProfile colorProfile, ResolvedLayout layout, bool? hasDarkBackground = null)
    {
        HasDarkBackground = hasDarkBackground;
        Region       = region;
        Theme        = theme;
        ColorProfile = colorProfile;
        Layout       = layout;
        _cells = new string[region.Width * region.Height];
    }

    /// <summary>
    /// Prepare this context for a new frame. Clears the current cell buffer
    /// (so stale content from last frame is not present) and updates Region/Layout/Theme.
    /// The previous frame buffer is preserved for diffing in <see cref="ToAnsiFrame"/>.
    /// If terminal dimensions changed, the previous buffer is discarded (forces full redraw).
    /// </summary>
    public void Reset(Region region, Theme theme, ColorProfile colorProfile, ResolvedLayout layout, bool? hasDarkBackground = null)
    {
        bool sizeChanged  = region.Width != Region.Width || region.Height != Region.Height;
        bool themeChanged = !ReferenceEquals(theme, Theme) && !theme.Equals(Theme);
        bool styleChanged = themeChanged || colorProfile != ColorProfile || hasDarkBackground != HasDarkBackground;
        HasDarkBackground = hasDarkBackground;

        Region       = region;
        Theme        = theme;
        ColorProfile = colorProfile;
        Layout       = layout;
        Cursor       = null;

        // Swap raw region lists before clearing cell buffer.
        _prevRawRegions = _rawRegions;
        _rawRegions     = null;

        if (sizeChanged)
        {
            _cells  = new string[region.Width * region.Height];
            _stamps = null;
            _prev   = null;
            _prevStamps = null;
            // Force raw regions to re-emit after resize — placed images are
            // cleared by the terminal when the viewport changes.
            _prevRawRegions = null;
            _held?.ReleaseAll(_pendingRelease ??= new StringBuilder());
        }
        else
        {
            Array.Clear(_cells, 0, _cells.Length);
            if (_stamps is not null) Array.Clear(_stamps, 0, _stamps.Length);
        }
        _seq          = 0;
        _cursorStamp  = 0;
        _prevAnyWide  = _anyWide && _prev is not null;
        _anyWide      = false;
        _pendingCount = 0;

        // Swap widget maps: this frame writes into the array the previous frame read
        // from, and vice versa. Both stay allocated, so steady-state frames allocate
        // nothing here and _prevEntries survives the whole frame — RegisterWidget used
        // to steal it, which switched the cache off for every widget after the first.
        (_prevEntries, _curEntries) = (_curEntries, _prevEntries);
        _prevWidgetCount = _curWidgetCount;
        _curWidgetCount  = 0;

        // Invalidate the caches AFTER the swap so TryReuseWidget cannot serve stale
        // cells from the old theme or a differently-sized buffer. Zeroing the count
        // rather than dropping the array keeps the buffer available for recycling.
        //
        // On a style change the previous cell buffer goes too, forcing a full redraw.
        // Both the widget cells and the themed default cell behind them are re-rendered
        // under the new theme, and cells no widget writes to differ only in that
        // default — without this the diff would match them against the new default and
        // skip repainting, leaving the old background on screen.
        if (styleChanged) _prev = null;
        if (styleChanged || sizeChanged) _prevWidgetCount = 0;
    }

    /// <summary>
    /// Write a styled string at absolute terminal position (col, row).
    /// Clips text that extends beyond or starts before the Region bounds.
    /// Each grapheme cluster is stored as one pre-rendered styled cell, followed by a
    /// spacer cell when it is 2 columns wide; widths follow <see cref="TextUtils.VisualWidth(string)"/>.
    /// ASCII fast path skips grapheme cluster logic entirely.
    /// </summary>
    public void Write(int col, int row, string text, Style style)
        => WriteClipped(col, row, text, style, Region.Col, Region.Col + Region.Width);

    /// <summary>The pre-rendered cell at (<paramref name="col"/>, <paramref name="row"/>) of the current buffer, for tests.</summary>
    internal string? CellAt(int col, int row) => _cells[row * Region.Width + col];

    // Dimmed spellings of the cells seen so far, so a frame that dims a screenful builds each
    // distinct cell once. Bounded: cells come from the style tables, which are bounded
    // themselves, but a runaway workload of unique cells must not grow it without limit.
    private Dictionary<string, string>? _dimmed;
    private const int MaxDimmedEntries = 4096;

    /// <summary>
    /// Makes the cells of <paramref name="area"/> already in the buffer faint, leaving what
    /// they show and every other attribute alone. Limited to this context's region and to
    /// <paramref name="clip"/>; blank cells and the halves of wide glyphs are skipped, since
    /// faint changes nothing of them. This is how <see cref="Widgets.Modal.Backdrop"/> dims the
    /// screen behind a dialog without a public way to read cells back.
    /// </summary>
    internal void Dim(Region area, Region clip)
    {
        var r = area.Intersect(Region).Intersect(clip);
        if (r.Width <= 0 || r.Height <= 0) return;

        // One stamp for the whole pass, as for a write: the cache must see these cells as
        // drawn over, so a widget beneath is not served from a buffer that lost the dim.
        int stamp = ++_seq;

        // What is drawn here now depends on what was beneath, so a widget that is part way
        // through rendering cannot be replayed from its cells: they would keep the dim of
        // content that has since changed. Everything open around this call is marked.
        MarkOpenRendersUnservable();

        for (int row = r.Row; row < r.Row + r.Height; row++)
        {
            int rowStart = (row - Region.Row) * Region.Width - Region.Col;
            for (int col = r.Col; col < r.Col + r.Width; col++)
            {
                int idx = rowStart + col;
                var cell = _cells[idx];
                if (cell is null || ReferenceEquals(cell, WideCharSpacer)
                    || ReferenceEquals(cell, RawRegionSpacer)) continue;
                var dimmed = DimCell(cell);
                if (ReferenceEquals(dimmed, cell)) continue;
                _cells[idx] = dimmed;
                if (_stamps is not null) _stamps[idx] = stamp;
            }
        }
    }

    /// <summary>
    /// Registers every render now open as never to be served from the cache: what it draws
    /// depends on something the cache cannot see change — the cells beneath it, or where
    /// some other widget is.
    /// </summary>
    internal void MarkOpenRendersUnservable()
    {
        for (int i = 0; i < _pendingCount; i++)
            if (_pending![i].SeqStart >= 0) _pending[i].SeqStart = ~_pending[i].SeqStart;
    }

    private string DimCell(string cell)
    {
        if (cell == " ") return cell;
        _dimmed ??= new Dictionary<string, string>();
        if (_dimmed.TryGetValue(cell, out var known)) return known;
        var result = WithFaint(cell);
        if (_dimmed.Count >= MaxDimmedEntries) _dimmed.Clear();
        _dimmed[cell] = result;
        return result;
    }

    // A cell is "ESC [ codes m glyph ESC [ 0 m" when styled, that inside an OSC 8 link when
    // linked, and the bare glyph otherwise. Faint goes in as the first code.
    private static string WithFaint(string cell)
    {
        if (cell.Length > Hyperlink.OpenPrefix.Length + Hyperlink.Close.Length
            && cell[1] == ']'
            && cell.StartsWith(Hyperlink.OpenPrefix, StringComparison.Ordinal)
            && cell.EndsWith(Hyperlink.Close, StringComparison.Ordinal))
        {
            int st = cell.IndexOf(Hyperlink.Terminator, StringComparison.Ordinal);
            if (st >= Hyperlink.OpenPrefix.Length)
            {
                int innerStart = st + Hyperlink.Terminator.Length;
                int innerEnd = cell.Length - Hyperlink.Close.Length;
                return string.Concat(cell.AsSpan(0, innerStart),
                    WithFaint(cell.Substring(innerStart, innerEnd - innerStart)),
                    Hyperlink.Close);
            }
        }

        if (cell.Length > 4 + SgrReset.Length && cell[0] == '\x1b' && cell[1] == '['
            && cell.EndsWith(SgrReset, StringComparison.Ordinal))
            return string.Concat("\x1b[2;", cell.AsSpan(2));

        return string.Concat("\x1b[2m", cell, SgrReset);
    }

    /// <summary>
    /// <see cref="Write"/>, clipped to columns <c>[clipLeft, clipRight)</c> as well as to
    /// <see cref="Region"/>. <see cref="SubRenderContext"/> writes through this, so text
    /// longer than a widget's region stops at its edge instead of drawing over the
    /// neighbouring widget.
    /// </summary>
    internal void WriteClipped(int col, int row, string text, Style style, int clipLeft, int clipRight)
    {
        if (row < Region.Row || row >= Region.Row + Region.Height) return;
        if (text.Length == 0) return;

        // The style tables and caches are keyed by concrete colours, so an adaptive one is
        // settled here, once per write, and costs a plain style nothing but the test.
        if (style.HasAdaptiveColors) style = style.Resolve(HasDarkBackground);

        // Clip window in cell columns within this context's row.
        int minC = Math.Max(0, clipLeft - Region.Col);
        int maxC = Math.Min(Region.Width, clipRight - Region.Col);
        if (minC >= maxC) return;

        int cellRow    = row - Region.Row;
        int rowStart   = cellRow * Region.Width;
        int baseCol    = col - Region.Col;
        if (baseCol >= maxC) return;
        int cellOffset = 0; // column offset within the string
        int stamp      = ++_seq;

        // ASCII fast path: no surrogate pairs, no wide chars — tight inner loop
        if (IsAscii(text))
        {
            // One style lookup for the whole string. A single char keeps the per-char
            // cache: a gradient writes one char per style, and each style would otherwise
            // build a table it uses once.
            var table = text.Length > 1 && !style.HasLink ? style.AsciiCells(ColorProfile) : null;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                // C0 controls and DEL draw nothing (VisualWidth counts them as zero),
                // and passed through they would move the terminal's cursor — a CR
                // returns to column 0, a tab jumps ahead, an ESC starts a sequence the
                // text never meant to send. A tab is shown as one blank.
                if (ch < 0x20 || ch == 0x7F)
                {
                    if (ch != '\t') continue;
                    ch = ' ';
                }

                int cellCol = baseCol + cellOffset++;
                if (cellCol < minC) continue;
                if (cellCol >= maxC) break;

                int idx = rowStart + cellCol;
                if (_anyWide) Displace(idx, rowStart);
                _cells[idx] = table is null
                    ? style.RenderChar(ch, ColorProfile)
                    : table[ch] ?? (table[ch] = style.RenderChar(ch, ColorProfile));
                if (_stamps is not null) _stamps[idx] = stamp;
            }
            return;
        }

        // General path: one grapheme cluster per cell, measured by the rule TextUtils
        // measures with, so the buffer agrees with layout and with a terminal that
        // clusters (mode 2027). A ZWJ sequence, skin tone or flag is one 2-column cell —
        // giving each rune its own cell would put the rest of the line where the
        // terminal does not, and the frame diff would never notice the drift.
        //
        // Control characters are clusters of their own and zero width, so they are
        // dropped here as in the ASCII path; C1 controls (U+0080–U+009F) matter just as
        // much, since U+009B is a one-byte CSI to a terminal reading 8-bit controls. A
        // tab is a one-column cluster drawn as a blank. A mark with no base is a
        // zero-width cluster and draws nothing.
        var span = text.AsSpan();
        for (int pos = 0; pos < span.Length;)
        {
            int start  = pos;
            int length = TextUtils.NextCluster(span[pos..], out int width);
            pos += length;
            if (width == 0) continue;

            int cellCol = baseCol + cellOffset;
            cellOffset += width;

            if (cellCol + width <= minC) continue;
            if (cellCol >= maxC) break;

            if (width == 2 && (cellCol < minC || cellCol + 1 >= maxC))
            {
                // A wide cluster cut by either clip edge cannot be drawn whole: the
                // terminal cannot draw half a glyph, and drawing all of it would paint a
                // column outside the clip. At the right edge, a cluster that is wide only
                // because of what follows its base (VS16, a spacing mark) keeps the base in
                // one column; otherwise the visible half is a blank.
                int edgeCol = cellCol < minC ? minC : cellCol;
                int eIdx = rowStart + edgeCol;
                Displace(eIdx, rowStart);
                _cells[eIdx] = cellCol >= minC && TextUtils.TryGetNarrowBase(span.Slice(start, length), out int baseLength)
                    ? RenderCluster(text, start, baseLength, in style)
                    : style.RenderChar(' ', ColorProfile);
                if (_stamps is not null) _stamps[eIdx] = stamp;
                continue;
            }

            int idx = rowStart + cellCol;
            Displace(idx, rowStart);
            _cells[idx] = RenderCluster(text, start, length, in style);
            if (_stamps is not null) _stamps[idx] = stamp;

            if (width == 2)
            {
                Displace(idx + 1, rowStart);
                _anyWide = true;
                _cells[idx + 1]  = WideCharSpacer; // sentinel: right half of wide glyph
                if (_stamps is not null) _stamps[idx + 1] = stamp;
            }
        }
    }

    /// <summary>
    /// The styled cell for <paramref name="length"/> chars of <paramref name="text"/> at
    /// <paramref name="start"/>. A single char goes through the per-char cache; a tab,
    /// the only control that reaches here, is drawn as a blank. <see cref="Style"/> is a
    /// large struct, so it comes by reference: copying it per cell cost nearly a fifth of a
    /// border's render time.
    /// </summary>
    private string RenderCluster(string text, int start, int length, in Style style)
    {
        if (length == 1)
        {
            char ch = text[start];
            return style.RenderChar(ch == '\t' ? ' ' : ch, ColorProfile);
        }
        return style.RenderCell(text.Substring(start, length), ColorProfile);
    }

    private static bool AnyAbove(ReadOnlySpan<int> stamps, int limit)
    {
        foreach (int s in stamps) if (s > limit) return true;
        return false;
    }

    private static bool AnyAtOrBelow(ReadOnlySpan<int> stamps, int limit)
    {
        foreach (int s in stamps) if (s <= limit) return true;
        return false;
    }

    /// <summary>
    /// Prepare cell <paramref name="idx"/> to be overwritten without leaving half a wide
    /// glyph behind. A terminal erases the whole glyph when either half is overwritten;
    /// the buffer must agree, or the other half keeps a glyph (or spacer) the screen no
    /// longer shows, and every later cell on the row is emitted one column off.
    /// </summary>
    /// <remarks>
    /// The half blanked here keeps its stamp. Whoever is overwriting <paramref name="idx"/>
    /// did not draw it: stamped as theirs, the cache would replay the blank next frame over
    /// whatever is beneath by then. The widget that did draw the glyph still counts as drawn
    /// over, by the cell at <paramref name="idx"/>.
    /// </remarks>
    private void Displace(int idx, int rowStart)
    {
        if (!_anyWide) return;
        int rowEnd = rowStart + Region.Width;
        if (ReferenceEquals(_cells[idx], WideCharSpacer))
        {
            // Overwriting a right half: the glyph to its left is erased.
            if (idx - 1 >= rowStart && !ReferenceEquals(_cells[idx - 1], WideCharSpacer))
            {
                _cells[idx - 1] = null!;
            }
        }
        else if (idx + 1 < rowEnd && ReferenceEquals(_cells[idx + 1], WideCharSpacer))
        {
            // Overwriting a wide glyph's left half: its right half goes blank.
            _cells[idx + 1] = null!;
        }
    }

    /// <summary>
    /// Returns true if every character in the string is ASCII (&lt; 128).
    /// These strings have no surrogate pairs and no wide Unicode characters.
    /// </summary>
    private static bool IsAscii(string text)
    {
        foreach (char c in text)
            if (c >= 128) return false;
        return true;
    }

    /// <summary>
    /// Create a sub-context restricted to a sub-region of this context.
    /// Writes to the sub-context are forwarded to this context with adjusted coordinates.
    /// </summary>
    public SubRenderContext CreateSub(Region subRegion) => new(this, subRegion);

    // ── Widget render cache ────────────────────────────────────────────────────

    /// <summary>
    /// Record that <paramref name="widget"/> was rendered at <paramref name="region"/> this frame.
    /// Called by <see cref="Widgets.Container"/> after rendering each child.
    /// </summary>
    /// <remarks>
    /// Only a widget whose render began with a <see cref="TryReuseWidget(IWidget, Region)"/>
    /// miss can be served next frame: the miss marks where its render started, and without
    /// that the cache cannot tell the widget's own cells from what was beneath it.
    /// </remarks>
    public void RegisterWidget(IWidget widget, Region region) =>
        RegisterWidget(widget, region, clip: Region);

    /// <inheritdoc cref="RegisterWidget(IWidget, Region)"/>
    /// <param name="widget">The widget that rendered.</param>
    /// <param name="region">Where it rendered.</param>
    /// <param name="clip">What its writes were clipped to, besides its region.</param>
    internal void RegisterWidget(IWidget widget, Region region, Region clip)
    {
        // Find the miss that opened this render. Normally it is on top; a render that
        // missed without registering (a custom container) is discarded on the way down.
        int seqStart = -1, rawStart = 0;
        bool readsBeneath = false;
        if (_pending is not null)
        {
            for (int i = _pendingCount - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_pending[i].Widget, widget)) continue;
                seqStart = _pending[i].SeqStart;
                if (seqStart < 0) { readsBeneath = true; seqStart = ~seqStart; }
                rawStart = _pending[i].RawStart;
                _pending[i] = default;
                _pendingCount = i;
                break;
            }
        }

        int seqEnd = _seq;
        AddEntry(new CacheEntry
        {
            Widget   = widget,
            Region   = region,
            Visible  = region.Intersect(clip).Intersect(Region),
            SeqStart = readsBeneath ? -1 : seqStart,
            SeqEnd   = seqEnd,
            RawStart = rawStart,
            RawEnd   = _rawRegions?.Count ?? 0,
            Cursor   = seqStart >= 0 && !readsBeneath && _cursorStamp > seqStart && _cursorStamp <= seqEnd ? Cursor : null,
        });
    }

    private void AddEntry(in CacheEntry entry)
    {
        // Lazy-allocate on first use. Never take _prevEntries: TryReuseWidget reads it
        // for the rest of the frame, and every widget registered after this one would
        // miss. Reset recycles the buffers instead, so this allocates once, not
        // per frame.
        if (_curEntries is null)
            _curEntries = new CacheEntry[32];
        else if (_curWidgetCount >= _curEntries.Length)
            Array.Resize(ref _curEntries, _curEntries.Length * 2);

        _curEntries[_curWidgetCount++] = entry;
    }

    /// <summary>
    /// If <paramref name="widget"/> (same object reference) was rendered at exactly
    /// <paramref name="region"/> last frame AND the previous cell buffer exists,
    /// copy those cells into the current buffer and return <see langword="true"/>
    /// (caller should skip rendering). Otherwise return <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Only the cells the widget drew itself are copied, and only when nothing drew over
    /// them later that frame — an overlay that has since closed, or a neighbour that
    /// overflowed, would otherwise be copied back with them and stay on screen. The
    /// cursor the widget placed and the raw payloads it registered are replayed too.
    /// </remarks>
    public bool TryReuseWidget(IWidget widget, Region region) =>
        TryReuseWidget(widget, region, clip: Region);

    /// <inheritdoc cref="TryReuseWidget(IWidget, Region)"/>
    /// <param name="widget">The widget about to render.</param>
    /// <param name="region">Where it would render.</param>
    /// <param name="clip">
    /// What its writes would be clipped to, besides its region. The part in view has to be
    /// the same as last frame too: a widget in a scrolling container keeps its region when
    /// the container is resized, but last frame's cells are then too few, or reach past the
    /// container's new edge.
    /// </param>
    internal bool TryReuseWidget(IWidget widget, Region region, Region clip)
    {
        var visible = region.Intersect(clip).Intersect(Region);

        // Stamps start with the first lookup. Writes before it are unstamped, which reads
        // as "drawn beneath": correct, since no cached widget's render can enclose them.
        _stamps ??= new int[_cells.Length];

        if (_prev is not null && _prevStamps is not null && _prevEntries is not null)
        {
            // Linear scan — typical widget count < 100, faster than Dictionary for small N.
            for (int i = 0; i < _prevWidgetCount; i++)
            {
                ref readonly var e = ref _prevEntries[i];
                if (!ReferenceEquals(e.Widget, widget) || e.Region != region || e.Visible != visible) continue;
                if (e.SeqStart < 0 || !ReplayCells(e)) break;

                for (int k = e.RawStart; k < e.RawEnd; k++)
                    (_rawRegions ??= new()).Add(_prevRawRegions![k]);
                if (e.Cursor is { } cursor) SetCursorDescriptor(cursor);

                AddEntry(new CacheEntry
                {
                    Widget   = widget,
                    Region   = region,
                    Visible  = visible,
                    SeqStart = _replayStamp - 1,
                    SeqEnd   = _seq,
                    RawStart = (_rawRegions?.Count ?? 0) - (e.RawEnd - e.RawStart),
                    RawEnd   = _rawRegions?.Count ?? 0,
                    Cursor   = e.Cursor,
                });
                return true;
            }
        }

        // Miss: the caller renders the widget now. Note where that render begins.
        _pending ??= new PendingRender[8];
        if (_pendingCount == _pending.Length)
            Array.Resize(ref _pending, _pending.Length * 2);
        _pending[_pendingCount++] = new PendingRender
        {
            Widget   = widget,
            SeqStart = _seq,
            RawStart = _rawRegions?.Count ?? 0,
        };
        return false;
    }

    private int _replayStamp;

    /// <summary>
    /// Copy <paramref name="e"/>'s own cells from the previous frame, unless something
    /// drew over the part in view after it. Returns false, copying nothing, in that case.
    /// </summary>
    private bool ReplayCells(in CacheEntry e)
    {
        int w      = Region.Width;
        int rStart = e.Visible.Row - Region.Row;
        int rEnd   = rStart + e.Visible.Height;
        int cStart = e.Visible.Col - Region.Col;
        int cEnd   = cStart + e.Visible.Width;
        if (rStart >= rEnd || cStart >= cEnd) return true;
        int len = cEnd - cStart;
        var prevStamps = _prevStamps!;

        // Plain loops: the generic span searches box their arguments until tiered up.
        for (int r = rStart; r < rEnd; r++)
            if (AnyAbove(prevStamps.AsSpan(r * w + cStart, len), e.SeqEnd))
                return false;

        // One stamp for the whole replay; the new entry spans exactly it.
        int stamp = _replayStamp = ++_seq;
        var stamps = _stamps!;
        for (int r = rStart; r < rEnd; r++)
        {
            int rowIdx = r * w + cStart;
            var rowStamps = prevStamps.AsSpan(rowIdx, len);

            // The usual case: the widget drew every cell of the row. Copy it whole.
            if (!AnyAtOrBelow(rowStamps, e.SeqStart))
            {
                // As Write does, for glyphs beneath that straddle either edge of the copy.
                if (_anyWide)
                {
                    Displace(rowIdx, r * w);
                    Displace(rowIdx + len - 1, r * w);
                }
                _prev.AsSpan(rowIdx, len).CopyTo(_cells.AsSpan(rowIdx, len));
                stamps.AsSpan(rowIdx, len).Fill(stamp);
                continue;
            }

            for (int c = 0; c < len; c++)
            {
                if (rowStamps[c] <= e.SeqStart) continue; // drawn beneath the widget, not by it
                if (_anyWide) Displace(rowIdx + c, r * w);
                _cells[rowIdx + c]  = _prev![rowIdx + c];
                stamps[rowIdx + c] = stamp;
            }
        }
        if (_prevAnyWide) _anyWide = true; // the copied cells may hold wide glyphs
        return true;
    }

    /// <summary>
    /// Produce a minimal ANSI frame string by diffing current cell buffer against
    /// the previous frame. Only emits cells that changed. On first frame (no previous
    /// buffer) emits all cells.
    /// Pre-sizes StringBuilder to avoid repeated reallocations.
    /// After emitting, swaps current ↔ previous buffers.
    /// </summary>
    public string ToAnsiFrame()
    {
        int unused = 0;
        return EmitFrame(relative: false, ref unused);
    }

    /// <summary>
    /// <see cref="ToAnsiFrame()"/> for an inline viewport, which does not know the screen
    /// row it starts on: rows are reached by moving up or down from
    /// <paramref name="cursorRow"/>, the viewport row the cursor is on, which is updated to
    /// where the frame leaves it. Columns stay absolute. Raw escape regions are not
    /// emitted: their payloads place themselves by absolute position.
    /// </summary>
    internal string ToRelativeAnsiFrame(ref int cursorRow) => EmitFrame(relative: true, ref cursorRow);

    private string EmitFrame(bool relative, ref int cursorRow)
    {
        bool fullRedraw = _prev is null
            || _prevWidth  != Region.Width
            || _prevHeight != Region.Height;

        // Pre-compute the themed default cell: a space rendered with the theme's base style.
        // Any cell not written to by a widget will show this instead of a raw unstyled space,
        // giving the entire terminal a uniform background colour.
        var defaultCell = Theme.BaseStyle.Resolve(HasDarkBackground).RenderChar(' ', ColorProfile);

        int capacity = fullRedraw
            ? 6 + Region.Height * (10 + Region.Width * 6)
            : Region.Width * Region.Height;

        // Kept for the next frame: the builder is the largest allocation of a frame, and its
        // contents are copied out by ToString below, so nothing holds on to it.
        var sb = _frameBuilder ??= new StringBuilder(capacity);
        sb.Clear();
        sb.EnsureCapacity(capacity);

        int w = Region.Width;
        int h = Region.Height;

        int lastEmittedRow = -1;
        int lastEmittedCol = -1;

        // The opening SGR currently in force on the terminal; empty when none is. Cells are
        // stored as complete open + glyph + reset strings, and a row in one style would send
        // the same pair per cell, so the open goes out when it changes and the reset when a
        // different or no style follows.
        ReadOnlySpan<char> active = default;

        // The hyperlink target currently open on the terminal (OSC 8); empty when none is.
        // Unlike a style it never stays open across a cursor move or past the cells: a link
        // that did would make whatever is drawn next, wherever, part of it.
        ReadOnlySpan<char> activeLink = default;

        for (int r = 0; r < h; r++)
        {
            for (int c = 0; c < w; c++)
            {
                int idx = r * w + c;
                var cell = _cells[idx];

                // Wide-char spacer: the bare " " string written into _cells[idx+1] by the
                // Write() method to mark the right half of a 2-column glyph. The terminal
                // positions the glyph's second column automatically when it renders the
                // wide character at idx; we must NOT emit a cursor-move + space here
                // because after a wide char the hardware cursor is at c+2, not c+1.
                // Emitting without a move would land the space one column too far right
                // and leave the old content at c+1 as a ghost. Skip entirely.
                if (ReferenceEquals(cell, WideCharSpacer))
                    continue;

                // Raw region sentinel: the cell is visually covered by a pixel-graphics
                // image. Skip entirely — do not emit a space or try to diff it.
                if (ReferenceEquals(cell, RawRegionSpacer))
                    continue;

                string cellContent = cell is { Length: > 0 } ? cell : defaultCell;

                // Skip unchanged cells (diff against previous frame).
                if (!fullRedraw)
                {
                    var prevCell = _prev![idx];

                    // A sentinel means the terminal owns that cell — the right half of a
                    // wide glyph, or pixels painted by a raw escape. What it displays is
                    // not derivable from the buffer, so never assume a match: repaint.
                    bool prevIsUnknown = ReferenceEquals(prevCell, WideCharSpacer)
                                      || ReferenceEquals(prevCell, RawRegionSpacer);

                    if (!prevIsUnknown)
                    {
                        // A null entry means no widget wrote there, which renders as the
                        // themed default cell — exactly what an empty current cell renders
                        // as. Treating null as "unknown" instead would re-emit every
                        // untouched background cell on every frame.
                        string prevContent = prevCell is { Length: > 0 } ? prevCell : defaultCell;
                        if (cellContent == prevContent) continue;
                    }
                }

                // Only emit cursor move if position is not the next expected column
                bool needsMove = (r != lastEmittedRow) || (c != lastEmittedCol);
                if (needsMove && activeLink.Length > 0)
                {
                    sb.Append(Hyperlink.Close);
                    activeLink = default;
                }
                if (needsMove && relative)
                {
                    AppendRelativeMove(sb, ref cursorRow, Region.Row + r, Region.Col + c);
                }
                else if (needsMove)
                {
                    sb.Append("\x1b[");
                    sb.Append(Region.Row + r + 1);
                    sb.Append(';');
                    sb.Append(Region.Col + c + 1);
                    sb.Append('H');
                }

                // A style may stay open across the cursor move above: CUP and the relative
                // moves erase and scroll nothing, and no cell emits anything but glyphs.
                AppendCell(sb, cellContent, ref active, ref activeLink);
                lastEmittedRow = r;

                // After emitting a wide glyph the hardware cursor is 2 columns ahead.
                // Detect: the very next cell holds the WideCharSpacer sentinel.
                bool isWide = (c + 1 < w) && ReferenceEquals(_cells[idx + 1], WideCharSpacer);
                lastEmittedCol = c + (isWide ? 2 : 1);
            }
        }

        // Nothing stays open past the cells: raw payloads and whatever the caller appends
        // next must not inherit a style.
        if (active.Length > 0) sb.Append(SgrReset);
        if (activeLink.Length > 0) sb.Append(Hyperlink.Close);

        // ── Raw escape regions ─────────────────────────────────────────────────────
        // 1. Emit cleanup for payloads that are gone this frame, and for those that moved.
        //    A move needs one too: graphics protocols place an image *in addition to* its
        //    existing placements rather than replacing them, so leaving the old position
        //    alone strands a copy of the image there. All cleanups go out before any
        //    placement below, so a delete cannot land on top of a placement just made.
        //    Releases held back from a resize or a new context go first of all.
        if (!relative && _pendingRelease is { Length: > 0 })
        {
            sb.Append(_pendingRelease);
            _pendingRelease.Clear();
        }
        if (!relative && _prevRawRegions is not null)
        {
            foreach (var prev in _prevRawRegions)
            {
                if (!IsRawPayloadStillAtSameRegion(prev))
                {
                    var cleanup = prev.Payload.Cleanup(prev.Region);
                    if (cleanup is not null) sb.Append(cleanup);

                    // Gone from the screen, not moved: the terminal still holds what a
                    // retained payload showed, so coming back costs a placement.
                    if (prev.Payload is IRetainedPayload { CanBeKept: true } && !IsRawPayloadInFrame(prev.Hash))
                        (_held ??= new HeldPayloads()).Add(prev.Hash, prev.Payload);
                }
            }
        }

        // 2. Emit current raw regions. Matching on payload identity rather than on region
        //    is what makes motion affordable: a scrolling row changes every region every
        //    frame, and re-uploading each image per frame costs the whole payload again.
        //    - Not present last frame    → full Encode() (upload + place), unless it was
        //      preloaded: the terminal holds it already, so Place() as for a move.
        //    - Present, at a new region  → Place(): step 1 already deleted the placement at
        //      the old region, so this one is mandatory — skipping it leaves nothing on
        //      screen — but it must not re-upload.
        //    - Present, same region      → Refresh(), which is optional and usually null;
        //      a payload that stayed put generally needs nothing at all.
        //    - Encoded by an earlier copy this frame → Place(). Uploading again under the
        //      same id would replace the image and delete the placement just made, and
        //      the upload also deleted any older placement, so a copy that did not move
        //      needs placing too.
        if (!relative && _rawRegions is not null)
        {
            for (int i = 0; i < _rawRegions.Count; i++)
            {
                var entry = _rawRegions[i];
                bool alreadyUploaded = (WasRawPayloadPresentLastFrame(entry)
                                        || _held?.Contains(entry.Hash) == true)
                                    && _forgotten?.Contains(entry.Hash) != true;
                // Same hash, same alreadyUploaded verdict: an earlier copy that was not
                // uploaded either means this one was encoded by that earlier copy's Encode.
                bool uploadedThisFrame = !alreadyUploaded && IsRawPayloadEarlierInFrame(i);

                // Cursor-move to region top-left (used by both paths below).
                // For DCS-passthrough payloads (Kitty/tmux) the payload
                // embeds its own cursor-move inside the DCS block; this
                // outer move is harmless there but required for non-tmux paths.
                void EmitCursorMove()
                {
                    sb.Append("\x1b[");
                    sb.Append(entry.Region.Row + 1);
                    sb.Append(';');
                    sb.Append(entry.Region.Col + 1);
                    sb.Append('H');
                }

                if (!alreadyUploaded && !uploadedThisFrame)
                {
                    EmitCursorMove();
                    foreach (var seq in entry.Payload.Encode(entry.Region, ColorProfile))
                        sb.Append(seq);
                }
                else if (uploadedThisFrame || !WasRawPayloadAtSameRegionLastFrame(entry))
                {
                    EmitCursorMove();
                    foreach (var seq in entry.Payload.Place(entry.Region, ColorProfile))
                        sb.Append(seq);
                }
                else
                {
                    var refresh = entry.Payload.Refresh(entry.Region, ColorProfile);
                    if (refresh is not null)
                    {
                        EmitCursorMove();
                        foreach (var seq in refresh)
                            sb.Append(seq);
                    }
                }
            }
        }

        // A held payload that appeared this frame is on screen now; the entry above
        // served every copy of it, and the frame-to-frame tracking covers it from here.
        if (_held is { Count: > 0 } && _rawRegions is not null)
            foreach (var entry in _rawRegions)
                _held.Remove(entry.Hash);

        // After the placements: what is on screen is out of the set, so only off-screen
        // content is ever freed.
        if (!relative) _held?.TrimTo(HeldLimitBytes, sb);

        // A forgotten payload on screen was just re-encoded; one that is not will be when
        // it next appears, since it is then new to the frame-to-frame tracking anyway.
        _forgotten = null;

        // Swap buffers: current → previous; old previous → current (reused, cleared by Reset next frame)
        var oldPrev = _prev;
        _prev       = _cells;
        (_prevStamps, _stamps) = (_stamps, _prevStamps);
        _prevWidth  = w;
        _prevHeight = h;
        // Reuse the old prev array as next frame's current buffer (Reset() will clear it)
        _cells = oldPrev ?? new string[w * h];

        return sb.ToString();
    }

    private const string SgrReset = "\x1b[0m";

    /// <summary>
    /// Appends one stored cell, merging runs of one style. A cell of the shape the style
    /// renderer produces — opening SGR, glyph, <see cref="SgrReset"/> — contributes only its
    /// glyph when its opening is already active; anything else (an unstyled glyph, or text
    /// of another shape) closes the active style and goes out as stored. Works on spans,
    /// so a frame allocates nothing per cell.
    /// </summary>
    internal static void AppendCell(StringBuilder sb, string cell, ref ReadOnlySpan<char> active)
    {
        // A cell with a link goes out with it closed again, so a caller that does not track
        // links cannot leave one open.
        ReadOnlySpan<char> link = default;
        AppendCell(sb, cell, ref active, ref link);
        if (link.Length > 0) sb.Append(Hyperlink.Close);
    }

    /// <summary>
    /// <see cref="AppendCell(StringBuilder, string, ref ReadOnlySpan{char})"/> that also merges
    /// runs of one hyperlink. A linked cell is its inner cell between an OSC 8 open and close
    /// (<see cref="Styling.Hyperlink"/>); the open goes out when the target changes, and the
    /// close when a different target or an unlinked cell follows. The caller closes
    /// <paramref name="activeLink"/> before moving the cursor and at the end of the frame.
    /// </summary>
    internal static void AppendCell(StringBuilder sb, string cell, ref ReadOnlySpan<char> active, ref ReadOnlySpan<char> activeLink)
    {
        var span = cell.AsSpan();
        ReadOnlySpan<char> link = default;

        // Every cell of a frame comes through here, so an unlinked one must cost no more than
        // it did before links: a styled cell opens with ESC '[', a linked one with ESC ']'.
        if (span.Length > Hyperlink.OpenPrefix.Length + Hyperlink.Close.Length
            && span[1] == ']'
            && span.StartsWith(Hyperlink.OpenPrefix.AsSpan()) && span.EndsWith(Hyperlink.Close.AsSpan()))
        {
            int st = span.IndexOf(Hyperlink.Terminator.AsSpan());
            if (st >= Hyperlink.OpenPrefix.Length)
            {
                link = span[Hyperlink.OpenPrefix.Length..st];
                span = span[(st + Hyperlink.Terminator.Length)..^Hyperlink.Close.Length];
            }
        }

        if ((activeLink.Length | link.Length) != 0 && !activeLink.SequenceEqual(link))
        {
            if (activeLink.Length > 0) sb.Append(Hyperlink.Close);
            if (link.Length > 0)
            {
                sb.Append(Hyperlink.OpenPrefix);
                sb.Append(link);
                sb.Append(Hyperlink.Terminator);
            }
            activeLink = link;
        }

        ReadOnlySpan<char> open = default;
        ReadOnlySpan<char> glyph = span;
        bool styled = false;

        if (span.Length > 4 + SgrReset.Length && span[0] == '\x1b' && span[1] == '['
            && span.EndsWith(SgrReset.AsSpan()))
        {
            int m = span.IndexOf('m');
            if (m > 1 && m < span.Length - SgrReset.Length)
            {
                open  = span[..(m + 1)];
                glyph = span.Slice(m + 1, span.Length - SgrReset.Length - m - 1);
                styled = true;
            }
        }

        if (styled)
        {
            if (!active.SequenceEqual(open))
            {
                if (active.Length > 0) sb.Append(SgrReset);
                sb.Append(open);
                active = open;
            }
            sb.Append(glyph);
            return;
        }

        if (active.Length > 0)
        {
            sb.Append(SgrReset);
            active = default;
        }
        sb.Append(span);
    }

    /// <summary>
    /// Moves the cursor from viewport row <paramref name="cursorRow"/> to
    /// (<paramref name="row"/>, <paramref name="col"/>): up or down by the difference, then
    /// to the column. Cursor-up and -down stop at the screen's edge instead of scrolling,
    /// so the target row must already be on screen.
    /// </summary>
    internal static void AppendRelativeMove(StringBuilder sb, ref int cursorRow, int row, int col)
    {
        int delta = row - cursorRow;
        if (delta != 0)
        {
            sb.Append("\x1b[");
            sb.Append(Math.Abs(delta));
            sb.Append(delta < 0 ? 'A' : 'B');
        }
        sb.Append("\x1b[");
        sb.Append(col + 1);
        sb.Append('G');
        cursorRow = row;
    }

    /// <inheritdoc/>
    public void SetCursorDescriptor(CursorDescriptor cursor)
    {
        // Off the screen: its position may be negative, which no cursor move can express.
        if (cursor.Visible && !Region.Contains(cursor.Col, cursor.Row)) return;
        Cursor = cursor;
        _cursorStamp = ++_seq;
    }

    /// <summary>
    /// Register a raw escape payload for <paramref name="region"/>.
    /// Cells covered by the region are filled with <see cref="RawRegionSpacer"/> sentinels
    /// so <see cref="ToAnsiFrame"/> skips them during the cell diff pass.
    /// The payload's sequences are emitted after the cell diff in the same frame.
    /// </summary>
    public void WriteRawEscape(Region region, IRawEscapePayload payload)
    {
        (_rawRegions ??= new()).Add(new RawEntry(region, payload, payload.ContentHash));
        SentinelFillRegion(region, ++_seq);
    }

    /// <summary>
    /// Sequences that transmit <paramref name="payload"/> to the terminal ahead of its
    /// first appearance, or null when there is nothing to send. Call between frames.
    /// </summary>
    /// <remarks>
    /// Returns null when the payload is on screen already, was already preloaded, or has
    /// no transmit step (<see cref="IRawEscapePayload.Transmit"/> returned null). Otherwise
    /// the payload is recorded as held, and the frame it first appears in places it
    /// instead of encoding it — which is the point: the upload goes out when the bytes
    /// arrive, not on the frame where its latency is visible.
    /// </remarks>
    public string? Preload(IRawEscapePayload payload)
    {
        int hash = payload.ContentHash;

        // Between frames _rawRegions holds the frame on screen.
        if (_rawRegions is not null)
            foreach (var entry in _rawRegions)
                if (entry.Hash == hash) return null;

        if (_held?.Contains(hash) == true) return null;

        var sequences = payload.Transmit(ColorProfile);
        if (sequences is null) return null;

        var sb = new StringBuilder();
        foreach (var seq in sequences) sb.Append(seq);
        (_held ??= new HeldPayloads()).Add(hash, payload);
        _held.TrimTo(HeldLimitBytes, sb);
        return sb.ToString();
    }

    /// <summary>
    /// Record that the terminal no longer holds the payload with
    /// <paramref name="contentHash"/> — it evicted the image — so the next frame encodes it
    /// in full rather than placing data that is gone. Call between frames.
    /// </summary>
    internal void ForgetRawPayload(int contentHash)
    {
        _held?.Remove(contentHash);
        (_forgotten ??= new()).Add(contentHash);
    }

    // ── Raw region helpers ───────────────────────────────────────────────────────

    /// <summary>Fill every cell in <paramref name="region"/> with <see cref="RawRegionSpacer"/>.</summary>
    private void SentinelFillRegion(Region region, int stamp)
    {
        int w      = Region.Width;
        int rStart = region.Row - Region.Row;
        int rEnd   = rStart + region.Height;
        int cStart = region.Col - Region.Col;
        int cEnd   = cStart + region.Width;

        for (int r = rStart; r < rEnd; r++)
        {
            if (r < 0 || r >= Region.Height) continue;
            for (int c = cStart; c < cEnd; c++)
            {
                if (c < 0 || c >= w) continue;
                int idx = r * w + c;
                if ((uint)idx < (uint)_cells.Length)
                {
                    _cells[idx]  = RawRegionSpacer;
                    if (_stamps is not null) _stamps[idx] = stamp;
                }
            }
        }
    }

    /// <summary>
    /// Sequences that remove every raw-escape payload currently on screen, for use when
    /// tearing the application down.
    /// </summary>
    /// <remarks>
    /// Pixel graphics live outside the cell buffer, so leaving the alternate screen does
    /// not necessarily take them with it. Under tmux especially: the payloads were passed
    /// through to the outer terminal, whose screen tmux does not model, so nothing else
    /// will ever clean them up and they outlive the process that drew them.
    /// </remarks>
    public string? BuildRawCleanup()
    {
        var sb = new StringBuilder();

        // After the final frame the current list holds it; before any Reset, so does prev.
        var entries = _rawRegions ?? _prevRawRegions;
        if (entries is not null)
        {
            foreach (var entry in entries)
            {
                var cleanup = entry.Payload.Cleanup(entry.Region);
                if (cleanup is not null) sb.Append(cleanup);
            }
        }

        // Content kept for images that left the screen is freed too, and forgotten: the
        // terminal is being handed back, to the shell or to a process run by Cmd.Exec.
        TakeHeldReleases(sb);
        return sb.Length == 0 ? null : sb.ToString();
    }

    /// <summary>Whether <see cref="TakeHeldReleases"/> would free anything.</summary>
    internal bool HoldsReleasable => _held is { Bytes: > 0 } || _pendingRelease is { Length: > 0 };

    /// <summary>
    /// Append the sequences that free all held content to <paramref name="sb"/>, including
    /// any still waiting for a frame, and forget it.
    /// </summary>
    internal void TakeHeldReleases(StringBuilder sb)
    {
        if (_pendingRelease is { Length: > 0 })
        {
            sb.Append(_pendingRelease);
            _pendingRelease.Clear();
        }
        _held?.ReleaseAll(sb);
    }

    /// <summary>
    /// Free <paramref name="releases"/> at the start of the next frame's raw payloads: what
    /// a context the renderer discarded was still holding.
    /// </summary>
    internal void ReleaseNextFrame(string releases)
    {
        if (releases.Length > 0) (_pendingRelease ??= new StringBuilder()).Append(releases);
    }

    /// <summary>Whether a payload with <paramref name="hash"/> is in this frame, anywhere.</summary>
    private bool IsRawPayloadInFrame(int hash)
    {
        if (_rawRegions is null) return false;
        foreach (var cur in _rawRegions)
            if (cur.Hash == hash) return true;
        return false;
    }

    /// <summary>
    /// Returns true if <paramref name="prev"/>'s payload is still on screen this frame at
    /// exactly the same region — the one case needing neither a delete nor a re-place.
    /// Anything else (gone, or moved) is cleaned up first.
    /// </summary>
    private bool IsRawPayloadStillAtSameRegion(RawEntry prev)
    {
        if (_rawRegions is null) return false;
        foreach (var cur in _rawRegions)
            if (cur.Hash == prev.Hash && cur.Region == prev.Region) return true;
        return false;
    }

    /// <summary>
    /// True when a copy of the payload at <paramref name="index"/> comes earlier in this
    /// frame's raw regions — the one that does any uploading for both.
    /// </summary>
    private bool IsRawPayloadEarlierInFrame(int index)
    {
        // Linear: a frame holds a handful of raw regions, and this runs only for payloads
        // being uploaded, so it costs nothing in the steady state.
        int hash = _rawRegions![index].Hash; // only called while iterating _rawRegions
        for (int j = 0; j < index; j++)
            if (_rawRegions[j].Hash == hash) return true;
        return false;
    }

    /// <summary>
    /// Returns true if this payload was on screen last frame, anywhere. The terminal still
    /// holds its data, so it can be re-placed instead of re-transmitted.
    /// </summary>
    private bool WasRawPayloadPresentLastFrame(RawEntry entry)
    {
        if (_prevRawRegions is null) return false;
        foreach (var prev in _prevRawRegions)
            if (prev.Hash == entry.Hash) return true;
        return false;
    }

    /// <summary>
    /// True when this payload occupied this same region last frame, i.e. it did not move.
    /// The inverse of the test in <see cref="IsRawPayloadStillAtSameRegion"/>, read from the
    /// current frame's side: that one decides whether a vacated region needs a delete, this
    /// one whether the payload needs re-placing where it now sits.
    /// </summary>
    private bool WasRawPayloadAtSameRegionLastFrame(RawEntry entry)
    {
        if (_prevRawRegions is null) return false;
        foreach (var prev in _prevRawRegions)
            if (prev.Hash == entry.Hash && prev.Region == entry.Region) return true;
        return false;
    }
}