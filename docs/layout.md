# Layout

Layout runs in two phases, and they are strictly separated. First `LayoutEngine` resolves
every widget's `SizeConstraint` into a concrete `Region`. Only then does each widget write
cells into the region it was given. Nothing measures during rendering, and rendering never
changes a size.

## Constraints

A widget's `Width` and `Height` are each a <xref:ConsoleForge.Layout.SizeConstraint>. There
are seven:

| Constraint | Meaning |
|---|---|
| `SizeConstraint.Fixed(n)` | Exactly `n` columns or rows. |
| `SizeConstraint.Flex(weight)` | A share of what is left over, in proportion to `weight`. |
| `SizeConstraint.Percent(n)` | `n` percent (0 to 100) of the container's whole extent, rounded down. |
| `SizeConstraint.Ratio(a, b)` | `a / b` of the container's whole extent, rounded down. |
| `SizeConstraint.Auto` | As much as the content wants. |
| `SizeConstraint.Min(n, inner)` | `inner`, but never below `n`. |
| `SizeConstraint.Max(n, inner)` | `inner`, but never above `n`. |

`Min` and `Max` wrap another constraint rather than replacing it, so they compose:
`SizeConstraint.Max(40, SizeConstraint.Auto)` is a content size capped at 40 columns.

Fixed sizes are taken out first, then what remains is divided among the flex weights. Two
children at `Flex(1)` and `Flex(3)` split the leftover one quarter to three quarters.

```csharp
new Container(Axis.Horizontal, [
    new Container(Axis.Vertical, width: SizeConstraint.Fixed(24), children: [sidebar]),
    new Container(Axis.Vertical, width: SizeConstraint.Flex(1),   children: [main]),
])
```

`Percent` and `Ratio` take a share of the container's whole extent along the axis, not of
what the fixed children leave over, and claim it in the same pass as `Fixed` children,
before the flex children share the rest. `Min` and `Max` fold over them as over `Fixed`.
`Percent(n)` is `Ratio(n, 100)`; `Percent` needs 0 to 100, `Ratio` a non-negative numerator
no larger than a positive denominator, or `ArgumentOutOfRangeException` is thrown.

If the claims add up to more than the container and any child is a percent or ratio, space
goes to the children in order until it runs out, as with measured children, and no
`LayoutConstraintException` is raised. Later children are clipped whatever their constraint:
`Percent(100)` before `Fixed(3)` leaves the fixed child 0. A direct child
of a scrolling container takes its share of the viewport, as a flex child does. Inside an
`Auto`-sized widget there is no whole to take a share of along the axis it is summing, or
where the space is unlimited, so a share measures as 0 there, as a flex child does.

## Auto needs IMeasurable

`Auto` asks the widget how big it wants to be, which only works if the widget can answer.
That is what <xref:ConsoleForge.Layout.IMeasurable> is for: one `Measure(availableWidth,
availableHeight)` method returning the size the content wants.

Widgets that implement it are marked in the [widget catalogue](widgets.md). **A widget that
does not implement `IMeasurable` treats `Auto` as `Flex(1)`** — it is not an error, and it
will not warn you, so if an `Auto` size behaves like a flex share, that is why.

### The flex-inside-auto trap

A flex child contributes nothing along the stacking axis. Flex means "fill what is left
over", which is not a content size — so an `Auto` container whose children are all flex
measures to **zero** along that axis and disappears:

```csharp
// Wrong: Auto height, but the child only knows how to fill.
new Container(Axis.Vertical, height: SizeConstraint.Auto, children: [
    new Container(Axis.Vertical, height: SizeConstraint.Flex(1), children: [body]),
])
```

Give the outer container a `Fixed` or `Flex` height instead, or give the child a size it can
actually report. Across the stacking axis the rule reverses: a flex child does take the full
width on offer, because that is what it will fill.

A scrollable container has no end for a flex child to fill to, so along the axis that scrolls
a flex child measures to nothing inside any `Auto` widget. An `Auto`-height `BorderBox` around
a `List` is then just its border. Give the list a height, such as
`SizeConstraint.Min(5, SizeConstraint.Flex(1))` or `SizeConstraint.Fixed(5)`.

## Margin and padding

Padding is space inside a widget's region; margin is space outside it. Both are enforced by
the layout engine, not drawn by the widget:

```csharp
Style.Default.Padding(1)          // all four sides
Style.Default.Padding(0, 2)       // vertical, horizontal
Style.Default.Margin(1, 2, 1, 2)  // top, right, bottom, left
```

A `BorderBox` insets its body by its border and padding together, and measures to at least
the width its title needs between the corners — so an `Auto` box never clips its own title.

## Gaps

`Container.Gap` leaves that many empty cells between each pair of neighbouring children
along the container's direction, and none before the first or after the last:

```csharp
new Container(Axis.Vertical, [header, body, footer]) { Gap = 1 }
```

Gaps come off the space before children are sized, so flex children share what fixed sizes
and gaps leave. `Percent` and `Ratio` stay a share of the container's whole extent. A child
of size zero still counts as a child and still has a gap on each side. `Measure` includes
the gaps, so an `Auto` container is as tall as its children and gaps together, and in a
scrollable container the gaps are part of the content and scroll with it.

When children and gaps together are longer than the container, they clip the way an
over-full layout does: children keep their size in order until the space runs out. Fixed
children that fit without the gaps but not with them throw `LayoutConstraintException`, as
any fixed layout that does not fit. The gap itself is not drawn; it shows the container's
own background. A negative `Gap` throws `ArgumentOutOfRangeException`.

## Justification

`Container.Justify` places the space its children leave unclaimed along the container's
direction. It is `Start` by default, which puts it all after the last child:

```csharp
new Container(Axis.Vertical, [body, help]) { Justify = Justify.SpaceBetween }
```

| `Justify` | Unclaimed space goes |
|---|---|
| `Start` | after the last child |
| `End` | before the first child |
| `Center` | half before, half after; an odd cell goes after |
| `SpaceBetween` | shared between neighbours; a single child stays at the start |
| `SpaceAround` | an equal share around each child, so the ends get half a share |

Only space nothing claims is placed. Flex children take what fixed sizes, measured sizes
and gaps leave, so a container with a flex child has nothing to justify; gaps stay between
neighbours and justification adds to them. Centring a fixed-size child is
`new Container(axis, [child]) { Justify = Justify.Center }` rather than a flex spacer on each
side. A scrollable container ignores `Justify`, since its content is not bound to its
height.

## Regions and rendering

Once sizes resolve, each widget gets an `IRenderContext` scoped to its `Region` and writes
cells into it. Two rules hold there:

- **Render must be free of side effects.** No writing to stdout or stderr, no mutating the
  model, no I/O. The renderer may skip a widget whose region and inputs have not changed.
- **A widget cannot draw outside its region.** `SubRenderContext` clips children, which is
  what makes `Container` scrolling and `Modal` layering work.

The renderer double-buffers and diffs per cell, with per-widget dirty tracking, so a frame
in which one character changed writes one character to the terminal.
