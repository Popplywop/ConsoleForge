namespace ConsoleForge.Widgets;

/// <summary>
/// A range of one line of a <see cref="TextArea"/> to draw as a search match, as a model
/// passes it in <see cref="TextArea.Highlights"/>. Plain data: the area never searches.
/// </summary>
/// <param name="Row">Zero-based line index, as <see cref="TextArea.CursorRow"/> counts.</param>
/// <param name="StartCol">Zero-based UTF-16 index of the first character.</param>
/// <param name="EndCol">Index just past the last character: the range is half open, as a selection is.</param>
public readonly record struct TextHighlight(int Row, int StartCol, int EndCol);
