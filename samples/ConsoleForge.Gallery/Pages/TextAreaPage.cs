using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Gallery;

/// <summary>TextArea page component. Routes raw key events to the TextArea widget.</summary>
sealed record TextAreaComponent(
    IReadOnlyList<string>? Lines     = null,
    int                    CursorRow = 0,
    int                    CursorCol = 0,
    int                    ScrollRow = 0,
    int                    ViewportHeight = 0) : IComponent
{
    internal const string TextAreaKey = "gallery-textarea";

    /// <summary>The actual lines, with a default when null.</summary>
    public IReadOnlyList<string> ActualLines => Lines ?? ["Hello, ConsoleForge!", "Edit this text\u2026", ""];

    public ICmd? Init() => null;

    public (IModel Model, ICmd? Cmd) Update(IMsg msg)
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
            CursorRow = updated.CursorRow,
            CursorCol = updated.CursorCol,
            ScrollRow = scroll,
        }, null);
    }

    public IWidget View() =>
        new TextArea(ActualLines, CursorRow, CursorCol, ScrollRow)
            { HasFocus = true, FocusKey = TextAreaKey };
}