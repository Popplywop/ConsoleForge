using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A single-line text input widget that accepts keyboard input when focused.
/// </summary>
public sealed record TextInput : IFocusable
{
    // ── IFocusable ───────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public bool HasFocus { get; init; }

    /// <inheritdoc/>
    public string? FocusKey { get; init; }

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Fixed(1);

    // ── TextInput-specific ───────────────────────────────────────────────────
    /// <summary>Current text value in the input field.</summary>
    public string Value { get; init; } = "";
    /// <summary>Placeholder text shown when <see cref="Value"/> is empty.</summary>
    public string Placeholder { get; init; } = "";
    /// <summary>Zero-based index of the cursor within <see cref="Value"/>.</summary>
    public int CursorPosition { get; init; }
    /// <summary>
    /// The fixed end of the selection, as an index into <see cref="Value"/> (the other end is
    /// <see cref="CursorPosition"/>); null selects nothing. Drawn in <see cref="Theme.SelectionStyle"/> (reverse video under 256 colours) while the
    /// input has focus.
    /// </summary>
    public int? SelectionAnchor { get; init; }
    /// <summary>
    /// Draw each grapheme of <see cref="Value"/> as this character instead of itself, as a
    /// password field does; null (the default) shows the text. <see cref="Value"/> still
    /// holds the real text and editing is unchanged — only what is drawn differs.
    /// </summary>
    /// <remarks>
    /// <para>One grapheme is one mask character however many UTF-16 units or columns it
    /// takes (an emoji, a combining sequence or a wide glyph each show one mask), so the
    /// field shows neither the length in code units nor the width of what was typed. Pick
    /// a narrow character such as <c>'*'</c> or <c>'•'</c>. The cursor, the selection and
    /// the sideways scroll are placed by mask columns, and the
    /// <see cref="Placeholder"/> shows unmasked while the value is empty.</para>
    /// <para><b>Clipboard</b> — the widget never touches the clipboard:
    /// <see cref="Update"/> always returns a null command, and
    /// <see cref="TextInputState.HandleKey"/> leaves Ctrl+C, Ctrl+X and Ctrl+V unbound. The
    /// leak is in the model, which binds those keys to <see cref="TextInputState.Copy"/> and
    /// <see cref="TextInputState.Cut"/>: for a masked field leave Ctrl+C unbound and make
    /// Ctrl+X <see cref="TextInputState.DeleteSelection"/>, so a selection cannot be copied
    /// out as clear text.</para>
    /// </remarks>
    public char? MaskChar { get; init; }
    /// <summary>Visual style for the input text. Inherits theme base style when no properties are set.</summary>
    public Style Style { get; init; } = Style.Default;
    /// <summary>
    /// Shape of the terminal cursor while the input has focus. <see cref="CursorShape.Default"/>
    /// leaves it to the terminal's own setting.
    /// </summary>
    public CursorShape CursorShape { get; init; } = CursorShape.Default;
    /// <summary>
    /// Whether the terminal cursor blinks while the input has focus. Has no effect with
    /// <see cref="CursorShape.Default"/>.
    /// </summary>
    public bool CursorBlink { get; init; }

    /// <summary>Object-initializer constructor; all properties default.</summary>
    public TextInput() { }

    /// <summary>
    /// Positional constructor for inline usage.
    /// </summary>
    /// <param name="value">Initial text value.</param>
    /// <param name="placeholder">Placeholder shown when value is empty.</param>
    /// <param name="cursorPosition">Initial cursor position (clamped to value length).</param>
    /// <param name="style">Optional visual style override.</param>
    public TextInput(
        string value = "",
        string placeholder = "",
        int cursorPosition = 0,
        Style? style = null)
    {
        Value = value;
        Placeholder = placeholder;
        CursorPosition = Math.Clamp(cursorPosition, 0, value.Length);
        if (style is not null) Style = style.Value;
    }

    /// <summary>
    /// Show <paramref name="state"/>: its text, cursor and selection, as a model holding a
    /// <see cref="TextInputState"/> stores them.
    /// </summary>
    /// <param name="state">The text and cursor to show.</param>
    /// <param name="placeholder">Placeholder shown when the text is empty.</param>
    /// <param name="style">Optional visual style override.</param>
    public TextInput(TextInputState state, string placeholder = "", Style? style = null)
        : this(state.Value, placeholder, state.Cursor, style)
    {
        SelectionAnchor = state.SelectionAnchor;
    }

    /// <inheritdoc/>
    public IFocusable WithFocus(string key, bool hasFocus) =>
        HasFocus == hasFocus && string.Equals(FocusKey, key, StringComparison.Ordinal)
            ? this
            : this with { FocusKey = key, HasFocus = hasFocus };

    /// <summary>
    /// Apply one key press to <see cref="Value"/> and <see cref="CursorPosition"/> and
    /// return the edited widget — this instance is never mutated, so the model must store
    /// what comes back.
    /// </summary>
    /// <remarks>
    /// The editing rules live in <see cref="TextInputState"/>; this only carries them
    /// across, so a model that keeps its own <see cref="TextInputState"/> and one that
    /// stores the widget behave identically.
    /// </remarks>
    public (IFocusable Next, ICmd? Cmd) Update(KeyMsg key)
    {
        // The widget holds the text, not a state, so there is no history for it to extend: keep
        // the reducer from recording steps nobody can reach. Models wanting undo hold the state.
        var before = new TextInputState(Value, CursorPosition, SelectionAnchor) { MaxUndo = 0 };
        var after = before.HandleKey(key);
        if (ReferenceEquals(after, before)) return (this, null);

        return (this with { Value = after.Value, CursorPosition = after.Cursor, SelectionAnchor = after.SelectionAnchor }, null);
    }

