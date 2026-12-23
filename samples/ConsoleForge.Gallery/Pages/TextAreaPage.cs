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
    string Note = "",
    IReadOnlyList<string>? Suggestions = null,
    ListState? Pick = null,
    int WordStart = 0) : IComponent
{
    /// <summary>What completion offers: the toy highlighter's keywords and some table and column names.</summary>
    private static readonly string[] Vocabulary =
    [
        "SELECT", "FROM", "WHERE", "AND", "OR", "INSERT", "UPDATE", "DELETE", "JOIN", "ORDER", "GROUP",
        "users", "orders", "order_items", "customers", "customer_id", "created_at", "email", "name",
    ];

    /// <summary>Words that continue what is typed before the cursor; empty when the word is under two letters.</summary>
    internal static (IReadOnlyList<string> Words, int Start) CompleteAt(IReadOnlyList<string> lines, int row, int col)
    {
        var line = lines[row];
        col = Math.Clamp(col, 0, line.Length);
        int start = col;
        while (start > 0 && (char.IsLetterOrDigit(line[start - 1]) || line[start - 1] == '_')) start--;
        var prefix = line[start..col];
        if (prefix.Length < 2) return ([], start);

        // An exact match is already typed: offering it back would only make Enter a no-op.
        return ([.. Vocabulary.Where(w => w.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && w.Length > prefix.Length)], start);
    }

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
                Suggestions = null,
            }, null);

        if (Vim is { } vim) return UpdateVim(vim, key);

        // While the list is open the keys that choose from it are not the editor's. The
        // editor stays focused throughout: the popup is drawn, never focused.
        if (Suggestions is { Count: > 0 } open && Pick is { } pick)
        {
            switch (key.Key)
            {
                case ConsoleKey.Escape:
                    return (this with { Suggestions = null }, null);
                case ConsoleKey.UpArrow or ConsoleKey.DownArrow:
                    return (this with { Pick = pick.HandleKey(key) }, null);
                case ConsoleKey.Enter:
                    return Accept(open[pick.SelectedIndex]);
            }
        }

        var ta = new TextArea(ActualLines, CursorRow, CursorCol, ScrollRow);
        var (next, _) = ta.Update(key);
        if (ReferenceEquals(ta, next)) return (this, null);
        var updated = (TextArea)next;
        var scroll = TextArea.ComputeScrollRow(
            updated.CursorRow, ViewportHeight, ScrollRow);

        // Offer completions after typing; moving the cursor about closes the list.
        bool typed = !ReferenceEquals(updated.Lines, ActualLines);
        var (words, start) = typed ? CompleteAt(updated.Lines, updated.CursorRow, updated.CursorCol) : ([], 0);
        return (this with {
            Lines     = updated.Lines,
            Highlighted = typed ? Highlight(updated.Lines) : Highlighted,
            CursorRow = updated.CursorRow,
            CursorCol = updated.CursorCol,
            ScrollRow = scroll,
            Suggestions = words.Count > 0 ? words : null,
            Pick = words.Count > 0 ? new ListState(words.Count) : null,
            WordStart = start,
        }, null);
    }

    /// <summary>Replaces the word being typed with <paramref name="word"/> and puts the cursor after it.</summary>
    private Step Accept(string word)
    {
        var lines = ActualLines.ToArray();
        lines[CursorRow] = lines[CursorRow][..WordStart] + word + lines[CursorRow][CursorCol..];
        return (this with
        {
            Lines = lines,
            Highlighted = Highlight(lines),
            CursorCol = WordStart + word.Length,
            Suggestions = null,
            Pick = null,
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
        var (found, current) = WordMatches(area.Lines, area.CursorRow, area.CursorCol);
        // The cursor line, and every other use of the word under the cursor, as a search would
        // mark them: backgrounds from the theme, so the highlighter's colours show through. The
        // statement on rows 2-3 is marked as a debugger marks the one it stopped at: under the
        // matches, over the cursor line, focused or not.
        return area with
        {
            HasFocus = hasFocus, FocusKey = TextAreaKey, StyledLines = Highlighted,
            HighlightCursorLine = true, Highlights = found, CurrentHighlight = current,
            Marks = StoppedAt,
        };
    }

    /// <summary>A debugger's current statement: from the comment on row 2 to the <c>;</c> that ends row 3.</summary>
    internal static readonly IReadOnlyList<TextMark> StoppedAt =
    [
        new TextMark(2, 0, TextMark.ToEnd, StoppedStyle),
        new TextMark(3, 0, 31, StoppedStyle),
    ];

    private static Style StoppedStyle => Style.Default.Background(
        Color.Adaptive(Color.FromHex("#FFF1C2"), Color.FromHex("#3D3410")));

    /// <summary>
    /// Every occurrence of the word under the cursor (two letters or more), in order, and the
    /// index of the one the cursor is in: the model's job, since the widget never searches.
    /// </summary>
    internal static (IReadOnlyList<TextHighlight> Matches, int Current) WordMatches(IReadOnlyList<string> lines, int row, int col)
    {
        var line = lines[row];
        col = Math.Clamp(col, 0, line.Length);
        int start = col, end = col;
        while (start > 0 && char.IsLetterOrDigit(line[start - 1])) start--;
        while (end < line.Length && char.IsLetterOrDigit(line[end])) end++;
        if (end - start < 2) return ([], -1);

        var word = line[start..end];
        var found = new List<TextHighlight>();
        int current = -1;
        for (int r = 0; r < lines.Count; r++)
            for (int at = lines[r].IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0;
                 at = lines[r].IndexOf(word, at + word.Length, StringComparison.OrdinalIgnoreCase))
            {
                if (r == row && at == start) current = found.Count;
                found.Add(new TextHighlight(r, at, at + word.Length));
            }
        return (found, current);
    }

    /// <summary>
    /// The completion list, hanging under the word being typed: anchored to the editor by its
    /// key and to the word by its line and column, so scrolling and wide characters are the
    /// editor's business. The border and the list's own left padding take a column each, hence
    /// the <c>-2</c> that lines the words up with the one being typed. A flip above, a shift left at the right edge and the cut to the region are
    /// <see cref="Popup"/>'s.
    /// </summary>
    public IWidget? CompletionPopup()
    {
        if (Vim is not null || Suggestions is not { Count: > 0 } words || Pick is not { } pick) return null;

        int width = Math.Min(words.Max(w => w.Length) + 4, 30);
        return new Popup(
            new BorderBox(body: new ConsoleForge.Widgets.List(words, pick.SelectedIndex)),
            TextAreaKey)
        {
            AnchorText = (CursorRow, WordStart),
            AnchorCol = -2,
            ChildWidth = width,
            ChildHeight = Math.Min(words.Count, 6) + 2,
        };
    }

    public IWidget View() =>
        new TextArea(ActualLines, CursorRow, CursorCol, ScrollRow)
            {
                HasFocus = true, FocusKey = TextAreaKey, HighlightCursorLine = true,
                // Line numbers, and an arrow in the gutter beside the cursor's line.
                LineNumbers = true,
                GutterMarkers = new Dictionary<int, StyledText>
                {
                    [CursorRow] = StyledText.Of(new StyledSpan("▶", Style.Default.Foreground(Color.Cyan))),
                },
            };
}