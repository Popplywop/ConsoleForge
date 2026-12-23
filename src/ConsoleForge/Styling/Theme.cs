using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace ConsoleForge.Styling;

/// <summary>
/// Immutable named collection of base styles applied as defaults across
/// all widgets via Style.Inherit().
/// </summary>
public sealed record Theme
{
    /// <summary>The default theme (no colors, no borders).</summary>
    public static readonly Theme Default = new() { Name = "default" };

    // ── Built-in named themes ────────────────────────────────────────────────────

    /// <summary>
    /// Dark terminal theme. Bright text on a near-black background, cyan borders,
    /// gold focus ring. Suitable as a drop-in for any ConsoleForge application.
    /// </summary>
    public static readonly Theme Dark = new(
        name: "Dark",
        baseStyle:    Style.Default.Foreground(Color.FromHex("#EBEBEB")).Background(Color.FromHex("#1C1C1C")),
        borderStyle:  Style.Default.BorderForeground(Color.FromHex("#4EC9B0")).Border(Borders.Rounded),
        focusedStyle: Style.Default.BorderForeground(Color.FromHex("#FFD700")).Bold(true),
        disabledStyle:Style.Default.Foreground(Color.FromHex("#6B6B6B")).Faint(true),
        named: new Dictionary<string, Style>
        {
            ["accent"]    = Style.Default.Foreground(Color.FromHex("#4EC9B0")),
            ["secondary"] = Style.Default.Foreground(Color.FromHex("#9B9B9B")),
            ["success"]   = Style.Default.Foreground(Color.FromHex("#4EC9B0")),
            ["warning"]   = Style.Default.Foreground(Color.FromHex("#FFD700")),
            ["error"]     = Style.Default.Foreground(Color.FromHex("#FF6B6B")),
            ["muted"]     = Style.Default.Foreground(Color.FromHex("#6B6B6B")),
        },
        selectionStyle:         Style.Default.Background(Color.FromHex("#3A4D70")),
        searchMatchStyle:       Style.Default.Background(Color.FromHex("#E5C07B")).Foreground(Color.FromHex("#1C1C1C")),
        currentSearchMatchStyle:Style.Default.Background(Color.FromHex("#FF9E3B")).Foreground(Color.FromHex("#1C1C1C")).Bold(true),
        cursorLineStyle:        Style.Default.Background(Color.FromHex("#262626")),
        selectedRowStyle:       Style.Default.Background(Color.FromHex("#2E3B52")),
        selectedRowInactiveStyle:Style.Default.Background(Color.FromHex("#2F2F2F")),
        selectedCellStyle:      Style.Default.Background(Color.FromHex("#455B80")).Bold(true));

    /// <summary>
    /// Light terminal theme. Dark text on a near-white background, blue borders,
    /// red focus ring. Best on terminals with light default backgrounds.
    /// </summary>
    public static readonly Theme Light = new(
        name: "Light",
        baseStyle:    Style.Default.Foreground(Color.FromHex("#1C1C1C")).Background(Color.FromHex("#F0F0F0")),
        borderStyle:  Style.Default.BorderForeground(Color.FromHex("#0066CC")).Border(Borders.Rounded),
        focusedStyle: Style.Default.BorderForeground(Color.FromHex("#CC0000")).Bold(true),
        disabledStyle:Style.Default.Foreground(Color.FromHex("#999999")).Faint(true),
        named: new Dictionary<string, Style>
        {
            ["accent"]    = Style.Default.Foreground(Color.FromHex("#0066CC")),
            ["secondary"] = Style.Default.Foreground(Color.FromHex("#888888")),
            ["success"]   = Style.Default.Foreground(Color.FromHex("#007700")),
            ["warning"]   = Style.Default.Foreground(Color.FromHex("#CC6600")),
            ["error"]     = Style.Default.Foreground(Color.FromHex("#CC0000")),
            ["muted"]     = Style.Default.Foreground(Color.FromHex("#999999")),
        },
        selectionStyle:         Style.Default.Background(Color.FromHex("#B2CAEF")),
        searchMatchStyle:       Style.Default.Background(Color.FromHex("#FFE680")).Foreground(Color.FromHex("#1C1C1C")),
        currentSearchMatchStyle:Style.Default.Background(Color.FromHex("#FFB347")).Foreground(Color.FromHex("#1C1C1C")).Bold(true),
        cursorLineStyle:        Style.Default.Background(Color.FromHex("#E4E4E4")),
        selectedRowStyle:       Style.Default.Background(Color.FromHex("#C1D4F0")),
        selectedRowInactiveStyle:Style.Default.Background(Color.FromHex("#DBDBDB")),
        selectedCellStyle:      Style.Default.Background(Color.FromHex("#A7C5EC")).Bold(true));

