using System.Diagnostics.CodeAnalysis;
using System.Text;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;

namespace ConsoleForge.Core;

/// <summary>
/// Renders widget trees to the terminal using a persistent double-buffered
/// <see cref="RenderContext"/>. Only changed cells are emitted each frame.
/// <para>
/// Supports a dirty flag: when clean, <see cref="RenderIfDirty"/> skips
/// <c>View()</c> and <c>Render()</c> entirely — zero allocations on static frames.
/// Mark dirty via <see cref="MarkDirty"/> whenever the model or theme changes.
/// </para>
/// </summary>
internal sealed class Renderer
{
    private ViewDescriptor _lastView;

    /// <summary>
    /// Persistent render context shared across frames for double-buffered diff rendering.
    /// Created lazily on first <see cref="Render"/> call; reset each subsequent frame.
    /// </summary>
    private RenderContext? _ctx;

    // Dirty flag: true = model/theme changed since last render, must re-render.
    // Starts true so first frame always renders.
    private volatile bool _isDirty = true;

    // Last-seen dimensions and theme — dirty if these change even without model change.
    private int _lastWidth;
    private int _lastHeight;
    private Theme _lastTheme = Theme.Default;

    // Two layout buffers, ping-ponged. Reuse alone would be enough to stop allocating,
    // but hit-testing reads the layout of the frame on screen, and a single buffer is
    // cleared and refilled by the next frame while that read is still the caller's only
    // source of regions — handing it the next frame's positions with no error. The same
    // hazard RenderContext ping-pongs _prevWidgets/_prevRegions to avoid.
    private readonly ResolvedLayout _layoutA = new();
    private readonly ResolvedLayout _layoutB = new();

    /// <summary>
    /// The developer overlay, drawn over each frame after the app's own widgets. Null unless
    /// the app was started with <c>CONSOLEFORGE_INSPECT=1</c>: a null check is all a frame costs.
    /// </summary>
    internal Inspector? Inspector { get; set; }

    /// <summary>Buffer describing the frame on screen. Null before the first frame.</summary>
    private ResolvedLayout? _lastLayout;

    /// <summary>The buffer not currently holding the on-screen frame.</summary>
    private ResolvedLayout NextLayoutBuffer()
        => ReferenceEquals(_lastLayout, _layoutA) ? _layoutB : _layoutA;

    /// <summary>
    /// The widget tree and resolved layout of the frame currently on screen; false before
    /// the first frame has been drawn.
    /// <para>
    /// Hit-testing uses this instead of calling <c>View()</c> and resolving again. The
    /// frame on screen is the one the user actually clicked, so testing against it is more
    /// correct than testing against a tree they have not been shown — and it is already
    /// resolved, so a click costs no tree rebuild and no layout pass.
    /// </para>
    /// <para>
    /// Callers must hold the render lock for as long as they read the returned layout: the
    /// next frame reclaims the other buffer, and a frame boundary crossed mid-read swaps
    /// the regions underneath them.
    /// </para>
    /// </summary>
    public bool TryGetLastFrame(
        [NotNullWhen(true)] out IWidget? root,
        [NotNullWhen(true)] out ResolvedLayout? layout)
    {
        root   = _lastView.RootWidget;
        layout = _lastLayout;
        return root is not null && layout is not null;
    }

    // ── Inline viewport ──────────────────────────────────────────────────────
    //
    // An inline viewport does not know which screen row it starts on, so rows are reached
    // by moving relative to the cursor, and the renderer keeps track of where that is.

    private bool _inline;

    // Rows the viewport holds on screen; 0 before its first frame.
    private int _inlineRows;

    // The viewport row the cursor is on, between frames.
    private int _cursorRow;

    // Inline and sized to content: each frame is as tall as the root measures.
    private bool _sizeToContent;

    // Set by a terminal resize: the next frame erases the viewport and starts it afresh.
    private bool _inlineReset;

    // Lines Cmd.Println asked for, written above the viewport by the next frame.
    private StringBuilder? _printAbove;

    /// <summary>True while printed lines wait for a frame to write them.</summary>
    public bool HasPendingPrint => _printAbove is { Length: > 0 };

