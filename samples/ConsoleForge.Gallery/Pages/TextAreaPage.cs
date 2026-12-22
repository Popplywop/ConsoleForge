using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Gallery;

/// <summary>
/// TextArea page component. Routes raw key events to the TextArea widget, or, after F2, to a
/// <see cref="VimState"/> over the same text: the state is the one place keys change anything,
/// and the widget only draws what <c>Vim.DisplayText</c> hands it.
/// </summary>
sealed record TextAreaComponent(
    IReadOnlyList<string>? Lines     = null,
    int                    CursorRow = 0,
    int                    CursorCol = 0,
    int                    ScrollRow = 0,
    int                    ViewportHeight = 0,
    IReadOnlyList<StyledText>? Highlighted = null,
    VimState? Vim = null,
    string Note = "") : IComponent
{
    private static readonly string[] DefaultLines =
    [
        "-- a toy highlighter: keywords, strings, comments",
        "SELECT name, 'it''s here' FROM users",
        "/* a comment that",
        "   spans lines */ WHERE id = 1;",
        "",
    ];

    private static readonly HashSet<string> Keywords =
        new(["SELECT", "FROM", "WHERE", "AND", "OR", "INSERT", "UPDATE", "DELETE", "JOIN"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The component showing the sample text, already highlighted.</summary>
    public static TextAreaComponent Initial { get; } = new TextAreaComponent(DefaultLines) with { Highlighted = Highlight(DefaultLines) };

    /// <summary>
    /// Tokenizes the whole text, so a comment across lines is one token, then cuts the spans
    /// into one <see cref="StyledText"/> per line. Called from Update when the text changes;
    /// the widget only draws what it is given.
    /// </summary>
    private static IReadOnlyList<StyledText> Highlight(IReadOnlyList<string> lines)
    {
        string text = string.Join('\n', lines);
        var keyword = Style.Default.Foreground(Color.Cyan).Bold(true);
        var literal = Style.Default.Foreground(Color.Green);
        var comment = Style.Default.Foreground(Color.BrightBlack).Italic();
        var spans = new List<(int, int, Style)>();

        for (int i = 0; i < text.Length;)
        {
            if (text.AsSpan(i).StartsWith("--"))
            {
                int end = text.IndexOf('\n', i);
                end = end < 0 ? text.Length : end;
                spans.Add((i, end - i, comment));
                i = end;
            }
            else if (text.AsSpan(i).StartsWith("/*"))
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                spans.Add((i, end - i, comment));
                i = end;
            }
            else if (text[i] == '\'')
            {
                // A doubled quote is an escaped one, not the end.
                int end = i + 1;
                while (end < text.Length)
                {
                    if (text[end] != '\'') { end++; continue; }
                    if (end + 1 < text.Length && text[end + 1] == '\'') { end += 2; continue; }
                    end++;
                    break;
                }
                spans.Add((i, end - i, literal));
                i = end;
            }
            else if (char.IsLetter(text[i]))
            {
                int end = i;
                while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;
                if (Keywords.Contains(text[i..end])) spans.Add((i, end - i, keyword));
                i = end;
            }
            else i++;
        }
        return StyledText.Lines(text, spans);
    }

    internal const string TextAreaKey = "gallery-textarea";

    /// <summary>The actual lines, with a default when null.</summary>
    public IReadOnlyList<string> ActualLines => Lines ?? DefaultLines;

    public ICmd? Init() => null;

    public Step Update(IMsg msg)
    {
        // Laid out: the rows it really shows, which is what scrolling needs (0 until then).
        if (msg is RegionChangedMsg { FocusKey: TextAreaKey } region)
        {
            // In Vim mode the state owns the scroll position, and needs the height for Ctrl+D, H, zz and the rest.
            var sized = Vim?.WithViewport(region.Region.Height);
            return (this with
            {
                ViewportHeight = region.Region.Height,
                Vim = sized,
                ScrollRow = sized?.ScrollRow ?? TextArea.ComputeScrollRow(CursorRow, region.Region.Height, ScrollRow),
            }, null);
        }

        if (msg is not KeyMsg key) return (this, null);

        if (key is { Key: ConsoleKey.F2 })
            return (this with
            {
                Vim = Vim is null
                    ? (new VimState(new TextAreaState(ActualLines, CursorRow, CursorCol)) { ScrollRow = ScrollRow }).WithViewport(ViewportHeight)
                    : null,
                Note = "",
            }, null);

        if (Vim is { } vim) return UpdateVim(vim, key);

        var ta = new TextArea(ActualLines, CursorRow, CursorCol, ScrollRow);
        var (next, _) = ta.Update(key);
        if (ReferenceEquals(ta, next)) return (this, null);
        var updated = (TextArea)next;
        var scroll = TextArea.ComputeScrollRow(
            updated.CursorRow, ViewportHeight, ScrollRow);
        return (this with {
            Lines     = updated.Lines,
            Highlighted = ReferenceEquals(updated.Lines, ActualLines) ? Highlighted : Highlight(updated.Lines),
            CursorRow = updated.CursorRow,
            CursorCol = updated.CursorCol,
            ScrollRow = scroll,
        }, null);
    }

    private Step UpdateVim(VimState vim, KeyMsg key)
    {
        var result = vim.HandleKey(key);
        var text = result.State.Text;
        return (this with
        {
            Vim = result.State,
            Lines = text.Lines,
            Highlighted = ReferenceEquals(text.Lines, ActualLines) ? Highlighted : Highlight(text.Lines),
            CursorRow = text.CursorRow,
            CursorCol = text.CursorCol,
            ScrollRow = result.State.ScrollRow,
            // The Gallery has no file to save and no program to leave, so it only says what it was asked.
            Note = result.Ex is { } ex ? $":{ex.Text} (the Gallery has nothing to {ex.Kind switch { VimExKind.Write => "write", VimExKind.Unknown => "do for that", _ => "quit" }})" : "",
        }, result.Cmd);
    }

    /// <summary>The line under the editor: the mode and the half-typed command in Vim mode, the position otherwise.</summary>
    public string Status => Vim is not { } vim
        ? $"Lines: {ActualLines.Count}  \u00b7  Cursor: row {CursorRow + 1}, col {CursorCol + 1}  \u00b7  F2 for Vim keys"
        : vim.Prompt is { } prompt
            ? $"{prompt}{vim.CommandLine}"
            : $"-- {vim.Label} --  {vim.PendingKeys}  {vim.Message}{Note}  ({CursorRow + 1},{CursorCol + 1})";

    /// <summary>The editor, drawn from whichever state is in charge.</summary>
    public TextArea Editor(bool hasFocus)
    {
        var area = Vim is { } vim
            ? new TextArea(vim.DisplayText, vim.ScrollRow) { CursorShape = vim.CursorShape, SelectionEnd = vim.HighlightEnd }
            : new TextArea(ActualLines, CursorRow, CursorCol, ScrollRow);
        return area with { HasFocus = hasFocus, FocusKey = TextAreaKey, StyledLines = Highlighted };
    }

    public IWidget View() =>
        new TextArea(ActualLines, CursorRow, CursorCol, ScrollRow)
            {
                HasFocus = true, FocusKey = TextAreaKey,
                // Line numbers, and an arrow in the gutter beside the cursor's line.
                LineNumbers = true,
                GutterMarkers = new Dictionary<int, StyledText>
                {
                    [CursorRow] = StyledText.Of(new StyledSpan("▶", Style.Default.Foreground(Color.Cyan))),
                },
            };
}