    /// <summary>
    /// Follows the terminal: the <see cref="Dark"/> palette's colours on a dark background and
    /// the <see cref="Light"/> palette's on a light one (<see cref="Color.Adaptive"/>), chosen
    /// by the renderer at draw time. Unlike those two it sets no background, so the terminal's
    /// own shows through. An unknown background draws as dark.
    /// <para>
    /// <see cref="Default"/> stays colourless, so a terminal's own foreground still applies
    /// and its output does not change; this is the opt-in.
    /// </para>
    /// </summary>
    public static readonly Theme Adaptive = new(
        name: "Adaptive",
        baseStyle:    Style.Default.Foreground(AdaptiveHex("#1C1C1C", "#EBEBEB")),
        borderStyle:  Style.Default.BorderForeground(AdaptiveHex("#0066CC", "#4EC9B0")).Border(Borders.Rounded),
        focusedStyle: Style.Default.BorderForeground(AdaptiveHex("#CC0000", "#FFD700")).Bold(true),
        disabledStyle:Style.Default.Foreground(AdaptiveHex("#999999", "#6B6B6B")).Faint(true),
        named: new Dictionary<string, Style>
        {
            ["accent"]    = Style.Default.Foreground(AdaptiveHex("#0066CC", "#4EC9B0")),
            ["secondary"] = Style.Default.Foreground(AdaptiveHex("#888888", "#9B9B9B")),
            ["success"]   = Style.Default.Foreground(AdaptiveHex("#007700", "#4EC9B0")),
            ["warning"]   = Style.Default.Foreground(AdaptiveHex("#CC6600", "#FFD700")),
            ["error"]     = Style.Default.Foreground(AdaptiveHex("#CC0000", "#FF6B6B")),
            ["muted"]     = Style.Default.Foreground(AdaptiveHex("#999999", "#6B6B6B")),
        },
        selectionStyle:         Style.Default.Background(AdaptiveHex("#B2CAEF", "#3A4D70")),
        searchMatchStyle:       Style.Default.Background(AdaptiveHex("#FFE680", "#E5C07B")).Foreground(AdaptiveHex("#1C1C1C", "#1C1C1C")),
        currentSearchMatchStyle:Style.Default.Background(AdaptiveHex("#FFB347", "#FF9E3B")).Foreground(AdaptiveHex("#1C1C1C", "#1C1C1C")).Bold(true),
        cursorLineStyle:        Style.Default.Background(AdaptiveHex("#E4E4E4", "#262626")),
        selectedRowStyle:       Style.Default.Background(AdaptiveHex("#C1D4F0", "#2E3B52")),
        selectedRowInactiveStyle:Style.Default.Background(AdaptiveHex("#DBDBDB", "#2F2F2F")),
        selectedCellStyle:      Style.Default.Background(AdaptiveHex("#A7C5EC", "#455B80")).Bold(true));

    private static IColor AdaptiveHex(string light, string dark) =>
        Color.Adaptive(Color.FromHex(light), Color.FromHex(dark));

