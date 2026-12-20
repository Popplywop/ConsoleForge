namespace ConsoleForge.Layout;

/// <summary>
/// Implemented by widgets that contain and lay out children.
/// Used by <see cref="LayoutEngine"/> to recurse into child regions.
/// </summary>
public interface IContainer : IWidget
{
    /// <summary>Layout direction for children.</summary>
    Axis Direction { get; }

    /// <summary>Child widgets in declaration order.</summary>
    IReadOnlyList<IWidget> Children { get; }

    /// <summary>
    /// Empty cells between each pair of neighbouring children along <see cref="Direction"/>:
    /// none before the first or after the last. A default member, so containers written
    /// before it existed keep compiling with no gap.
    /// </summary>
    int Gap => 0;

    /// <summary>
    /// Where the space children leave along <see cref="Direction"/> goes. A default member,
    /// so containers written before it existed keep compiling, at the start.
    /// </summary>
    Justify Justify => Justify.Start;
}
