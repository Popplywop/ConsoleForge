using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// An <see cref="IRenderContext"/> that records every write with its position and style,
/// and fails a write that would land outside it.
/// </summary>
internal sealed class WriteRecorder(int width, int height) : IRenderContext
{
    public Region Region { get; } = new(0, 0, width, height);
    public Theme Theme => Theme.Default;
    public ColorProfile ColorProfile => ColorProfile.TrueColor;
    public ResolvedLayout Layout { get; } = new();
    public CursorDescriptor? Cursor => null;
    public readonly List<(int Col, int Row, string Text, Style Style)> Writes = [];

    public void Write(int col, int row, string text, Style style)
    {
        Assert.InRange(row, 0, height - 1);
        Assert.InRange(col + TextUtils.VisualWidth(text), 0, width);
        Writes.Add((col, row, text, style));
    }

    public void WriteRawEscape(Region region, IRawEscapePayload payload) { }
    public void SetCursorDescriptor(CursorDescriptor cursor) { }
}
