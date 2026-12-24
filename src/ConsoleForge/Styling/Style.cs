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

    // Per-char styled cell cache, for RenderChar: keyed by (props, fg, bg, profile, char).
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
    // What Inherit takes from the parts in Box. Padding, margin and size stay with the style they were set on.
    private const uint InheritedBoxBits = BorderBit | BorderFgBit | BorderBgBit | AlignBit;
    private const uint BorderSideBits   = BorderTopBit | BorderRightBit | BorderBottomBit | BorderLeftBit;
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
    // The OSC 8 target, always a validated absolute URI; non-null exactly when LinkBit is set.
    private readonly string? _link;
    // Null when the style sets none of the parts kept in it.
    private readonly Box? _box;

    /// <summary>The parts that shape a block rather than a cell.</summary>
    private readonly record struct BoxParts(
        IColor? BorderFg, IColor? BorderBg, BorderSpec Border,
        int PaddingTop, int PaddingRight, int PaddingBottom, int PaddingLeft,
        int MarginTop, int MarginRight, int MarginBottom, int MarginLeft,
        int Width, int Height, HorizontalAlign Align);

    /// <summary>
    /// <see cref="BoxParts"/> behind one reference. A Style is passed and copied by value for every write, and most set none
    /// of these: in line they made it 192 bytes instead of 40.
    /// </summary>
    private sealed class Box(in BoxParts parts)
    {
        public readonly BoxParts Parts = parts;

        // The box Inherit made last from this one. A widget's border takes the theme's border colour on every frame, always
        // from the same parent, and would otherwise allocate a box for it each time. Two threads that inherit at once may
        // each make an equal box and one is forgotten; the record is immutable and written as one reference, so neither
        // sees half of the other's.
        private Merge? _lastMerge;
        private sealed record Merge(Box Parent, uint Taken, Box Result);

        /// <summary>This box with the parts <paramref name="taken"/> names, some of <see cref="InheritedBoxBits"/>, from <paramref name="parent"/>.</summary>
        public Box With(Box parent, uint taken)
        {
            if (_lastMerge is { } last && ReferenceEquals(last.Parent, parent) && last.Taken == taken) return last.Result;

            var result = new Box(Parts with
            {
                Border   = (taken & BorderBit)   != 0 ? parent.Parts.Border   : Parts.Border,
                BorderFg = (taken & BorderFgBit) != 0 ? parent.Parts.BorderFg : Parts.BorderFg,
                BorderBg = (taken & BorderBgBit) != 0 ? parent.Parts.BorderBg : Parts.BorderBg,
                Align    = (taken & AlignBit)    != 0 ? parent.Parts.Align    : Parts.Align,
            });
            _lastMerge = new Merge(parent, taken, result);
            return result;
        }

        private Box? _inheritable;

        /// <summary>
        /// What a style with no box of its own takes from this one: all that is inherited, and nothing else. Kept here, not in
        /// <see cref="_lastMerge"/>, as such a child has no box to remember it in.
        /// </summary>
        public Box Inheritable => _inheritable ??= new Box(default(BoxParts) with
        {
            Border = Parts.Border, BorderFg = Parts.BorderFg, BorderBg = Parts.BorderBg, Align = Parts.Align,
        });
    }

    private static readonly Box NoBox = new(default);
    private ref readonly BoxParts Parts => ref (_box ?? NoBox).Parts;

    /// <summary>The empty style (no properties set). Fast path: Render returns text unchanged.</summary>
    public static readonly Style Default = default;

    private Style(uint props, IColor? fg, IColor? bg, Box? box, string? link)
    {
        _props = props;
        _fg = fg; _bg = bg;
        _box = box;
        _link = link;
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
        _fg, _bg, _box, link);

    // ── Spacing ──────────────────────────────────────────────────────
    /// <summary>Returns a new style with equal padding on all four sides.</summary>
    public Style Padding(int all) => Padding(all, all, all, all);
    /// <summary>Returns a new style with symmetric vertical and horizontal padding.</summary>
    public Style Padding(int vertical, int horizontal) => Padding(vertical, horizontal, vertical, horizontal);
    /// <summary>Returns a new style with independent padding on each side.</summary>
    public Style Padding(int top, int right, int bottom, int left) =>
        WithBox(PaddingBit, Parts with { PaddingTop = top, PaddingRight = right, PaddingBottom = bottom, PaddingLeft = left });

    /// <summary>Returns a new style with equal margin on all four sides.</summary>
    public Style Margin(int all) => Margin(all, all, all, all);
    /// <summary>Returns a new style with symmetric vertical and horizontal margin.</summary>
    public Style Margin(int vertical, int horizontal) => Margin(vertical, horizontal, vertical, horizontal);
    /// <summary>Returns a new style with independent margin on each side.</summary>
    public Style Margin(int top, int right, int bottom, int left) =>
        WithBox(MarginBit, Parts with { MarginTop = top, MarginRight = right, MarginBottom = bottom, MarginLeft = left });

    // ── Size ─────────────────────────────────────────────────────────
    /// <summary>Returns a new style with a fixed width in terminal columns.</summary>
    public Style Width(int columns) => WithBox(WidthBit, Parts with { Width = columns });

    /// <summary>Returns a new style with a fixed height in terminal rows.</summary>
    public Style Height(int rows) => WithBox(HeightBit, Parts with { Height = rows });

    // ── Alignment ────────────────────────────────────────────────────
    /// <summary>Returns a new style with horizontal text alignment set to <paramref name="align"/>.</summary>
    public Style Align(HorizontalAlign align) => WithBox(AlignBit, Parts with { Align = align });

    // ── Borders ──────────────────────────────────────────────────────
    /// <summary>Returns a new style with all four border sides enabled using <paramref name="border"/> characters.</summary>
    public Style Border(BorderSpec border) => WithBox(BorderBit | BorderSideBits, Parts with { Border = border });

    /// <summary>Returns a new style with the top border side enabled or disabled.</summary>
    public Style BorderTop(bool enabled = true) => WithSide(BorderTopBit, enabled);

    /// <summary>Returns a new style with the right border side enabled or disabled.</summary>
    public Style BorderRight(bool enabled = true) => WithSide(BorderRightBit, enabled);

    /// <summary>Returns a new style with the bottom border side enabled or disabled.</summary>
    public Style BorderBottom(bool enabled = true) => WithSide(BorderBottomBit, enabled);

    /// <summary>Returns a new style with the left border side enabled or disabled.</summary>
    public Style BorderLeft(bool enabled = true) => WithSide(BorderLeftBit, enabled);

    /// <summary>Returns a new style with the border foreground color set to <paramref name="color"/>.</summary>
    public Style BorderForeground(IColor color) => WithBox(BorderFgBit, Parts with { BorderFg = color ?? Parts.BorderFg });
    /// <summary>Returns a new style with the border background color set to <paramref name="color"/>.</summary>
    public Style BorderBackground(IColor color) => WithBox(BorderBgBit, Parts with { BorderBg = color ?? Parts.BorderBg });

    // ── Unset ────────────────────────────────────────────────────────
    /// <summary>Returns a new style with the foreground color property cleared.</summary>
    public Style UnsetForeground() => new(_props & ~FgBit, null, _bg, _box, _link);
    /// <summary>Returns a new style with the background color property cleared.</summary>
    public Style UnsetBackground() => new(_props & ~BgBit, _fg, null, _box, _link);
    /// <summary>Returns a new style with the bold property cleared.</summary>
    public Style UnsetBold() => new(_props & ~(BoldBit | BoldValueBit), _fg, _bg, _box, _link);
    /// <summary>Returns a new style with the italic property cleared.</summary>
    public Style UnsetItalic() => new(_props & ~(ItalicBit | ItalicValueBit), _fg, _bg, _box, _link);
    /// <summary>Returns a new style with the underline property cleared.</summary>
    public Style UnsetUnderline() => new(_props & ~(UnderlineBit | UnderlineValueBit | UnderlineStyleMask), _fg, _bg, _box, _link);
    /// <summary>Returns a new style with all border properties (sides, colors, spec) cleared.</summary>
    public Style UnsetBorder() => new(
        _props & ~(BorderBit | BorderSideBits | BorderFgBit | BorderBgBit), _fg, _bg,
        _box is null ? null : new Box(Parts with { BorderFg = null, BorderBg = null, Border = default }), _link);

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
        uint taken = parent._props & ~_props & InheritedBoxBits;
        if (taken != 0)
        {
            var box = _box;
            // A border made of sides alone has no box, and nothing in it to take.
            if (parent._box is { } from)
                box = _box is not null ? _box.With(from, taken)
                    : (_props & InheritedBoxBits) == 0 ? from.Inheritable
                    : new Box(default).With(from, taken); // sides alone, on this style's side: rare, and it keeps its empty spec
            // Inheriting a border switches on all its sides, whichever the parent has.
            if ((taken & BorderBit) != 0) taken |= BorderSideBits;
            result = new(result._props | taken, result._fg, result._bg, box, result._link);
        }
        if ((_props & LinkBit) == 0 && parent._link is not null) result = result.WithLink(parent._link);
        return result;
    }

    /// <summary>
    /// The border <see cref="Inherit"/> with <paramref name="parent"/> would give, its characters null when neither has one,
    /// without making that style: for a style built anew in each view it is two objects, thrown away once they are read.
    /// </summary>
    internal (BorderSpec? Chars, IColor? Fg, IColor? Bg) InheritBorder(in Style parent) => (
        HasBorder ? BorderChars : parent.HasBorder ? parent.BorderChars : null,
        (_props & BorderFgBit) != 0 ? BorderFg : parent.BorderFg,
        (_props & BorderBgBit) != 0 ? BorderBg : parent.BorderBg);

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
            processedText = ApplyWidth(processedText, Parts.Width, Parts.Align);
        if ((_props & HeightBit) != 0)
            processedText = ApplyHeight(processedText, Parts.Height);

        // Look up or compute cached ANSI open/close sequences
        var (open, close) = GetCachedAnsiSequences(colorProfile);
        var styled = open.Length == 0 ? processedText : string.Concat(open, processedText, close);
        return _link is null ? styled : string.Concat(Hyperlink.OpenPrefix, _link, Hyperlink.Terminator, styled, Hyperlink.Close);
    }

    /// <summary>
    /// Render a single char to a styled cell string.
    /// The result is cached per (style, profile, char) — zero alloc on hit.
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

    /// <summary>All that a cell drawn in this style depends on, the glyph apart.</summary>
    internal (uint Props, IColor? Fg, IColor? Bg, string? Link) CellKey => (_props, _fg, _bg, _link);

    /// <summary>The SGR sequence that opens this style; empty for one that draws nothing special.</summary>
    internal string OpeningSequence(ColorProfile colorProfile) => _props == 0 ? "" : GetCachedAnsiSequences(colorProfile).open;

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
        && (_fg is AdaptiveColor || _bg is AdaptiveColor || Parts.BorderFg is AdaptiveColor || Parts.BorderBg is AdaptiveColor);

    /// <summary>
    /// This style with each <see cref="AdaptiveColor"/> replaced by the one that suits the
    /// background (<see cref="AdaptiveColor.Resolve"/>), so the caches only ever see
    /// concrete colours.
    /// </summary>
    internal Style Resolve(bool? hasDarkBackground)
    {
        if (!HasAdaptiveColors) return this;
        static IColor? Pick(IColor? c, bool? dark) => c is AdaptiveColor a ? a.Resolve(dark) : c;
        var box = _box;
        if (box is { Parts: { BorderFg: AdaptiveColor } or { BorderBg: AdaptiveColor } })
            box = new Box(box.Parts with
            {
                BorderFg = Pick(box.Parts.BorderFg, hasDarkBackground),
                BorderBg = Pick(box.Parts.BorderBg, hasDarkBackground),
            });
        return new(_props, Pick(_fg, hasDarkBackground), Pick(_bg, hasDarkBackground), box, _link);
    }

    // ── Expose accessors needed by border rendering ───────────────────
    /// <summary>True when no property is set.</summary>
    internal bool IsEmpty => _props == 0;
    internal bool HasBorder => (_props & BorderBit) != 0;
    internal bool HasBorderTop => (_props & BorderTopBit) != 0;
    internal bool HasBorderRight => (_props & BorderRightBit) != 0;
    internal bool HasBorderBottom => (_props & BorderBottomBit) != 0;
    internal bool HasBorderLeft => (_props & BorderLeftBit) != 0;
    internal BorderSpec BorderChars => Parts.Border;
    internal IColor? BorderFg => Parts.BorderFg;
    internal IColor? BorderBg => Parts.BorderBg;
    internal bool HasPadding  => (_props & PaddingBit) != 0;
    internal int PaddingTop    => Parts.PaddingTop;
    internal int PaddingRight  => Parts.PaddingRight;
    internal int PaddingBottom => Parts.PaddingBottom;
    internal int PaddingLeft   => Parts.PaddingLeft;
    internal bool HasMargin   => (_props & MarginBit) != 0;
    internal int MarginTop    => Parts.MarginTop;
    internal int MarginRight  => Parts.MarginRight;
    internal int MarginBottom => Parts.MarginBottom;
    internal int MarginLeft   => Parts.MarginLeft;

    // ── Public colour read-backs ──────────────────────────────────────────────
    // Used by ThemeExtensions and application code to read colours back out of a
    // Style without needing access to internal fields.

    /// <summary>Foreground colour set on this style, or <see langword="null"/> if not set.</summary>
    public IColor? Fg => (_props & FgBit) != 0 ? _fg : null;

    /// <summary>Background colour set on this style, or <see langword="null"/> if not set.</summary>
    public IColor? Bg => (_props & BgBit) != 0 ? _bg : null;

    /// <summary>Border foreground colour set on this style, or <see langword="null"/> if not set.</summary>
    public IColor? BorderColor => (_props & BorderFgBit) != 0 ? Parts.BorderFg : null;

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
        (ReferenceEquals(_box, other._box) || Parts.Equals(other.Parts)) &&
        string.Equals(_link, other._link, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Style s && Equals(s);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_props, _fg, _bg, Parts.Width, Parts.Height);
    /// <summary>Returns true if <paramref name="left"/> and <paramref name="right"/> are value-equal.</summary>
    public static bool operator ==(Style left, Style right) => left.Equals(right);
    /// <summary>Returns true if <paramref name="left"/> and <paramref name="right"/> differ.</summary>
    public static bool operator !=(Style left, Style right) => !left.Equals(right);

    // ── Helpers ───────────────────────────────────────────────────────
    private Style With(uint setBits, uint clearBits = 0, IColor? fg = null, IColor? bg = null) =>
        new((_props | setBits) & ~clearBits, fg ?? _fg, bg ?? _bg, _box, _link);

    private Style WithBox(uint setBits, in BoxParts parts) => new(_props | setBits, _fg, _bg, new Box(parts), _link);

    // Switching a side on makes a border of it; switching one off leaves the rest as it is.
    private Style WithSide(uint side, bool enabled) =>
        new(enabled ? _props | BorderBit | side : _props & ~side, _fg, _bg, _box, _link);

    private string ApplyPadding(string text)
    {
        if ((_props & PaddingBit) == 0) return text;
        var lines = text.Split('\n');
        var padded = new List<string>(lines.Length + Parts.PaddingTop + Parts.PaddingBottom);

        var hPad = new string(' ', Parts.PaddingLeft);
        var hPadRight = new string(' ', Parts.PaddingRight);

        for (var i = 0; i < Parts.PaddingTop; i++) padded.Add("");
        foreach (var line in lines) padded.Add(hPad + line + hPadRight);
        for (var i = 0; i < Parts.PaddingBottom; i++) padded.Add("");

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
