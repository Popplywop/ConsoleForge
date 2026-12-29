# Layout

Stack children in a `Container`, and give each a `Width` and `Height`:

```csharp
new Container(Axis.Horizontal, [
    new Container(Axis.Vertical, width: SizeConstraint.Fixed(24), children: [sidebar]),
    new Container(Axis.Vertical, width: SizeConstraint.Flex(1),   children: [main]),
])
```

## Sizes

| `SizeConstraint` | Means |
|---|---|
| `Fixed(24)` | Exactly 24 columns or rows |
| `Flex(1)` | A share of what is left over |
| `Percent(30)` | 30% of the whole container |
| `Ratio(1, 3)` | A third of the whole container |
| `Auto` | As big as the content |
| `Min(10, inner)` | `inner`, but at least 10 |
| `Max(40, inner)` | `inner`, but at most 40 |

`Min` and `Max` wrap any other size: `Max(40, Auto)` is content capped at 40.

**The order:** fixed, percent, ratio and auto children are sized first. Flex children split the rest by weight, so `Flex(1)` beside `Flex(3)` gets a quarter of it.

**When it doesn't fit:**

- Fixed children that can't fit are cut in a running app: space goes to children in order until it runs out. `LayoutEngine.Resolve`, for tests, throws `LayoutConstraintException` instead.
- With a percent or ratio child among them, space goes to children in order until it runs out, and later ones are cut.

## Spacing

```csharp
new Container(Axis.Vertical, [header, body, footer]) { Gap = 1 }
new Container(Axis.Vertical, [body, help]) { Justify = Justify.SpaceBetween }

Style.Default.Padding(1)           // inside, all sides
Style.Default.Padding(0, 2)        // vertical, horizontal
Style.Default.Margin(1, 2, 1, 2)   // outside: top, right, bottom, left
```

`Justify` places space nobody claimed:

| `Justify` | Free space goes |
|---|---|
| `Start` | After the last child (the default) |
| `End` | Before the first |
| `Center` | Half on each side |
| `SpaceBetween` | Between children |
| `SpaceAround` | Around each child |

It has no effect when there is a flex child, which takes all the free space, or in a scrollable container.

## Scrolling

```csharp
new Container(Axis.Vertical, children, scrollable: true) { ScrollOffset = Offset }
```

Children keep their own size and may run past the edge. The offset is clamped for you, so the model can add to it without knowing how long the content is.

Lists, tables, trees and text areas scroll by themselves. You don't need this for them.

## Auto: sizing to content

`Auto` asks the widget how big it wants to be. These can answer: `TextBlock`, `Button`, `Spinner`, `HelpBar`, `CommandPalette`, `BorderBox`, `Container`, `ZStack` and `HorizontalShelf`.

> [!IMPORTANT]
> Any other widget treats `Auto` as `Flex(1)`, without a warning. If an `Auto` size acts like a flex share, this is why.

To support it in your own widget, implement `IMeasurable`:

```csharp
Size Measure(int availableWidth, int availableHeight);
```

Keep it pure and cheap, and never ask for more than was offered.

### The empty box

This draws nothing:

```csharp
// Wrong: the box asks its child for a height, and the child says "whatever is left".
new Container(Axis.Vertical, height: SizeConstraint.Auto, children: [
    new Container(Axis.Vertical, height: SizeConstraint.Flex(1), children: [body]),
])
```

A flex child has no size of its own, so an `Auto` parent collapses. The same happens to an `Auto` box around a `List` in a scrolling container. Give one of them a real size, such as `Fixed(5)` or `Min(5, Flex(1))`.

## Regions

Once sizes are known, each widget draws into its own region and can't draw outside it. Give a widget a `FocusKey` and your model is told its region with `RegionChangedMsg` whenever it moves or resizes.
