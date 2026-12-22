using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// Centres one body widget, at a size you give or the one it asks for, in the region this
/// widget is allocated. A pure layout wrapper: it draws nothing of its own.
/// <code>
/// new Center(new TextBlock("Loading"), childWidth: 20, childHeight: 3)
/// </code>
/// </summary>
/// <remarks>
/// The body is given exactly the centred region, so a flex body fills it and a fixed one
/// is stretched to it — give <see cref="ChildWidth"/> and <see cref="ChildHeight"/> the
/// size you want. Sizes larger than the region are clamped to it. Odd leftovers put the
/// extra cell on the right/bottom, as <see cref="Modal"/> does: both share
/// <see cref="Place"/>. Focus, hit-testing and layout see the body at the centred region
/// (<see cref="ISingleBodyWidget"/>).
/// </remarks>
public sealed record Center : IWidget, ISingleBodyWidget
{
    /// <summary>Object-initializer constructor; all properties default.</summary>
    public Center() { }

    /// <summary>Positional constructor for inline usage.</summary>
    /// <param name="body">The widget to centre.</param>
    /// <param name="childWidth">Columns for the body, or null for the width it asks for.</param>
    /// <param name="childHeight">Rows for the body, or null for the height it asks for.</param>
    public Center(IWidget? body, int? childWidth = null, int? childHeight = null)
    {
        Body = body;
        ChildWidth = childWidth;
        ChildHeight = childHeight;
    }

    /// <summary>Width constraint of the <em>outer</em> region. Flex, so it fills what it is given.</summary>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <summary>Height constraint of the <em>outer</em> region. Flex, so it fills what it is given.</summary>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);
    /// <summary>Not rendered: Center has no visual output of its own.</summary>
    public Style Style { get; init; } = Style.Default;

    /// <summary>The widget to centre.</summary>
    public IWidget? Body { get; init; }

    /// <summary>
    /// Columns for the body, clamped to the region. Null, the default, is the width the body
    /// asks for: its own fixed or <c>Auto</c> width, or the whole region for a flex one.
    /// </summary>
    public int? ChildWidth { get; init; }

    /// <summary>
    /// Rows for the body, clamped to the region. Null, the default, is the height the body
    /// asks for: its own fixed or <c>Auto</c> height, or the whole region for a flex one.
    /// </summary>
    public int? ChildHeight { get; init; }

    /// <summary>The centred region for <see cref="Body"/> inside <paramref name="outer"/>.</summary>
    public Region ComputeBodyRegion(Region outer)
    {
        int w = ChildWidth ?? 0, h = ChildHeight ?? 0;
        if (Body is not null && (ChildWidth is null || ChildHeight is null))
        {
            var desired = LayoutSolver.DesiredSize(
                Body, outer.Width, outer.Height,
                flexWidth: outer.Width, flexHeight: outer.Height);
            w = ChildWidth ?? desired.Width;
            h = ChildHeight ?? desired.Height;
        }
        return Place(outer, w, h, minimum: 0);
    }

    /// <summary>
    /// A <paramref name="width"/> by <paramref name="height"/> box centred in
    /// <paramref name="outer"/>, clamped to it. The one copy of the rule: <see cref="Modal"/>
    /// centres its dialog with it too.
    /// </summary>
    /// <param name="outer">The region to centre in.</param>
    /// <param name="width">Columns wanted.</param>
    /// <param name="height">Rows wanted.</param>
    /// <param name="minimum">Smallest size to keep, but never more than the region has —
    /// a border needs 2.</param>
    internal static Region Place(Region outer, int width, int height, int minimum)
    {
        // Math.Clamp throws when its minimum exceeds its maximum, which a region smaller
        // than the minimum would make it.
        var w = Math.Clamp(width,  Math.Min(minimum, outer.Width),  outer.Width);
        var h = Math.Clamp(height, Math.Min(minimum, outer.Height), outer.Height);
        return new Region(outer.Col + (outer.Width - w) / 2, outer.Row + (outer.Height - h) / 2, w, h);
    }

    /// <inheritdoc/>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (Body is null || region.Width <= 0 || region.Height <= 0) return;

        var bodyRegion = ComputeBodyRegion(region);
        if (bodyRegion.Width <= 0 || bodyRegion.Height <= 0) return;
        Body.Render(new SubRenderContext(ctx, bodyRegion));
    }
}
