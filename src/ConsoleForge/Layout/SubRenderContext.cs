using ConsoleForge.Styling;

namespace ConsoleForge.Layout;

/// <summary>
/// A delegating <see cref="IRenderContext"/> that forwards writes to a parent context
/// but with a restricted sub-region. Used by <c>BorderBox</c> to give the body widget
/// its own clipped region.
/// </summary>
public sealed class SubRenderContext : IRenderContext
{
    private readonly IRenderContext _parent;

    // The cell buffer behind this context, when it is ours, and the columns writes
    // may touch: this region intersected with every enclosing sub-context's. Text that
    // runs past the region's right edge is cut there rather than handed to the parent,
    // which would draw it over whatever widget sits next to this one.
    private readonly RenderContext? _root;
    private readonly int _clipLeft, _clipRight, _clipTop, _clipBottom;

    private Region Clip => new(_clipLeft, _clipTop,
        Math.Max(0, _clipRight - _clipLeft), Math.Max(0, _clipBottom - _clipTop));

    /// <summary>The allocated region this sub-context is restricted to.</summary>
    public Region Region { get; }
    /// <inheritdoc/>
    public Theme Theme => _parent.Theme;
    /// <inheritdoc/>
    public ColorProfile ColorProfile => _parent.ColorProfile;
    /// <inheritdoc/>
    public ResolvedLayout Layout => _parent.Layout;

    /// <inheritdoc/>
    public CursorDescriptor? Cursor => _parent.Cursor;

    /// <summary>
    /// Initialises a sub-context that forwards writes to <paramref name="parent"/>
    /// but restricts rendering to <paramref name="region"/>.
    /// </summary>
    public SubRenderContext(IRenderContext parent, Region region)
    {
        _parent = parent;
        Region = region;

        (_clipLeft, _clipRight) = (region.Col, region.Col + region.Width);
        (_clipTop, _clipBottom) = (region.Row, region.Row + region.Height);
        if (parent is SubRenderContext sub)
        {
            _root       = sub._root;
            _clipLeft   = Math.Max(_clipLeft,   sub._clipLeft);
            _clipRight  = Math.Min(_clipRight,  sub._clipRight);
            _clipTop    = Math.Max(_clipTop,    sub._clipTop);
            _clipBottom = Math.Min(_clipBottom, sub._clipBottom);
        }
        else if (parent is RenderContext root)
        {
            _root = root;
        }
    }

    /// <inheritdoc/>
    public void Write(int col, int row, string text, Style style)
    {
        if (row < Region.Row || row >= Region.Row + Region.Height) return;
        if (col >= Region.Col + Region.Width) return;
        if (_root is not null)
        {
            if (row < _clipTop || row >= _clipBottom) return;
            _root.WriteClipped(col, row, text, in style, _clipLeft, _clipRight);
            return;
        }
        // An unknown parent: forward, and let it clip as it does.
        _parent.Write(col, row, text, style);
    }

    /// <summary>
    /// Writes characters <c>[start, end)</c> of <paramref name="text"/> to <paramref name="ctx"/>, as
    /// <see cref="IRenderContext.Write"/> does with that part cut out. It is cut out only for a context that is not the
    /// framework's own: a widget that writes a line in runs would allocate a string for each of them on every frame.
    /// </summary>
    internal static void Write(IRenderContext ctx, int col, int row, string text, int start, int end, in Style style)
    {
        if (ctx is RenderContext own)
            own.WriteClipped(col, row, text.AsSpan(start, end - start), in style, own.Region.Col, own.Region.Col + own.Region.Width, blanks: false);
        else if (ctx is SubRenderContext { _root: { } root } sub)
        {
            if (row >= sub._clipTop && row < sub._clipBottom)
                root.WriteClipped(col, row, text.AsSpan(start, end - start), in style, sub._clipLeft, sub._clipRight, blanks: false);
        }
        else ctx.Write(col, row, text[start..end], style);
    }

    /// <summary>
    /// Dims what is already drawn in <paramref name="area"/>, within this context's clip.
    /// Does nothing when the buffer behind it is not the framework's own.
    /// </summary>
    internal void Dim(Region area) => _root?.Dim(area, Clip);

    /// <summary>
    /// Keeps every render open around this call out of the widget cache; see
    /// <see cref="RenderContext.MarkOpenRendersUnservable"/>. Nothing when the buffer behind
    /// it is not the framework's own, which has no cache.
    /// </summary>
    internal void MarkOpenRendersUnservable() => _root?.MarkOpenRendersUnservable();

    /// <inheritdoc/>
    public bool TryReuseWidget(IWidget widget, Region region) =>
        _root?.TryReuseWidget(widget, region, Clip)
        ?? _parent.TryReuseWidget(widget, region);

    /// <inheritdoc/>
    public void RegisterWidget(IWidget widget, Region region)
    {
        if (_root is not null) _root.RegisterWidget(widget, region, Clip);
        else _parent.RegisterWidget(widget, region);
    }

    /// <inheritdoc/>
    public void SetCursorDescriptor(CursorDescriptor cursor)
    {
        if (cursor.Visible && !Clip.Contains(cursor.Col, cursor.Row)) return;
        _parent.SetCursorDescriptor(cursor);
    }

    /// <inheritdoc/>
    public void WriteRawEscape(Region region, IRawEscapePayload payload)
    {
        // Clamp region to this sub-context's bounds before forwarding.
        // A widget must not paint outside its allocated region.
        int col    = Math.Max(region.Col, Region.Col);
        int row    = Math.Max(region.Row, Region.Row);
        int right  = Math.Min(region.Col + region.Width,  Region.Col + Region.Width);
        int bottom = Math.Min(region.Row + region.Height, Region.Row + Region.Height);
        int w = right  - col;
        int h = bottom - row;
        if (w <= 0 || h <= 0) return;
        _parent.WriteRawEscape(new Region(col, row, w, h), payload);
    }
}