    /// <summary>
    /// Dracula color scheme. A well-known dark theme with purple borders and
    /// cyan focus highlights.
    /// </summary>
    public static readonly Theme Dracula = new(
        name: "Dracula",
        baseStyle:    Style.Default.Foreground(Color.FromHex("#F8F8F2")).Background(Color.FromHex("#282A36")),
        borderStyle:  Style.Default.BorderForeground(Color.FromHex("#BD93F9")).Border(Borders.Rounded),
        focusedStyle: Style.Default.BorderForeground(Color.FromHex("#8BE9FD")).Bold(true),
        disabledStyle:Style.Default.Foreground(Color.FromHex("#6272A4")).Faint(true),
        named: new Dictionary<string, Style>
        {
            ["accent"]    = Style.Default.Foreground(Color.FromHex("#BD93F9")),
            ["secondary"] = Style.Default.Foreground(Color.FromHex("#6272A4")),
            ["success"]   = Style.Default.Foreground(Color.FromHex("#50FA7B")),
            ["warning"]   = Style.Default.Foreground(Color.FromHex("#FFB86C")),
            ["error"]     = Style.Default.Foreground(Color.FromHex("#FF5555")),
            ["muted"]     = Style.Default.Foreground(Color.FromHex("#6272A4")),
        },
        selectionStyle:         Style.Default.Background(Color.FromHex("#44475A")),
        searchMatchStyle:       Style.Default.Background(Color.FromHex("#F1FA8C")).Foreground(Color.FromHex("#282A36")),
        currentSearchMatchStyle:Style.Default.Background(Color.FromHex("#FFB86C")).Foreground(Color.FromHex("#282A36")).Bold(true),
        cursorLineStyle:        Style.Default.Background(Color.FromHex("#2F3142")),
        selectedRowStyle:       Style.Default.Background(Color.FromHex("#3B3E52")),
        selectedRowInactiveStyle:Style.Default.Background(Color.FromHex("#36384A")),
        selectedCellStyle:      Style.Default.Background(Color.FromHex("#565A78")).Bold(true));

    /// <summary>
    /// Nord color palette. A cool, arctic-blue dark theme with teal borders
    /// and soft green focus highlights.
    /// </summary>
    public static readonly Theme Nord = new(
        name: "Nord",
        baseStyle:    Style.Default.Foreground(Color.FromHex("#D8DEE9")).Background(Color.FromHex("#2E3440")),
        borderStyle:  Style.Default.BorderForeground(Color.FromHex("#88C0D0")).Border(Borders.Rounded),
        focusedStyle: Style.Default.BorderForeground(Color.FromHex("#A3BE8C")).Bold(true),
        disabledStyle:Style.Default.Foreground(Color.FromHex("#4C566A")).Faint(true),
        named: new Dictionary<string, Style>
        {
            ["accent"]    = Style.Default.Foreground(Color.FromHex("#88C0D0")),
            ["secondary"] = Style.Default.Foreground(Color.FromHex("#4C566A")),
            ["success"]   = Style.Default.Foreground(Color.FromHex("#A3BE8C")),
            ["warning"]   = Style.Default.Foreground(Color.FromHex("#EBCB8B")),
            ["error"]     = Style.Default.Foreground(Color.FromHex("#BF616A")),
            ["muted"]     = Style.Default.Foreground(Color.FromHex("#4C566A")),
        },
        selectionStyle:         Style.Default.Background(Color.FromHex("#434C5E")),
        searchMatchStyle:       Style.Default.Background(Color.FromHex("#EBCB8B")).Foreground(Color.FromHex("#2E3440")),
        currentSearchMatchStyle:Style.Default.Background(Color.FromHex("#D08770")).Foreground(Color.FromHex("#2E3440")).Bold(true),
        cursorLineStyle:        Style.Default.Background(Color.FromHex("#323947")),
        selectedRowStyle:       Style.Default.Background(Color.FromHex("#3E4657")),
        selectedRowInactiveStyle:Style.Default.Background(Color.FromHex("#373F4D")),
        selectedCellStyle:      Style.Default.Background(Color.FromHex("#4C566A")).Bold(true));

