namespace ConsoleForge.Layout;

/// <summary>
/// Where a container puts the space its children leave along its axis, when they do not
/// fill it.
/// </summary>
/// <remarks>
/// Only space nothing claims is placed: a flex child takes the leftover first, so justifying
/// matters for children of fixed, measured or bounded size. A scrollable container ignores
/// it, since its content may be longer than the view.
/// </remarks>
public enum Justify
{
    /// <summary>Children at the start, space after them. The default.</summary>
    Start,

    /// <summary>Space first, children at the end.</summary>
    End,

    /// <summary>Space split before and after; an odd cell goes after.</summary>
    Center,

    /// <summary>
    /// The first child at the start, the last at the end, space shared between them. A
    /// single child sits at the start.
    /// </summary>
    SpaceBetween,

    /// <summary>Each child has equal space on both sides, so the ends get half a share.</summary>
    SpaceAround,
}
