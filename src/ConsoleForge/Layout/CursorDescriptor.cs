namespace ConsoleForge.Layout;

/// <summary>
/// The shape of the hardware cursor, sent to the terminal with DECSCUSR (<c>CSI Ps SP q</c>).
/// </summary>
public enum CursorShape
{
    /// <summary>The terminal's own configured cursor. Nothing is sent for it unless another shape was set before.</summary>
    Default,
    /// <summary>A filled cell.</summary>
    Block,
    /// <summary>A line under the cell.</summary>
    Underline,
    /// <summary>A vertical line at the left edge of the cell.</summary>
    Bar,
}

/// <summary>
/// Cursor state for a rendered frame.
/// </summary>
/// <param name="Visible">Whether the hardware cursor should be shown.</param>
/// <param name="Col">Zero-based column of the cursor.</param>
/// <param name="Row">Zero-based row of the cursor.</param>
public readonly record struct CursorDescriptor(bool Visible = true, int Col = 0, int Row = 0)
{
    /// <summary>
    /// The cursor's shape. <see cref="CursorShape.Default"/>, the default, leaves it to the
    /// terminal's own setting. A shape applies only while the cursor is visible, and the
    /// terminal's default is restored when the app gives the terminal back.
    /// </summary>
    public CursorShape Shape { get; init; }

    /// <summary>
    /// Whether the cursor blinks. Has no effect with <see cref="CursorShape.Default"/>,
    /// which keeps the terminal's own blink setting.
    /// </summary>
    public bool Blink { get; init; }
}