    /// <summary>
    /// Monokai color scheme. A warm dark theme with green borders and
    /// yellow focus highlights.
    /// </summary>
    public static readonly Theme Monokai = new(
        name: "Monokai",
        baseStyle:    Style.Default.Foreground(Color.FromHex("#F8F8F2")).Background(Color.FromHex("#272822")),
        borderStyle:  Style.Default.BorderForeground(Color.FromHex("#A6E22E")).Border(Borders.Rounded),
        focusedStyle: Style.Default.BorderForeground(Color.FromHex("#E6DB74")).Bold(true),
        disabledStyle:Style.Default.Foreground(Color.FromHex("#75715E")).Faint(true),
        named: new Dictionary<string, Style>
        {
            ["accent"]    = Style.Default.Foreground(Color.FromHex("#A6E22E")),
            ["secondary"] = Style.Default.Foreground(Color.FromHex("#75715E")),
            ["success"]   = Style.Default.Foreground(Color.FromHex("#A6E22E")),
            ["warning"]   = Style.Default.Foreground(Color.FromHex("#E6DB74")),
            ["error"]     = Style.Default.Foreground(Color.FromHex("#F92672")),
            ["muted"]     = Style.Default.Foreground(Color.FromHex("#75715E")),
        },
        selectionStyle:         Style.Default.Background(Color.FromHex("#54533F")),
        searchMatchStyle:       Style.Default.Background(Color.FromHex("#E6DB74")).Foreground(Color.FromHex("#272822")),
        currentSearchMatchStyle:Style.Default.Background(Color.FromHex("#FD971F")).Foreground(Color.FromHex("#272822")).Bold(true),
        cursorLineStyle:        Style.Default.Background(Color.FromHex("#2F3027")),
        selectedRowStyle:       Style.Default.Background(Color.FromHex("#414034")),
        selectedRowInactiveStyle:Style.Default.Background(Color.FromHex("#37382D")),
        selectedCellStyle:      Style.Default.Background(Color.FromHex("#66654F")).Bold(true));

    /// <summary>
    /// Tokyo Night color scheme. A cool blue-purple dark theme with
    /// soft blue borders and warm orange focus highlights.
    /// </summary>
    public static readonly Theme TokyoNight = new(
        name: "Tokyo Night",
        baseStyle:    Style.Default.Foreground(Color.FromHex("#A9B1D6")).Background(Color.FromHex("#1A1B26")),
        borderStyle:  Style.Default.BorderForeground(Color.FromHex("#7AA2F7")).Border(Borders.Rounded),
        focusedStyle: Style.Default.BorderForeground(Color.FromHex("#FF9E64")).Bold(true),
        disabledStyle:Style.Default.Foreground(Color.FromHex("#565F89")).Faint(true),
        named: new Dictionary<string, Style>
        {
            ["accent"]    = Style.Default.Foreground(Color.FromHex("#7AA2F7")),
            ["secondary"] = Style.Default.Foreground(Color.FromHex("#565F89")),
            ["success"]   = Style.Default.Foreground(Color.FromHex("#9ECE6A")),
            ["warning"]   = Style.Default.Foreground(Color.FromHex("#E0AF68")),
            ["error"]     = Style.Default.Foreground(Color.FromHex("#F7768E")),
            ["muted"]     = Style.Default.Foreground(Color.FromHex("#565F89")),
        },
        selectionStyle:         Style.Default.Background(Color.FromHex("#2E3C64")),
        searchMatchStyle:       Style.Default.Background(Color.FromHex("#E0AF68")).Foreground(Color.FromHex("#1A1B26")),
        currentSearchMatchStyle:Style.Default.Background(Color.FromHex("#FF9E64")).Foreground(Color.FromHex("#1A1B26")).Bold(true),
        cursorLineStyle:        Style.Default.Background(Color.FromHex("#1F2335")),
        selectedRowStyle:       Style.Default.Background(Color.FromHex("#2F344B")),
        selectedRowInactiveStyle:Style.Default.Background(Color.FromHex("#262B3F")),
        selectedCellStyle:      Style.Default.Background(Color.FromHex("#304273")).Bold(true));