    /// <summary>
    /// Queue <paramref name="text"/> to be printed above an inline viewport by the next
    /// frame, which erases the viewport, writes the lines where it was and draws it afresh
    /// below them. Does nothing unless drawing inline.
    /// </summary>
    public void PrintAbove(StyledText text, ColorProfile colorProfile, bool? hasDarkBackground = null)
    {
        if (!_inline) return;
        var sb = _printAbove ??= new StringBuilder();
        foreach (var span in text.Spans)
        {
            var lines = span.Text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append("\r\n");
                var clean = Printable(lines[i]);
                if (clean.Length > 0) sb.Append(span.Style.Resolve(hasDarkBackground).RenderCell(clean, colorProfile));
            }
        }
        sb.Append("\r\n");
        Invalidate();
    }

    /// <summary>
    /// <paramref name="text"/> without control characters, a tab made a space: anything
    /// else would move the cursor the renderer is keeping track of.
    /// </summary>
    private static string Printable(string text)
    {
        int i = 0;
        while (i < text.Length && !IsControl(text[i])) i++;
        if (i == text.Length) return text;

        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c == '\t') sb.Append(' ');
            else if (!IsControl(c)) sb.Append(c);
        }
        return sb.ToString();

        static bool IsControl(char c) => c < ' ' || c is >= '\x7F' and <= '\x9F';
    }

    /// <summary>
    /// The terminal changed size: erase the viewport and draw the next frame afresh from
    /// its first row. Between frames the cursor waits at the viewport's top-left, where a
    /// terminal that re-wraps the rows it holds also keeps it, so the erase starts there
    /// either way. A visible cursor waits elsewhere, so the erase starts as many rows above
    /// it as it was on, which is exact only where the rows above it did not re-wrap.
    /// </summary>
    public void InlineResized()
    {
        _inlineReset = true;
        Invalidate(); // the erase takes every cell the diff would otherwise skip
    }

    /// <summary>
    /// Draw from here on into an inline viewport starting on the cursor's line, instead of
    /// addressing the screen from its top-left. Call before the first frame.
    /// </summary>
    /// <param name="sizeToContent">
    /// Size each frame to the root's measured height, up to the height the frame is
    /// rendered at, instead of filling that height.
    /// </param>
    public void UseInlineViewport(bool sizeToContent = false)
    {
        _inline = true;
        _sizeToContent = sizeToContent;
    }

    /// <summary>
    /// The rows a frame of <paramref name="root"/> takes when offered
    /// <paramref name="height"/>: all of them, unless the inline viewport sizes to content
    /// and the root can measure itself.
    /// </summary>
    private int FrameHeight(IWidget root, int width, int height)
    {
        if (!_sizeToContent || root is not IMeasurable measurable) return height;
        // At least one row: a viewport of none has nowhere to leave the cursor.
        return Math.Clamp(measurable.Measure(width, height).Height, 1, Math.Max(1, height));
    }

    /// <summary>
    /// Sequences that end the inline viewport: the cursor to the start of the line under
    /// the last frame, or with <paramref name="clear"/> the viewport erased and the cursor
    /// at its first row. Null when there is no inline frame on screen.
    /// </summary>
    public string? EndInlineViewport(bool clear)
    {
        if (!_inline || _inlineRows == 0) return null;

        var sb = new StringBuilder();
        if (clear)
        {
            RenderContext.AppendRelativeMove(sb, ref _cursorRow, 0, 0);
            sb.Append("\x1b[J");
        }
        else
        {
            // A line feed, not a cursor-down: on the screen's last row it has to scroll.
            RenderContext.AppendRelativeMove(sb, ref _cursorRow, _inlineRows - 1, 0);
            sb.Append("\r\n");
        }
        _inlineRows = 0;
        return sb.ToString();
    }

    /// <summary>The frame's bytes: addressed from the screen's top-left, or inline.</summary>
    private string Frame(RenderContext ctx, int height)
    {
        if (!_inline) return ctx.ToAnsiFrame();

        var sb = new StringBuilder();
        if ((_inlineReset || HasPendingPrint) && _inlineRows > 0)
        {
            RenderContext.AppendRelativeMove(sb, ref _cursorRow, 0, 0);
            sb.Append("\x1b[J");
            _inlineRows = 0;
        }
        _inlineReset = false;

        // Printed lines go where the viewport began, each ending in a line feed that
        // scrolls the screen at its bottom; the viewport is then made again under them.
        if (HasPendingPrint)
        {
            sb.Append('\r').Append(_printAbove);
            _printAbove!.Clear();
        }

        if (_inlineRows == 0)
        {
            // Make room: line feeds scroll the screen up when the cursor is too near the
            // bottom for the viewport to fit, then the cursor returns to the first row.
            sb.Append('\r');
            sb.Append('\n', height - 1);
            if (height > 1) sb.Append("\x1b[").Append(height - 1).Append('A');
            _cursorRow = 0;
        }
        else if (height > _inlineRows)
        {
            RenderContext.AppendRelativeMove(sb, ref _cursorRow, _inlineRows - 1, 0);
            for (int r = _inlineRows; r < height; r++) sb.Append("\r\n");
            _cursorRow = height - 1;
        }
        else if (height < _inlineRows)
        {
            RenderContext.AppendRelativeMove(sb, ref _cursorRow, height, 0);
            sb.Append("\x1b[J");
        }
        _inlineRows = height;

        sb.Append(ctx.ToRelativeAnsiFrame(ref _cursorRow));

        // Flush cannot place a visible cursor by screen position here; the move is part
        // of the frame instead. A hidden one waits at the top-left, the one cell a resize
        // that re-wraps rows cannot move off the viewport's first line.
        if (ctx.Cursor is { Visible: true } cursor)
            RenderContext.AppendRelativeMove(sb, ref _cursorRow, cursor.Row, cursor.Col);
        else
            RenderContext.AppendRelativeMove(sb, ref _cursorRow, 0, 0);

        return sb.ToString();
    }

    /// <summary>Mark dirty: next <see cref="RenderIfDirty"/> will re-render.</summary>
    public void MarkDirty()
    {
        _isDirty = true;
        FrameOwed?.Invoke();
    }

    /// <summary>True while a change waits for a frame to show it.</summary>
    public bool IsDirty => _isDirty;

    /// <summary>
    /// Called each time the renderer is marked dirty, on the thread that did it. <see cref="App"/> starts its frame
    /// timer here, so that no way of owing a frame can forget to.
    /// </summary>
    internal Action? FrameOwed { get; set; }

    /// <summary>
    /// Sequences that remove any pixel graphics still on screen, or null if there are none.
    /// Written during teardown — see <see cref="RenderContext.BuildRawCleanup"/> for why
    /// leaving the alternate screen is not enough.
    /// </summary>
    public string? BuildRawCleanup() => _ctx?.BuildRawCleanup();

    /// <summary>
    /// Transmit <paramref name="payload"/> to <paramref name="terminal"/> ahead of its first
    /// appearance — see <see cref="RenderContext.Preload"/>. A no-op before the first frame,
    /// when there is no context yet to record what the terminal holds.
    /// </summary>
    public void Preload(IRawEscapePayload payload, ITerminal terminal)
    {
        if (_ctx?.Preload(payload) is not { } sequences) return;
        terminal.Write(sequences);
        terminal.Flush();
    }

    /// <summary>
    /// The terminal reported that it no longer holds the payload with
    /// <paramref name="contentHash"/>: encode it in full on the next frame, and mark the
    /// renderer dirty so there is one. See <see cref="RenderContext.ForgetRawPayload"/>.
    /// </summary>
    internal void ForgetRawPayload(int contentHash)
    {
        if (_ctx is null) return;
        _ctx.ForgetRawPayload(contentHash);
        MarkDirty();
    }

    /// <summary>
    /// Render only if dirty. Returns true if a frame was produced and flushed.
    /// If clean (model/theme/size unchanged), skips View()+Render() entirely — zero alloc.
    /// </summary>
    public bool RenderIfDirty(
        IModel model,
        int width, int height,
        Theme theme,
        ColorProfile colorProfile,
        ITerminal terminal,
        bool? hasDarkBackground = null)
    {
        // Size or theme change always forces re-render regardless of dirty flag.
        bool sizeChanged  = width != _lastWidth || height != _lastHeight;
        bool themeChanged = !ReferenceEquals(theme, _lastTheme) && theme != _lastTheme;

        if (!_isDirty && !sizeChanged && !themeChanged) return false;

        _isDirty    = false;
        _lastWidth  = width;
        _lastHeight = height;
        _lastTheme  = theme;

        var root   = model.View();
        height     = FrameHeight(root, width, height);
        var layout = LayoutEngine.ResolveFrame(NextLayoutBuffer(), root, width, height);
        var rootRegion = layout.GetRegion(root) ?? new Region(0, 0, width, height);

        if (_ctx is null)
        {
            _ctx = new RenderContext(rootRegion, theme, colorProfile, layout, hasDarkBackground);
            if (_carriedReleases is not null) _ctx.ReleaseNextFrame(_carriedReleases);
            _carriedReleases = null;
        }
        else
            _ctx.Reset(rootRegion, theme, colorProfile, layout, hasDarkBackground);

        root.Render(_ctx);
        Inspector?.Draw(_ctx, layout);

        _lastView   = new ViewDescriptor
        {
            Content    = Frame(_ctx, height),
            Cursor     = _ctx.Cursor ?? new(Visible: false),
            RootWidget = root
        };
        _lastLayout = layout;

        Flush(terminal);
        return true;
    }

    /// <summary>
    /// Produce a rendered frame unconditionally (ignores dirty flag).
    /// Used by resize path which needs an immediate full redraw.
    /// </summary>
    public ViewDescriptor Render(
        IWidget root,
        int width, int height,
        Theme theme,
        ColorProfile colorProfile,
        bool? hasDarkBackground = null)
    {
        _lastWidth  = width;
        _lastHeight = height;
        _lastTheme  = theme;
        _isDirty    = false;

        height         = FrameHeight(root, width, height);
        var layout     = LayoutEngine.ResolveFrame(NextLayoutBuffer(), root, width, height);
        var rootRegion = layout.GetRegion(root) ?? new Region(0, 0, width, height);

        if (_ctx is null)
        {
            _ctx = new RenderContext(rootRegion, theme, colorProfile, layout, hasDarkBackground);
            if (_carriedReleases is not null) _ctx.ReleaseNextFrame(_carriedReleases);
            _carriedReleases = null;
        }
        else
            _ctx.Reset(rootRegion, theme, colorProfile, layout, hasDarkBackground);

        root.Render(_ctx);
        Inspector?.Draw(_ctx, layout);

        var view = new ViewDescriptor
        {
            Content    = Frame(_ctx, height),
            Cursor     = _ctx.Cursor ?? new(Visible: false),
            RootWidget = root
        };
        _lastView   = view;
        _lastLayout = layout;
        return view;
    }

    /// <summary>
    /// Flush the last rendered frame to <paramref name="terminal"/>.
    /// Updates title if set in the descriptor. The frame is wrapped in
    /// <see cref="ITerminal.BeginSynchronizedUpdate"/> and
    /// <see cref="ITerminal.EndSynchronizedUpdate"/>, End always called before
    /// <see cref="ITerminal.Flush"/> and even when a write throws.
    /// </summary>
    public void Flush(ITerminal terminal)
    {
        var view = _lastView;

        // The terminal holds the frame until End, so it never shows half of one. End is in
        // a finally: a write that throws must not leave the terminal holding every frame
        // after it.
        terminal.BeginSynchronizedUpdate();
        try
        {
            if (!string.IsNullOrEmpty(view.Title))
                terminal.SetTitle(view.Title);

            terminal.SetCursorVisible(false);
            terminal.Write(view.Content);

            if (view.Cursor.Visible && !_inline) // inline, the frame placed it
                terminal.SetCursorPosition(view.Cursor.Col, view.Cursor.Row);
            // Only a cursor the user can see has a shape to change; a hidden one leaves
            // what the terminal was last told alone.
            if (view.Cursor.Visible) SendCursorShape(terminal, view.Cursor.Shape, view.Cursor.Blink);
            terminal.SetCursorVisible(view.Cursor.Visible);
        }
        finally
        {
            terminal.EndSynchronizedUpdate();
        }

        terminal.Flush();
    }

    // What the terminal was last told. Blink is normalised away with the default shape, which
    // keeps the terminal's own blink setting, so toggling it there sends nothing.
    private CursorShape _sentShape;
    private bool _sentBlink;

    private void SendCursorShape(ITerminal terminal, CursorShape shape, bool blink)
    {
        blink &= shape != CursorShape.Default;
        if (shape == _sentShape && blink == _sentBlink) return;
        terminal.SetCursorShape(shape, blink);
        _sentShape = shape;
        _sentBlink = blink;
    }

    /// <summary>
    /// Give the terminal its own cursor shape back, if a frame changed it. Written to the
    /// terminal's buffer, not flushed. Called wherever the app hands the terminal back —
    /// exit, <see cref="Cmd.Exec"/>, <see cref="Cmd.Suspend"/> — and a no-op for an app
    /// that never set a shape. The next visible cursor sends its shape again.
    /// </summary>
    public void ResetCursorShape(ITerminal terminal) => SendCursorShape(terminal, CursorShape.Default, blink: false);

    // Sequences freeing what a discarded context held, for the next context's first frame.
    private string? _carriedReleases;

    /// <summary>
    /// Invalidate the previous frame buffer, forcing a full redraw on the next flush.
    /// Call after terminal resize or external clear.
    /// </summary>
    public void Invalidate()
    {
        // The context goes, and with it the record of images the terminal holds off
        // screen. They are freed with the next frame rather than left in the terminal.
        if (_ctx is { HoldsReleasable: true })
        {
            var releases = new System.Text.StringBuilder(_carriedReleases);
            _ctx.TakeHeldReleases(releases);
            _carriedReleases = releases.Length > 0 ? releases.ToString() : null;
        }
        _ctx = null;
        _lastLayout = null;
        MarkDirty();
    }
}