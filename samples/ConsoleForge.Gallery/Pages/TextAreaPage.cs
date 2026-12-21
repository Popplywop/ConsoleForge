using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Gallery;

/// <summary>TextArea page component. Routes raw key events to the TextArea widget.</summary>
sealed record TextAreaComponent(
    IReadOnlyList<string>? Lines     = null,
    int                    CursorRow = 0,
    int                    CursorCol = 0,
    int                    ScrollRow = 0,
    int                    ViewportHeight = 0,
    IReadOnlyList<StyledText>? Highlighted = null) : IComponent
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
            return (this with
            {
                ViewportHeight = region.Region.Height,
                ScrollRow = TextArea.ComputeScrollRow(CursorRow, region.Region.Height, ScrollRow),
            }, null);

        if (msg is not KeyMsg key) return (this, null);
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