    /// <summary>
    /// All built-in themes in declaration order. Useful for cycling.
    /// Does not include <see cref="Default"/> (the no-color fallback).
    /// </summary>
    public static readonly IReadOnlyList<Theme> BuiltIn =
        [Dark, Light, Dracula, Nord, Monokai, TokyoNight];

    /// <summary>
    /// Convenience constructor matching quickstart named-argument usage:
    /// <c>new Theme(name: "Dark", baseStyle: ..., borderStyle: ..., focusedStyle: ...)</c>
    /// </summary>
    [SetsRequiredMembers]
    public Theme(
        string name,
        Style? baseStyle = null,
        Style? borderStyle = null,
        Style? focusedStyle = null,
        Style? disabledStyle = null,
        IReadOnlyDictionary<string, Style>? named = null,
        Style? selectionStyle = null,
        Style? searchMatchStyle = null,
        Style? currentSearchMatchStyle = null,
        Style? cursorLineStyle = null,
        Style? selectedRowStyle = null,
        Style? selectedRowInactiveStyle = null,
        Style? selectedCellStyle = null)
    {
        Name = name;
        if (baseStyle is not null)     BaseStyle     = baseStyle.Value;
        if (borderStyle is not null)   BorderStyle   = borderStyle.Value;
        if (focusedStyle is not null)  FocusedStyle  = focusedStyle.Value;
        if (disabledStyle is not null) DisabledStyle = disabledStyle.Value;
        if (named is not null)         Named         = named;
        if (selectionStyle is not null)           SelectionStyle           = selectionStyle.Value;
        if (searchMatchStyle is not null)         SearchMatchStyle         = searchMatchStyle.Value;
        if (currentSearchMatchStyle is not null)  CurrentSearchMatchStyle  = currentSearchMatchStyle.Value;
        if (cursorLineStyle is not null)          CursorLineStyle          = cursorLineStyle.Value;
        if (selectedRowStyle is not null)         SelectedRowStyle         = selectedRowStyle.Value;
        if (selectedRowInactiveStyle is not null) SelectedRowInactiveStyle = selectedRowInactiveStyle.Value;
        if (selectedCellStyle is not null)        SelectedCellStyle        = selectedCellStyle.Value;
    }

    /// <summary>Object-initializer constructor (required for <see cref="Default"/>).</summary>
    public Theme() { }

    /// <summary>Identifies the theme. Carried for diagnostics; the renderer does not read it.</summary>
    public required string Name { get; init; }

    /// <summary>Default text style. All widgets inherit from this.</summary>
    public Style BaseStyle { get; init; } = Style.Default;

    /// <summary>Default border style.</summary>
    public Style BorderStyle { get; init; } = Style.Default;

    /// <summary>Additional style applied on top of the widget's own style when focused.</summary>
    public Style FocusedStyle { get; init; } = Style.Default;

    /// <summary>Applied to widgets that are disabled / non-interactive.</summary>
    public Style DisabledStyle { get; init; } = Style.Default.Faint(true);

    // ── Highlights ───────────────────────────────────────────────────────────────
    //
    // Vim-style: a background that leaves each character's own foreground (a syntax
    // colour, a styled span) alone, instead of reverse video, which swaps the two. The
    // defaults below are what a theme that sets none of them draws: the reverse video the
    // widgets drew before these existed. Where the terminal cannot show a subtle
    // background (see each member), the widgets fall back to reverse video regardless.

    /// <summary>
    /// The selection in a <see cref="Widgets.TextArea"/>, <see cref="Widgets.TextInput"/> and a
    /// command palette's query: Vim's <c>Visual</c>. Should set a background and no
    /// foreground, so the text keeps its colours. Drawn as reverse video instead when the
    /// colour profile is below 256 colours. Defaults to reverse video.
    /// </summary>
    public Style SelectionStyle { get; init; } = Style.Default.Reverse();

