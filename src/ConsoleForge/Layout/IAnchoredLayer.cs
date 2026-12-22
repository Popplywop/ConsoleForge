namespace ConsoleForge.Layout;

/// <summary>
/// A widget whose body is placed relative to another widget's region, which
/// <see cref="LayoutEngine"/> cannot know until the whole tree has been allocated. The
/// engine allocates such a body last, in a pass of its own, asking the layer where it goes.
/// </summary>
internal interface IAnchoredLayer : IWidget
{
    /// <summary>The widget placed by <see cref="LocateBody"/>.</summary>
    IWidget? Body { get; }

    /// <summary>
    /// Where <see cref="Body"/> goes given the <paramref name="outer"/> region this layer
    /// was allocated and the finished <paramref name="layout"/>; null when it is not drawn.
    /// Render asks the same question of the same layout, so what is drawn is what is
    /// hit-tested.
    /// </summary>
    Region? LocateBody(Region outer, ResolvedLayout layout);
}
