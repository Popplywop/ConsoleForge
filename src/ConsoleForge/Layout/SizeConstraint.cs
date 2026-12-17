namespace ConsoleForge.Layout;

/// <summary>
/// Discriminated union for widget dimension constraints.
/// </summary>
public abstract record SizeConstraint
{
    private SizeConstraint() { }

    /// <summary>Exactly n characters.</summary>
    public static SizeConstraint Fixed(int n) => new FixedConstraint(n);

    /// <summary>Proportional share of free space. Weight is a positive integer.</summary>
    public static SizeConstraint Flex(int weight = 1) => new FlexConstraint(weight);

    /// <summary>
    /// <paramref name="percent"/> percent of the container's whole extent along the axis,
    /// rounded down. Same as <c>Ratio(percent, 100)</c>.
    /// <para>
    /// The share is of the whole extent, not of what the fixed children leave over, and it
    /// is claimed with the <c>Fixed</c> children, before flex children share the rest. When
    /// the claims together exceed the extent, nothing throws
    /// <see cref="LayoutConstraintException"/>: space goes to the children in order until it
    /// runs out, so a later child, <c>Fixed</c> ones included, is clipped, possibly to 0. A
    /// direct child of a
    /// scrolling container takes its share of the viewport, as a flex child does. Inside an
    /// <c>Auto</c>-sized widget, along the axis it is summing or where the space is
    /// unlimited, there is no whole to take a share of and it measures as 0.
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="percent"/> is outside 0 to 100.</exception>
    public static SizeConstraint Percent(int percent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(percent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100);
        return new RatioConstraint(percent, 100);
    }

    /// <summary>
    /// <paramref name="numerator"/> / <paramref name="denominator"/> of the container's
    /// whole extent along the axis, rounded down; see <see cref="Percent(int)"/> for how it
    /// is claimed and clipped.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="numerator"/> is negative, <paramref name="denominator"/> is not
    /// positive, or the ratio is above 1.
    /// </exception>
    public static SizeConstraint Ratio(int numerator, int denominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(numerator, denominator);
        return new RatioConstraint(numerator, denominator);
    }

    /// <summary>
    /// Size to content: the widget is asked how much room it wants via
    /// <see cref="IMeasurable"/>.
    /// <para>
    /// A widget that does not implement <see cref="IMeasurable"/> cannot answer, and falls
    /// back to <see cref="Flex(int)"/> weight 1. <c>Min</c> and <c>Max</c> fold over the
    /// measurement, so <c>Max(10, Auto)</c> is a content size capped at 10 columns.
    /// </para>
    /// </summary>
    public static SizeConstraint Auto { get; } = new AutoConstraint();

    /// <summary>
    /// Apply a minimum bound to an inner constraint. Over <c>Fixed</c> or <c>Auto</c> it
    /// raises the size; over <c>Flex</c> it raises the child's share of the free space, and
    /// the other flex children share what remains.
    /// </summary>
    public static SizeConstraint Min(int min, SizeConstraint inner) => new MinConstraint(min, inner);

    /// <summary>
    /// Apply a maximum bound to an inner constraint. Over <c>Fixed</c> or <c>Auto</c> it caps
    /// the size; over <c>Flex</c> it caps the child's share of the free space, and the other
    /// flex children take the difference.
    /// </summary>
    public static SizeConstraint Max(int max, SizeConstraint inner) => new MaxConstraint(max, inner);

    // ── Subtypes ──────────────────────────────────────────────────────

    /// <summary>Constraint that fixes the dimension to exactly <see cref="Size"/> characters.</summary>
    public sealed record FixedConstraint(int Size) : SizeConstraint;
    /// <summary>Constraint that takes a proportional share of remaining space, weighted by <see cref="Weight"/>.</summary>
    public sealed record FlexConstraint(int Weight) : SizeConstraint;
    /// <summary>Constraint that takes <see cref="Numerator"/> / <see cref="Denominator"/> of the
    /// container's whole extent — see <see cref="Percent(int)"/>. Build it through
    /// <see cref="Percent(int)"/> or <see cref="Ratio(int, int)"/>, which check the arguments.</summary>
    public sealed record RatioConstraint(int Numerator, int Denominator) : SizeConstraint;
    /// <summary>Constraint that sizes the widget to its natural content size, measured via
    /// <see cref="IMeasurable"/> — see <see cref="Auto"/>.</summary>
    public sealed record AutoConstraint : SizeConstraint;
    /// <summary>Applies a minimum bound of <see cref="MinSize"/> to the resolved value of <see cref="Inner"/>.</summary>
    public sealed record MinConstraint(int MinSize, SizeConstraint Inner) : SizeConstraint;
    /// <summary>Caps the resolved value of <see cref="Inner"/> at <see cref="MaxSize"/>.</summary>
    public sealed record MaxConstraint(int MaxSize, SizeConstraint Inner) : SizeConstraint;
}