    /// <summary>
    /// A search match in a <see cref="Widgets.TextArea"/> (<see cref="Widgets.TextArea.Highlights"/>):
    /// Vim's <c>Search</c>. Unlike the selection it normally sets a foreground too, dark on
    /// a yellowish background, because syntax colours are often yellow themselves and a
    /// match that cannot be read is worse than one that loses its colour. Underlined
    /// instead when there is no colour. Defaults to underlined.
    /// </summary>
    public Style SearchMatchStyle { get; init; } = Style.Default.Underline();

    /// <summary>
    /// The match the model is on (<see cref="Widgets.TextArea.CurrentHighlight"/>): Vim's
    /// <c>CurSearch</c>. Brighter than <see cref="SearchMatchStyle"/>. Reverse video instead
    /// when there is no colour. Defaults to reverse video and bold.
    /// </summary>
    public Style CurrentSearchMatchStyle { get; init; } = Style.Default.Reverse().Bold();

    /// <summary>
    /// The cursor's row in a <see cref="Widgets.TextArea"/> with
    /// <see cref="Widgets.TextArea.HighlightCursorLine"/>: Vim's <c>CursorLine</c>. A faint
    /// background. Not drawn as reverse video when the profile is below 256 colours, since
    /// a whole reversed row would hide the text; it is underlined there. Defaults to
    /// underlined.
    /// </summary>
    public Style CursorLineStyle { get; init; } = Style.Default.Underline();

    /// <summary>
    /// The selected row of a focused <see cref="Widgets.List"/>, <see cref="Widgets.Table"/>,
    /// <see cref="Widgets.Tree"/> or command palette. A background that leaves the text's own
    /// foreground alone. Reverse video instead when the profile is below 256 colours.
    /// Defaults to reverse video.
    /// </summary>
    public Style SelectedRowStyle { get; init; } = Style.Default.Reverse();

    /// <summary>
    /// The selected row of a list, table or tree that does not have the focus: dimmer than
    /// <see cref="SelectedRowStyle"/>, so the row is still found but the focused widget
    /// stands out, as Vim dims the cursor line of a window that is not current. Reverse
    /// video instead when the profile is below 256 colours. Defaults to reverse video.
    /// </summary>
    public Style SelectedRowInactiveStyle { get; init; } = Style.Default.Reverse();

    /// <summary>
    /// The current cell of a <see cref="Widgets.Table"/> with a cell cursor, a step brighter
    /// than <see cref="SelectedRowStyle"/> so it reads against its row. Where the profile is
    /// below 256 colours it is the row's reverse video switched off and bold. Defaults to
    /// that.
    /// </summary>
    public Style SelectedCellStyle { get; init; } = Style.Default.Reverse(false).Bold();

    // ── Highlights as drawn ──────────────────────────────────────────────────────
    //
    // The members above are what the theme asks for; these are what a widget draws at a
    // given colour profile. A subtle background (a muted grey-blue) quantised to the 16
    // ANSI colours comes out as black, the colour of the page, or as a bright grey that
    // hides the text; from 256 colours up the cube holds a close neighbour. So below 256
    // colours each falls back to an attribute that stays visible. The built-in widgets
    // call these, so an app drawing its own rows gets exactly what a List or TextArea does.

    private static bool HasSubtleColors(ColorProfile profile) => profile >= ColorProfile.Ansi256;

    private static Style Reverse => Style.Default.Reverse();

    /// <summary>
    /// The selection as drawn at <paramref name="profile"/>: <see cref="SelectionStyle"/>
    /// from 256 colours up, reverse video below.
    /// </summary>
    /// <param name="profile">The terminal's colour profile, as <c>IRenderContext.ColorProfile</c> gives it.</param>
    public Style ResolveSelection(ColorProfile profile) =>
        HasSubtleColors(profile) ? SelectionStyle : Reverse;

    /// <summary>
    /// A search match as drawn at <paramref name="profile"/>: <see cref="SearchMatchStyle"/>
    /// unless there is no colour at all, where it is underlined. The 16 ANSI colours hold a
    /// yellow and a dark foreground that read well, so a match keeps its colours there.
    /// </summary>
    /// <param name="profile">The terminal's colour profile.</param>
    public Style ResolveSearchMatch(ColorProfile profile) =>
        profile == ColorProfile.NoColor ? Style.Default.Underline() : SearchMatchStyle;