    // ── Render ───────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        var effectiveStyle = Style.Inherit(ctx.Theme.BaseStyle);

        // Apply widget's own padding (not inherited — local property)
        int padL = Style.HasPadding ? Style.PaddingLeft : 0;
        int padR = Style.HasPadding ? Style.PaddingRight : 0;
        int textCol = region.Col + padL;
        int textWidth = Math.Max(0, region.Width - padL - padR);
        if (textWidth <= 0) return;

        // Scroll sideways to keep the cursor in view. CursorPosition indexes UTF-16 units,
        // but the terminal cursor is placed in columns, so the offset is the visual width
        // of the text before it — a wide glyph or an emoji is one index step and two
        // columns. The text used to be cut at the box's width and the cursor pinned to its
        // edge, so typing past the width went on invisibly.
        //
        // A masked value is drawn as one mask per grapheme, so every index into Value is
        // mapped to one into the mask string (Shown) before it measures anything.
        var shown = MaskChar is { } mask ? MaskText(Value, mask) : Value;
        int cursorCol = 0, scroll = 0;
        if (HasFocus && Value.Length > 0)
        {
            int pos = Math.Clamp(CursorPosition, 0, Value.Length);
            cursorCol = TextUtils.VisualWidth(shown.AsSpan(0, ShownIndex(pos)));
            scroll    = HorizontalScroll(cursorCol, textWidth);
        }

        var display = Value.Length > 0 ? shown : Placeholder;
        // Built only when there is an anchor: normalising the state walks the text, which a
        // focused input with no selection has no reason to pay for every frame.
        TextInputState? selection = HasFocus && Value.Length > 0 && SelectionAnchor is not null
            ? new TextInputState(Value, CursorPosition, SelectionAnchor)
            : null;
        if (selection is { HasSelection: true })
        {
            // Three runs, the middle one in the selection style, through the clip so a scrolled or
            // overlong line is cut at the box the same way as below.
            int start = ShownIndex(selection.SelectionStart), end = ShownIndex(selection.SelectionEnd);
            int before = TextUtils.VisualWidth(shown.AsSpan(0, start));
            int inside = TextUtils.VisualWidth(shown.AsSpan(start, end - start));
            var clip = new SubRenderContext(ctx, new Region(textCol, region.Row, textWidth, 1));
            int x = textCol - scroll;
            var text = shown;
            if (start > 0) SubRenderContext.Write(clip, x, region.Row, text, 0, start, effectiveStyle);
            SubRenderContext.Write(clip, x + before, region.Row, text, start, end, StyledWriter.Lay(ctx.Theme.ResolveSelection(ctx.ColorProfile), effectiveStyle));
            if (end < text.Length) SubRenderContext.Write(clip, x + before + inside, region.Row, text, end, text.Length, effectiveStyle);
        }
        else if (scroll == 0)
        {
            // Clip to region width (visual-width-aware for wide chars)
            ctx.Write(textCol, region.Row, TextUtils.TruncateToWidth(display, textWidth), effectiveStyle);
        }
        else
        {
            // Shifted left past the box's edge; the clip cuts it (a wide glyph split by
            // the edge is drawn as a blank) and stops it at the right.
            var textRegion = new Region(textCol, region.Row, textWidth, 1);
            new SubRenderContext(ctx, textRegion).Write(textCol - scroll, region.Row, display, effectiveStyle);
        }

        if (HasFocus)
            ctx.SetCursorDescriptor(new(true, textCol + cursorCol - scroll, region.Row)
            {
                Shape = CursorShape,
                Blink = CursorBlink,
            });
    }

    /// <summary>Index into the drawn text for <paramref name="index"/> into <see cref="Value"/>: itself, or the number of graphemes before it when masked.</summary>
    private int ShownIndex(int index) =>
        MaskChar is null ? index : GraphemesStartingBefore(Value, index);

    /// <summary>
    /// How many grapheme clusters of <paramref name="text"/> start before <paramref name="index"/>.
    /// Walks the whole text rather than a prefix: an index inside a cluster (a cursor a model
    /// put mid-emoji) must not cut it in two and count the halves, which would put the
    /// cursor past the last mask.
    /// </summary>
    private static int GraphemesStartingBefore(string text, int index)
    {
        int count = 0;
        for (int at = 0; at < index && at < text.Length; count++)
            at += TextUtils.NextCluster(text.AsSpan(at), out _);
        return count;
    }

    private static string MaskText(string value, char mask) =>
        value.Length == 0 ? "" : new string(mask, GraphemesStartingBefore(value, value.Length));

    /// <summary>
    /// Columns to scroll so a cursor at <paramref name="cursorCol"/> is inside a box
    /// <paramref name="width"/> columns wide: none while it fits, otherwise just enough to
    /// put it in the last column. A pure function of the two, so it needs no state — the
    /// text simply slides as the cursor passes the right edge.
    /// </summary>
    internal static int HorizontalScroll(int cursorCol, int width) =>
        width <= 0 ? 0 : Math.Max(0, cursorCol - (width - 1));
}

/// <summary>
/// Was dispatched when a <see cref="TextInput"/> value or cursor position changed, back
/// when widgets emitted messages through a callback. Nothing raises it now —
/// <see cref="TextInput.Update"/> returns the edited widget directly.
/// </summary>
[Obsolete("Unused since widgets stopped emitting messages. TextInput.Update returns the next widget; store that instead.")]
public sealed record TextInputChangedMsg(
    TextInput Source,
    string NewValue,
    int NewCursorPosition) : IMsg;