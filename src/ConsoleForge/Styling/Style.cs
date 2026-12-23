using System.Collections.Concurrent;
using System.Text;

namespace ConsoleForge.Styling;

/// <summary>
/// Immutable value type carrying visual style properties.
/// Uses a bitmask to distinguish "unset" from "set to default".
/// All mutating methods return a new Style value (fluent builder pattern).
/// </summary>
public readonly struct Style : IEquatable<Style>
{
    // Cache of computed ANSI open/close sequences keyed by (props, fg, bg, profile).
    // Style is immutable so these are deterministic — compute once, reuse.
    //
    // Keyed by the colours themselves, compared by value, not by their hash codes: two
    // colours whose hashes collide would otherwise share one entry and draw each other's
    // escape sequence.
    private static readonly ConcurrentDictionary<(uint props, IColor? fg, IColor? bg, ColorProfile profile), (string open, string close)>
        _ansiCache = new();

    // Per-char styled cell cache: keyed by (props, fg, bg, profile, char).
    // Covers the dominant hot path: single chars written to cells each frame.
    private static readonly ConcurrentDictionary<(uint props, IColor? fg, IColor? bg, ColorProfile profile, char ch), string>
        _charCache = new();

    // Both caches are bounded. Distinct styles are few in most apps, but a gradient, a
    // colour animation or a half-block image draws a fresh colour pair per cell, and every
    // pair used to stay cached for the life of the process. Past the bound a cache is
    // emptied and refills with what is in use now: the steady state of any one screen is
    // far below it, so this only ever trims what a moving picture left behind.
    private const int MaxAnsiEntries = 16_384;
    private const int MaxCharEntries = 65_536;
    private static int _ansiCount, _charCount;

    private static void AddBounded<TKey, TValue>(
        ConcurrentDictionary<TKey, TValue> cache, ref int count, int max, TKey key, TValue value)
        where TKey : notnull
    {
        if (!cache.TryAdd(key, value)) return;
        if (Interlocked.Increment(ref count) <= max) return;
        cache.Clear();
        Interlocked.Exchange(ref count, 0);
    }

    // Per-style tables of the ASCII cells, so RenderContext.Write hashes the style once per
    // call and indexes by character instead of hashing it once per cell. Slots fill lazily
    // from RenderChar, so a table holds references to the strings _charCache holds and adds
    // none of its own. Bounded like the caches above, in the same unit: at 128 slots a
    // table, MaxCellTables tables keep at most as many cells alive as _charCache may hold.
    private const int MaxCellTables = MaxCharEntries / 128;
    private static readonly ConcurrentDictionary<(uint props, IColor? fg, IColor? bg, ColorProfile profile), string?[]>
        _cellTables = new();
    private static int _cellTableCount;

    /// <summary>Tables in the cell table cache and the most it holds, for tests that pin the bound.</summary>
    internal static int CellTableCount => _cellTables.Count;
    internal const int MaxCellTablesForTests = MaxCellTables;

    /// <summary>Entries in the two style caches, for tests that pin the bound.</summary>
    internal static (int Ansi, int Char) CacheCounts => (_ansiCache.Count, _charCache.Count);

    // Bitmask constants for set properties
    private const uint FgBit        = 1 << 0;
    private const uint BgBit        = 1 << 1;
    private const uint BoldBit      = 1 << 2;
    private const uint ItalicBit    = 1 << 3;
    private const uint UnderlineBit = 1 << 4;
    private const uint StrikeBit    = 1 << 5;
    private const uint FaintBit     = 1 << 6;
    private const uint BlinkBit     = 1 << 7;
    private const uint ReverseBit   = 1 << 8;
    private const uint PaddingBit   = 1 << 9;
    private const uint MarginBit    = 1 << 10;
    private const uint WidthBit     = 1 << 11;
    private const uint HeightBit    = 1 << 12;
    private const uint AlignBit     = 1 << 13;
    private const uint BorderBit    = 1 << 14;
    private const uint BorderFgBit  = 1 << 15;
    private const uint BorderBgBit  = 1 << 16;
    private const uint BorderTopBit    = 1 << 17;
    private const uint BorderRightBit  = 1 << 18;
    private const uint BorderBottomBit = 1 << 19;
    private const uint BorderLeftBit   = 1 << 20;
    private const uint BoldValueBit    = 1 << 21;
    private const uint ItalicValueBit  = 1 << 22;
    private const uint UnderlineValueBit = 1 << 23;
    private const uint StrikeValueBit  = 1 << 24;
    private const uint FaintValueBit   = 1 << 25;
    private const uint BlinkValueBit   = 1 << 26;
    private const uint ReverseValueBit = 1 << 27;
    // The underline style (an UnderlineStyle value, 0-4) lives in the top bits so the struct
    // does not grow and equality, hashing and the caches see it as part of _props. Single is
    // 0, so a style that never names one has the same _props it had before styles existed.
    private const int UnderlineStyleShift = 28;
    private const uint UnderlineStyleMask = 0x7u << UnderlineStyleShift;
    // The last spare bit. Having it in _props keeps `_props == 0` meaning "nothing to draw"
    // for the fast paths, while the target itself lives in _link.
    private const uint LinkBit = 1u << 31;

    private readonly uint _props;
    private readonly IColor? _fg;
    private readonly IColor? _bg;
    private readonly IColor? _borderFg;
    private readonly IColor? _borderBg;
    private readonly BorderSpec _border;
    private readonly int _paddingTop, _paddingRight, _paddingBottom, _paddingLeft;
    private readonly int _marginTop, _marginRight, _marginBottom, _marginLeft;
    private readonly int _width, _height;
    private readonly HorizontalAlign _align;
    // The OSC 8 target, always a validated absolute URI; non-null exactly when LinkBit is set.
    private readonly string? _link;

    /// <summary>The empty style (no properties set). Fast path: Render returns text unchanged.</summary>
    public static readonly Style Default = default;

    private Style(
        uint props,
        IColor? fg = null, IColor? bg = null,
        IColor? borderFg = null, IColor? borderBg = null,
        BorderSpec border = default,
        int paddingTop = 0, int paddingRight = 0, int paddingBottom = 0, int paddingLeft = 0,
        int marginTop = 0, int marginRight = 0, int marginBottom = 0, int marginLeft = 0,
        int width = 0, int height = 0,
        HorizontalAlign align = HorizontalAlign.Left,
        string? link = null)
    {
        _link = link;
        _props = props;
        _fg = fg; _bg = bg;
        _borderFg = borderFg; _borderBg = borderBg;
        _border = border;
        _paddingTop = paddingTop; _paddingRight = paddingRight;
        _paddingBottom = paddingBottom; _paddingLeft = paddingLeft;
        _marginTop = marginTop; _marginRight = marginRight;
        _marginBottom = marginBottom; _marginLeft = marginLeft;
        _width = width; _height = height;
        _align = align;
    }

    // ── Color ────────────────────────────────────────────────────────
    /// <summary>Returns a new style with the foreground color set to <paramref name="color"/>.</summary>
    public Style Foreground(IColor color) => With(FgBit, fg: color);
    /// <summary>Returns a new style with the background color set to <paramref name="color"/>.</summary>
    public Style Background(IColor color) => With(BgBit, bg: color);

    // ── Text decoration ──────────────────────────────────────────────
    /// <summary>Returns a new style with bold enabled or disabled.</summary>
    public Style Bold(bool value = true) => With(BoldBit | (value ? BoldValueBit : 0), clearBits: value ? 0 : BoldValueBit);
    /// <summary>Returns a new style with italic enabled or disabled.</summary>
    public Style Italic(bool value = true) => With(ItalicBit | (value ? ItalicValueBit : 0), clearBits: value ? 0 : ItalicValueBit);
    /// <summary>Returns a new style with underline enabled or disabled.</summary>
    public Style Underline(bool value = true) => With(UnderlineBit | (value ? UnderlineValueBit : 0), clearBits: (value ? 0 : UnderlineValueBit) | UnderlineStyleMask);
    /// <summary>
    /// Returns a new style with underline enabled in <paramref name="style"/>. At
    /// <see cref="ColorProfile.Ansi"/> and below a plain underline is sent instead. A terminal
    /// with more colours but no support for the style may draw a plain underline or none, or
    /// ignore the whole sequence, which also carries the text's colours and other attributes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a defined value.</exception>
    public Style Underline(UnderlineStyle style)
    {
        if (!Enum.IsDefined(style)) throw new ArgumentOutOfRangeException(nameof(style), style, null);
        var bits = (uint)style << UnderlineStyleShift;
        return With(UnderlineBit | UnderlineValueBit | bits, clearBits: UnderlineStyleMask & ~bits);
    }
    /// <summary>Returns a new style with strikethrough enabled or disabled.</summary>
    public Style Strikethrough(bool value = true) => With(StrikeBit | (value ? StrikeValueBit : 0), clearBits: value ? 0 : StrikeValueBit);
    /// <summary>Returns a new style with faint (dim) intensity enabled or disabled.</summary>
    public Style Faint(bool value = true) => With(FaintBit | (value ? FaintValueBit : 0), clearBits: value ? 0 : FaintValueBit);
    /// <summary>Returns a new style with blinking enabled or disabled.</summary>
    public Style Blink(bool value = true) => With(BlinkBit | (value ? BlinkValueBit : 0), clearBits: value ? 0 : BlinkValueBit);
    /// <summary>Returns a new style with foreground/background colors swapped (reverse video) enabled or disabled.</summary>
    public Style Reverse(bool value = true) => With(ReverseBit | (value ? ReverseValueBit : 0), clearBits: value ? 0 : ReverseValueBit);

    // ── Hyperlink ────────────────────────────────────────────────────
    /// <summary>
    /// Returns a new style that makes the text a hyperlink to <paramref name="target"/>
    /// (OSC 8), which terminals that support it show as clickable. Terminals that do not
    /// ignore the sequence, so the text is drawn as usual and is just not a link.
    /// <para>
    /// The target is stored in its escaped absolute form (<see cref="Uri.AbsoluteUri"/>), so
    /// no part of it can reach the terminal as an escape sequence. It must be absolute, at most
    /// 2083 characters, and is not restricted to a scheme: the terminal decides what it will open.
    /// </para>
    /// </summary>
    /// <param name="target">An absolute URI, such as <c>https://example.com</c> or <c>file:///tmp/log.txt</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is relative or too long.</exception>
    public Style Link(Uri target) => WithLink(Hyperlink.Validate(target, nameof(target)));

    /// <summary>
    /// <see cref="Link(Uri)"/> for text. A target holding a control character (an escape, a
    /// BEL, a newline, a C1 control) is refused rather than escaped.
    /// </summary>
    /// <param name="target">An absolute URI.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is relative, is too long or contains a control character.
    /// </exception>
    public Style Link(string target) => WithLink(Hyperlink.Validate(target, nameof(target)));

    /// <summary>Returns a new style with the hyperlink cleared.</summary>
    public Style UnsetLink() => WithLink(null);

    /// <summary>The hyperlink target, as sent to the terminal, or <see langword="null"/> if none is set.</summary>
    public string? LinkTarget => _link;

    private Style WithLink(string? link) => new(
        link is null ? _props & ~LinkBit : _props | LinkBit,
        _fg, _bg, _borderFg, _borderBg, _border,
        _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
        _marginTop, _marginRight, _marginBottom, _marginLeft,
        _width, _height, _align, link);

    /// <summary>Whether this style carries a hyperlink; such a style does not use the cell tables.</summary>
    internal bool HasLink => _link is not null;

    // ── Spacing ──────────────────────────────────────────────────────
    /// <summary>Returns a new style with equal padding on all four sides.</summary>
    public Style Padding(int all) => Padding(all, all, all, all);
    /// <summary>Returns a new style with symmetric vertical and horizontal padding.</summary>
    public Style Padding(int vertical, int horizontal) => Padding(vertical, horizontal, vertical, horizontal);
    /// <summary>Returns a new style with independent padding on each side.</summary>
    public Style Padding(int top, int right, int bottom, int left) =>
        new(_props | PaddingBit, _fg, _bg, _borderFg, _borderBg, _border,
            top, right, bottom, left, _marginTop, _marginRight, _marginBottom, _marginLeft,
            _width, _height, _align, _link);

    /// <summary>Returns a new style with equal margin on all four sides.</summary>
    public Style Margin(int all) => Margin(all, all, all, all);
    /// <summary>Returns a new style with symmetric vertical and horizontal margin.</summary>
    public Style Margin(int vertical, int horizontal) => Margin(vertical, horizontal, vertical, horizontal);
    /// <summary>Returns a new style with independent margin on each side.</summary>
    public Style Margin(int top, int right, int bottom, int left) =>
        new(_props | MarginBit, _fg, _bg, _borderFg, _borderBg, _border,
            _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
            top, right, bottom, left, _width, _height, _align, _link);

    // ── Size ─────────────────────────────────────────────────────────
    /// <summary>Returns a new style with a fixed width in terminal columns.</summary>
    public Style Width(int columns) => new(_props | WidthBit, _fg, _bg, _borderFg, _borderBg, _border,
        _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
        _marginTop, _marginRight, _marginBottom, _marginLeft, columns, _height, _align, _link);

    /// <summary>Returns a new style with a fixed height in terminal rows.</summary>
    public Style Height(int rows) => new(_props | HeightBit, _fg, _bg, _borderFg, _borderBg, _border,
        _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
        _marginTop, _marginRight, _marginBottom, _marginLeft, _width, rows, _align, _link);

    // ── Alignment ────────────────────────────────────────────────────
    /// <summary>Returns a new style with horizontal text alignment set to <paramref name="align"/>.</summary>
    public Style Align(HorizontalAlign align) => new(_props | AlignBit, _fg, _bg, _borderFg, _borderBg, _border,
        _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
        _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, align, _link);

    // ── Borders ──────────────────────────────────────────────────────
    /// <summary>Returns a new style with all four border sides enabled using <paramref name="border"/> characters.</summary>
    public Style Border(BorderSpec border) => new(_props | BorderBit | BorderTopBit | BorderRightBit | BorderBottomBit | BorderLeftBit,
        _fg, _bg, _borderFg, _borderBg, border,
        _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
        _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);

    /// <summary>Returns a new style with the top border side enabled or disabled.</summary>
    public Style BorderTop(bool enabled = true) => enabled
        ? new(_props | BorderBit | BorderTopBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link)
        : new(_props & ~BorderTopBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);

    /// <summary>Returns a new style with the right border side enabled or disabled.</summary>
    public Style BorderRight(bool enabled = true) => enabled
        ? new(_props | BorderBit | BorderRightBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link)
        : new(_props & ~BorderRightBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);

    /// <summary>Returns a new style with the bottom border side enabled or disabled.</summary>
    public Style BorderBottom(bool enabled = true) => enabled
        ? new(_props | BorderBit | BorderBottomBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link)
        : new(_props & ~BorderBottomBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);

    /// <summary>Returns a new style with the left border side enabled or disabled.</summary>
    public Style BorderLeft(bool enabled = true) => enabled
        ? new(_props | BorderBit | BorderLeftBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link)
        : new(_props & ~BorderLeftBit, _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);

    /// <summary>Returns a new style with the border foreground color set to <paramref name="color"/>.</summary>
    public Style BorderForeground(IColor color) => With(BorderFgBit, borderFg: color);
    /// <summary>Returns a new style with the border background color set to <paramref name="color"/>.</summary>
    public Style BorderBackground(IColor color) => With(BorderBgBit, borderBg: color);

    // ── Unset ────────────────────────────────────────────────────────
    /// <summary>Returns a new style with the foreground color property cleared.</summary>
    public Style UnsetForeground() => new(_props & ~FgBit, null, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);
    /// <summary>Returns a new style with the background color property cleared.</summary>
    public Style UnsetBackground() => new(_props & ~BgBit, _fg, null, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);
    /// <summary>Returns a new style with the bold property cleared.</summary>
    public Style UnsetBold() => new(_props & ~(BoldBit | BoldValueBit), _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);
    /// <summary>Returns a new style with the italic property cleared.</summary>
    public Style UnsetItalic() => new(_props & ~(ItalicBit | ItalicValueBit), _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);
    /// <summary>Returns a new style with the underline property cleared.</summary>
    public Style UnsetUnderline() => new(_props & ~(UnderlineBit | UnderlineValueBit | UnderlineStyleMask), _fg, _bg, _borderFg, _borderBg, _border, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);
    /// <summary>Returns a new style with all border properties (sides, colors, spec) cleared.</summary>
    public Style UnsetBorder() => new(_props & ~(BorderBit | BorderTopBit | BorderRightBit | BorderBottomBit | BorderLeftBit | BorderFgBit | BorderBgBit), _fg, _bg, null, null, default, _paddingTop, _paddingRight, _paddingBottom, _paddingLeft, _marginTop, _marginRight, _marginBottom, _marginLeft, _width, _height, _align, _link);

    // ── Inheritance ──────────────────────────────────────────────────
    /// <summary>
    /// Copy properties from parent that are set in parent but not yet set in this.
    /// Margins and padding are NOT inherited (they are local properties).
    /// </summary>
    public Style Inherit(Style parent)
    {
        if (parent._props == 0) return this;

        var result = this;
        // Inherit each property only if not already set in this style
        if ((_props & FgBit) == 0 && (parent._props & FgBit) != 0) result = result.Foreground(parent._fg!);
        if ((_props & BgBit) == 0 && (parent._props & BgBit) != 0) result = result.Background(parent._bg!);
        if ((_props & BoldBit) == 0 && (parent._props & BoldBit) != 0) result = result.Bold((parent._props & BoldValueBit) != 0);
        if ((_props & ItalicBit) == 0 && (parent._props & ItalicBit) != 0) result = result.Italic((parent._props & ItalicValueBit) != 0);
        if ((_props & UnderlineBit) == 0 && (parent._props & UnderlineBit) != 0) result = (parent._props & UnderlineValueBit) != 0
            ? result.Underline((UnderlineStyle)((parent._props & UnderlineStyleMask) >> UnderlineStyleShift))
            : result.Underline(false);
        if ((_props & StrikeBit) == 0 && (parent._props & StrikeBit) != 0) result = result.Strikethrough((parent._props & StrikeValueBit) != 0);
        if ((_props & FaintBit) == 0 && (parent._props & FaintBit) != 0) result = result.Faint((parent._props & FaintValueBit) != 0);
        if ((_props & BlinkBit) == 0 && (parent._props & BlinkBit) != 0) result = result.Blink((parent._props & BlinkValueBit) != 0);
        if ((_props & ReverseBit) == 0 && (parent._props & ReverseBit) != 0) result = result.Reverse((parent._props & ReverseValueBit) != 0);
        if ((_props & BorderBit) == 0 && (parent._props & BorderBit) != 0) result = result.Border(parent._border);
        if ((_props & BorderFgBit) == 0 && (parent._props & BorderFgBit) != 0) result = result.BorderForeground(parent._borderFg!);
        if ((_props & BorderBgBit) == 0 && (parent._props & BorderBgBit) != 0) result = result.BorderBackground(parent._borderBg!);
        if ((_props & AlignBit) == 0 && (parent._props & AlignBit) != 0) result = result.Align(parent._align);
        if ((_props & LinkBit) == 0 && parent._link is not null) result = result.WithLink(parent._link);
        return result;
    }

    // ── Rendering ────────────────────────────────────────────────────
    /// <summary>
    /// Apply all set style properties to text and return the styled ANSI string.
    /// If no properties are set (_props == 0), returns text unchanged (fast path).
    /// ANSI open/close sequences are cached per (props, fg, bg, profile) — computed once.
    /// </summary>
    public string Render(string text, ColorProfile colorProfile = ColorProfile.TrueColor)
    {
        if (_props == 0) return text;

        // Apply text transformations (padding, width, height) first
        var processedText = ApplyPadding(text);
        if ((_props & WidthBit) != 0)
            processedText = ApplyWidth(processedText, _width, _align);
        if ((_props & HeightBit) != 0)
            processedText = ApplyHeight(processedText, _height);

        // Look up or compute cached ANSI open/close sequences
        var (open, close) = GetCachedAnsiSequences(colorProfile);
        var styled = open.Length == 0 ? processedText : string.Concat(open, processedText, close);
        return _link is null ? styled : string.Concat(Hyperlink.OpenPrefix, _link, Hyperlink.Terminator, styled, Hyperlink.Close);
    }

    /// <summary>
    /// Render a single char to a styled cell string.
    /// Hot path: result cached per (style, profile, char) — zero alloc on hit.
    /// Bypasses padding/width/height transforms (single-char cell has none).
    /// </summary>
    public string RenderChar(char ch, ColorProfile colorProfile = ColorProfile.TrueColor)
    {
        if (_link is not null) return Hyperlink.Wrap(_link, WithLink(null).RenderChar(ch, colorProfile));
        if (_props == 0) return ch <= 127 ? _asciiStrings[ch] : ch.ToString();

        var key = (_props, _fg, _bg, colorProfile, ch);

        if (_charCache.TryGetValue(key, out var cached)) return cached;

        var (open, close) = GetCachedAnsiSequences(colorProfile);
        var result = open.Length == 0
            ? (ch <= 127 ? _asciiStrings[ch] : ch.ToString())
            : string.Concat(open, ch <= 127 ? _asciiStrings[ch] : ch.ToString(), close);

        AddBounded(_charCache, ref _charCount, MaxCharEntries, key, result);
        return result;
    }

    /// <summary>
    /// The cells of this style for the 128 ASCII characters, indexed by character; a slot is
    /// null until <see cref="RenderChar"/> fills it. One lookup serves a whole string.
    /// Slots are references written whole, so racing threads store the same string.
    /// </summary>
    internal string?[] AsciiCells(ColorProfile colorProfile)
    {
        // The tables are keyed without the link, so a linked style must not come here.
        System.Diagnostics.Debug.Assert(_link is null, "A linked style has no cell table.");
        if (_props == 0) return _asciiStrings;

        var key = (_props, _fg, _bg, colorProfile);
        if (_cellTables.TryGetValue(key, out var table)) return table;

        table = new string?[128];
        AddBounded(_cellTables, ref _cellTableCount, MaxCellTables, key, table);
        return table;
    }

    /// <summary>
    /// Wrap one cell's text — a grapheme cluster — in this style's colours and
    /// attributes, without <see cref="Render"/>'s padding, width and height transforms.
    /// Those shape a whole block of text; applied to a single cell they would pad every
    /// glyph on its own.
    /// </summary>
    internal string RenderCell(string cell, ColorProfile colorProfile)
    {
        if (_link is not null) return Hyperlink.Wrap(_link, WithLink(null).RenderCell(cell, colorProfile));
        if (_props == 0) return cell;
        var (open, close) = GetCachedAnsiSequences(colorProfile);
        return open.Length == 0 ? cell : string.Concat(open, cell, close);
    }

    // Pre-interned single-char strings for ASCII 0-127. Avoids alloc for unstyled cells.
    private static readonly string[] _asciiStrings = Enumerable.Range(0, 128)
        .Select(i => ((char)i).ToString())
        .ToArray();

    /// <summary>
    /// Return cached (open, close) ANSI escape sequences for this style + profile.
    /// Computed once and stored in a static dictionary — no StringBuilder per call.
    /// </summary>
    private (string open, string close) GetCachedAnsiSequences(ColorProfile colorProfile)
    {
        var key = (_props, _fg, _bg, colorProfile);

        if (_ansiCache.TryGetValue(key, out var cached)) return cached;

        // Copy fields needed by ComputeAnsiSequences out to locals — structs can't
        // capture 'this' inside lambdas, so we compute directly here.
        var result = ComputeAnsiSequences(colorProfile);
        AddBounded(_ansiCache, ref _ansiCount, MaxAnsiEntries, key, result);
        return result;
    }

    private (string open, string close) ComputeAnsiSequences(ColorProfile colorProfile)
    {
        // Collect SGR codes — use a fixed-size array (max 9 codes)
        var codesBuf = new string[9];
        int count = 0;

        if (colorProfile != ColorProfile.NoColor)
        {
            if ((_props & FgBit) != 0 && _fg is not null)
            {
                var seq = _fg.ToAnsiSequence(true, colorProfile);
                if (seq.Length > 0) codesBuf[count++] = seq;
            }
            if ((_props & BgBit) != 0 && _bg is not null)
            {
                var seq = _bg.ToAnsiSequence(false, colorProfile);
                if (seq.Length > 0) codesBuf[count++] = seq;
            }
        }

        if ((_props & BoldBit) != 0 && (_props & BoldValueBit) != 0) codesBuf[count++] = "1";
        if ((_props & FaintBit) != 0 && (_props & FaintValueBit) != 0) codesBuf[count++] = "2";
        if ((_props & ItalicBit) != 0 && (_props & ItalicValueBit) != 0) codesBuf[count++] = "3";
        if ((_props & UnderlineBit) != 0 && (_props & UnderlineValueBit) != 0)
            codesBuf[count++] = UnderlineCode((UnderlineStyle)((_props & UnderlineStyleMask) >> UnderlineStyleShift), colorProfile);
        if ((_props & BlinkBit) != 0 && (_props & BlinkValueBit) != 0) codesBuf[count++] = "5";
        if ((_props & ReverseBit) != 0 && (_props & ReverseValueBit) != 0) codesBuf[count++] = "7";
        if ((_props & StrikeBit) != 0 && (_props & StrikeValueBit) != 0) codesBuf[count++] = "9";

        if (count == 0) return (string.Empty, string.Empty);

        var sb = new StringBuilder(32);
        sb.Append("\x1b[");
        sb.Append(codesBuf[0]);
        for (int i = 1; i < count; i++) { sb.Append(';'); sb.Append(codesBuf[i]); }
        sb.Append('m');
        return (sb.ToString(), "\x1b[0m");
    }

    // The colon form (4:n) is for terminals that can tell it from a plain 4. Below 256
    // colours the terminal is old enough that it may read "4:3" as a different code, so it
    // gets the plain underline it has always had.
    private static string UnderlineCode(UnderlineStyle style, ColorProfile profile) =>
        profile < ColorProfile.Ansi256 ? "4" : style switch
        {
            UnderlineStyle.Double => "4:2",
            UnderlineStyle.Curly => "4:3",
            UnderlineStyle.Dotted => "4:4",
            UnderlineStyle.Dashed => "4:5",
            _ => "4",
        };

    // ── Adaptive colours ──────────────────────────────────────────────
    /// <summary>Whether any colour of this style depends on the terminal background.</summary>
    internal bool HasAdaptiveColors =>
        (_props & (FgBit | BgBit | BorderFgBit | BorderBgBit)) != 0
        && (_fg is AdaptiveColor || _bg is AdaptiveColor || _borderFg is AdaptiveColor || _borderBg is AdaptiveColor);

    /// <summary>
    /// This style with each <see cref="AdaptiveColor"/> replaced by the one that suits the
    /// background (<see cref="AdaptiveColor.Resolve"/>), so the caches and cell tables below
    /// only ever see concrete colours.
    /// </summary>
    internal Style Resolve(bool? hasDarkBackground)
    {
        if (!HasAdaptiveColors) return this;
        static IColor? Pick(IColor? c, bool? dark) => c is AdaptiveColor a ? a.Resolve(dark) : c;
        return new(_props, Pick(_fg, hasDarkBackground), Pick(_bg, hasDarkBackground),
            Pick(_borderFg, hasDarkBackground), Pick(_borderBg, hasDarkBackground), _border,
            _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
            _marginTop, _marginRight, _marginBottom, _marginLeft,
            _width, _height, _align, _link);
    }

    // ── Expose accessors needed by border rendering ───────────────────
    /// <summary>True when no property is set.</summary>
    internal bool IsEmpty => _props == 0;
    internal bool HasBorder => (_props & BorderBit) != 0;
    internal bool HasBorderTop => (_props & BorderTopBit) != 0;
    internal bool HasBorderRight => (_props & BorderRightBit) != 0;
    internal bool HasBorderBottom => (_props & BorderBottomBit) != 0;
    internal bool HasBorderLeft => (_props & BorderLeftBit) != 0;
    internal BorderSpec BorderChars => _border;
    internal IColor? BorderFg => _borderFg;
    internal IColor? BorderBg => _borderBg;
    internal bool HasPadding  => (_props & PaddingBit) != 0;
    internal int PaddingTop    => _paddingTop;
    internal int PaddingRight  => _paddingRight;
    internal int PaddingBottom => _paddingBottom;
    internal int PaddingLeft   => _paddingLeft;
    internal bool HasMargin   => (_props & MarginBit) != 0;
    internal int MarginTop    => _marginTop;
    internal int MarginRight  => _marginRight;
    internal int MarginBottom => _marginBottom;
    internal int MarginLeft   => _marginLeft;

    // ── Public colour read-backs ──────────────────────────────────────────────
    // Used by ThemeExtensions and application code to read colours back out of a
    // Style without needing access to internal fields.

    /// <summary>Foreground colour set on this style, or <see langword="null"/> if not set.</summary>
    public IColor? Fg => (_props & FgBit) != 0 ? _fg : null;

    /// <summary>Background colour set on this style, or <see langword="null"/> if not set.</summary>
    public IColor? Bg => (_props & BgBit) != 0 ? _bg : null;

    /// <summary>Border foreground colour set on this style, or <see langword="null"/> if not set.</summary>
    public IColor? BorderColor => (_props & BorderFgBit) != 0 ? _borderFg : null;

    // ── Public attribute read-backs ───────────────────────────────────────────
    // What the style draws, for a test or an app that checks a highlight without parsing
    // SGR codes. Each reads false both when the attribute is unset and when it is switched
    // off (Bold(false)): the two draw the same, and differ only in what Inherit takes from
    // a parent.

    /// <summary>True when the style draws bold text (<see cref="Bold"/>).</summary>
    public bool IsBold => (_props & BoldValueBit) != 0;

    /// <summary>True when the style draws faint (dim) text (<see cref="Faint"/>).</summary>
    public bool IsFaint => (_props & FaintValueBit) != 0;

    /// <summary>True when the style draws italic text (<see cref="Italic"/>).</summary>
    public bool IsItalic => (_props & ItalicValueBit) != 0;

    /// <summary>
    /// True when the style draws an underline of any kind (<see cref="Underline(bool)"/>,
    /// <see cref="Underline(UnderlineStyle)"/>); <see cref="UnderlineKind"/> says which.
    /// </summary>
    public bool IsUnderline => (_props & UnderlineValueBit) != 0;

    /// <summary>
    /// The kind of underline the style draws, or <see langword="null"/> when it draws none.
    /// A plain <see cref="Underline(bool)"/> reads <see cref="UnderlineStyle.Single"/>.
    /// </summary>
    public UnderlineStyle? UnderlineKind => IsUnderline
        ? (UnderlineStyle)((_props & UnderlineStyleMask) >> UnderlineStyleShift)
        : null;

    /// <summary>True when the style draws struck-through text (<see cref="Strikethrough"/>).</summary>
    public bool IsStrikethrough => (_props & StrikeValueBit) != 0;

    /// <summary>True when the style draws blinking text (<see cref="Blink"/>).</summary>
    public bool IsBlink => (_props & BlinkValueBit) != 0;

    /// <summary>True when the style draws reverse video (<see cref="Reverse"/>).</summary>
    public bool IsReverse => (_props & ReverseValueBit) != 0;

    // ── IEquatable ───────────────────────────────────────────────────
    /// <summary>Returns true if this style is value-equal to <paramref name="other"/>.</summary>
    public bool Equals(Style other) => _props == other._props &&
        Equals(_fg, other._fg) && Equals(_bg, other._bg) &&
        Equals(_borderFg, other._borderFg) && Equals(_borderBg, other._borderBg) &&
        _border == other._border &&
        _paddingTop == other._paddingTop && _paddingRight == other._paddingRight &&
        _paddingBottom == other._paddingBottom && _paddingLeft == other._paddingLeft &&
        _marginTop == other._marginTop && _marginRight == other._marginRight &&
        _marginBottom == other._marginBottom && _marginLeft == other._marginLeft &&
        _width == other._width && _height == other._height && _align == other._align &&
        string.Equals(_link, other._link, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Style s && Equals(s);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_props, _fg, _bg, _width, _height);
    /// <summary>Returns true if <paramref name="left"/> and <paramref name="right"/> are value-equal.</summary>
    public static bool operator ==(Style left, Style right) => left.Equals(right);
    /// <summary>Returns true if <paramref name="left"/> and <paramref name="right"/> differ.</summary>
    public static bool operator !=(Style left, Style right) => !left.Equals(right);

    // ── Helpers ───────────────────────────────────────────────────────
    private Style With(uint setBits, uint clearBits = 0,
        IColor? fg = null, IColor? bg = null,
        IColor? borderFg = null, IColor? borderBg = null) =>
        new((_props | setBits) & ~clearBits,
            fg ?? _fg, bg ?? _bg,
            borderFg ?? _borderFg, borderBg ?? _borderBg, _border,
            _paddingTop, _paddingRight, _paddingBottom, _paddingLeft,
            _marginTop, _marginRight, _marginBottom, _marginLeft,
            _width, _height, _align, _link);

    private string ApplyPadding(string text)
    {
        if ((_props & PaddingBit) == 0) return text;
        var lines = text.Split('\n');
        var padded = new List<string>(lines.Length + _paddingTop + _paddingBottom);

        var hPad = new string(' ', _paddingLeft);
        var hPadRight = new string(' ', _paddingRight);

        for (var i = 0; i < _paddingTop; i++) padded.Add("");
        foreach (var line in lines) padded.Add(hPad + line + hPadRight);
        for (var i = 0; i < _paddingBottom; i++) padded.Add("");

        return string.Join('\n', padded);
    }

    private static string ApplyWidth(string text, int width, HorizontalAlign align)
    {
        var lines = text.Split('\n');
        var result = new string[lines.Length];
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length > width) result[i] = line[..width];
            else
            {
                var pad = width - line.Length;
                result[i] = align switch
                {
                    HorizontalAlign.Center => new string(' ', pad / 2) + line + new string(' ', pad - pad / 2),
                    HorizontalAlign.Right  => new string(' ', pad) + line,
                    _                      => line + new string(' ', pad)
                };
            }
        }
        return string.Join('\n', result);
    }

    private static string ApplyHeight(string text, int height)
    {
        var lines = text.Split('\n').ToList();
        while (lines.Count < height) lines.Add("");
        if (lines.Count > height) lines = lines[..height];
        return string.Join('\n', lines);
    }
}

/// <summary>How an underline is drawn, set with <see cref="Style.Underline(UnderlineStyle)"/>.</summary>
public enum UnderlineStyle
{
    /// <summary>A plain line (SGR 4), the default.</summary>
    Single,
    /// <summary>Two lines (SGR 4:2).</summary>
    Double,
    /// <summary>A wavy line, as editors use for errors (SGR 4:3).</summary>
    Curly,
    /// <summary>A dotted line (SGR 4:4).</summary>
    Dotted,
    /// <summary>A dashed line (SGR 4:5).</summary>
    Dashed
}

/// <summary>Horizontal text alignment options used by <see cref="Style.Align"/>.</summary>
public enum HorizontalAlign
{
    /// <summary>Align text to the left edge (default).</summary>
    Left,
    /// <summary>Center text within the available width.</summary>
    Center,
    /// <summary>Align text to the right edge.</summary>
    Right
}