    /// <summary>
    /// The current search match as drawn at <paramref name="profile"/>:
    /// <see cref="CurrentSearchMatchStyle"/> unless there is no colour at all, where it is
    /// reverse video and bold.
    /// </summary>
    /// <param name="profile">The terminal's colour profile.</param>
    public Style ResolveCurrentSearchMatch(ColorProfile profile) =>
        profile == ColorProfile.NoColor ? Reverse.Bold() : CurrentSearchMatchStyle;

    /// <summary>
    /// The cursor line as drawn at <paramref name="profile"/>: <see cref="CursorLineStyle"/>
    /// from 256 colours up, underlined below (a whole reversed row would hide the text).
    /// </summary>
    /// <param name="profile">The terminal's colour profile.</param>
    public Style ResolveCursorLine(ColorProfile profile) =>
        HasSubtleColors(profile) ? CursorLineStyle : Style.Default.Underline();

    /// <summary>
    /// The selected row of a list, table or tree as drawn at <paramref name="profile"/>:
    /// <see cref="SelectedRowStyle"/> when <paramref name="active"/>,
    /// <see cref="SelectedRowInactiveStyle"/> when not, and reverse video either way below
    /// 256 colours.
    /// </summary>
    /// <param name="active">
    /// Whether the widget has the focus. The built-in widgets pass true for a widget with no
    /// focus key, since nothing else could have the focus.
    /// </param>
    /// <param name="profile">The terminal's colour profile.</param>
    public Style ResolveSelectedRow(bool active, ColorProfile profile) =>
        !HasSubtleColors(profile) ? Reverse
        : active ? SelectedRowStyle
        : SelectedRowInactiveStyle;

    /// <summary>
    /// The current cell of a table, on a row drawn with <see cref="ResolveSelectedRow"/>, as
    /// drawn at <paramref name="profile"/>: <see cref="SelectedCellStyle"/> when
    /// <paramref name="active"/>. An inactive table's row is dim, so its cell takes the
    /// active row's background instead: still a step above the row it sits on, but quieter
    /// than a focused table's cell. Below 256 colours the row is reverse video, so the cell
    /// switches that off and is bold.
    /// </summary>
    /// <param name="active">Whether the table has the focus.</param>
    /// <param name="profile">The terminal's colour profile.</param>
    public Style ResolveSelectedCell(bool active, ColorProfile profile)
    {
        if (!HasSubtleColors(profile)) return Style.Default.Reverse(false).Bold();
        return !active && SelectedRowStyle.Bg is { } bg ? SelectedCellStyle.Background(bg) : SelectedCellStyle;
    }

    /// <summary>
    /// A style an app chose for a range, such as a <see cref="Widgets.TextMark"/>, as drawn at
    /// <paramref name="profile"/>. From 256 colours up it is <paramref name="mark"/>
    /// unchanged. Below, a style whose colours would not show — a background with no
    /// foreground under the 16 ANSI colours, or any background with no colour at all — has
    /// its background replaced by reverse video, as the selection's is; its other
    /// attributes stay. A mark that sets a foreground with its background keeps both under
    /// 16 colours, since the app chose a pair that reads.
    /// </summary>
    /// <param name="mark">The style to draw.</param>
    /// <param name="profile">The terminal's colour profile.</param>
    public static Style ResolveMark(Style mark, ColorProfile profile)
    {
        if (HasSubtleColors(profile) || mark.Bg is null) return mark;
        if (mark.Fg is not null && profile != ColorProfile.NoColor) return mark;
        return mark.UnsetBackground().Reverse();
    }

    /// <summary>
    /// Named style slots for custom or third-party widget types.
    /// Widgets look themselves up by a string key they define.
    /// </summary>
    public IReadOnlyDictionary<string, Style> Named { get; init; }
        = ImmutableDictionary<string, Style>.Empty;
}
