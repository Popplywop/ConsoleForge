# Styling and themes

A `Style` is a value. Every method returns a new one:

```csharp
Style.Default
    .Foreground(Color.FromHex("#FF5733"))
    .Background(Color.Blue)
    .Bold()
    .Padding(1, 2)
    .Border(Borders.Rounded)
```

Set only what you need. The rest comes from the theme, so your app follows when the theme changes.

## Themes

```csharp
await App.Run(model, theme: Theme.Dracula);
```

| Theme | Background | Accent |
|---|---|---|
| `Theme.Dark` | `#1C1C1C` | Teal |
| `Theme.Light` | `#F0F0F0` | Blue |
| `Theme.Dracula` | `#282A36` | Purple |
| `Theme.Nord` | `#2E3440` | Teal |
| `Theme.Monokai` | `#272822` | Green |
| `Theme.TokyoNight` | `#1A1B26` | Blue |
| `Theme.Adaptive` | The terminal's own | Follows light or dark |

Switch while running by sending a message:

```csharp
return (this with { ThemeIndex = next }, Cmd.Msg(new ThemeChangedMsg(newTheme)));
```

Use a theme's colours in your own drawing: `theme.Accent()`, `AccentStyle()`, `MutedStyle()`, `Success()`, `Warning()`, `Error()`, `Bg()`.

## Light and dark terminals

One colour for each, chosen when it is drawn:

```csharp
Color.Adaptive(light: Color.FromHex("#666666"), dark: Color.FromHex("#999999"))
```

The background is read once, when the app starts. A terminal that doesn't answer counts as **dark**. To decide yourself, pass `hasDarkBackground` to `App.Run`.

## Links

```csharp
var link = Style.Default.Link("https://example.com").Underline();
new TextBlock(StyledText.Of("Read ", new StyledSpan("the docs", link)));
```

- Works in Kitty, WezTerm, iTerm2, Ghostty, Windows Terminal and others. Elsewhere it is plain text.
- The address must be absolute; a file needs `file:///`.
- Links are not underlined unless you ask.

## Underlines

`Underline()` is a plain line. `Underline(UnderlineStyle.Curly)`, `Double`, `Dotted` and `Dashed` need a terminal that supports them; below 256 colours they are drawn plain.

## Highlights

Selections and matches are drawn as **backgrounds**, as in Vim, so text keeps its own colours.

| Theme member | Used for |
|---|---|
| `SelectionStyle` | Selected text |
| `SearchMatchStyle`, `CurrentSearchMatchStyle` | Search matches |
| `CursorLineStyle` | The cursor's line in a `TextArea` |
| `SelectedRowStyle` | The selected row of a `List`, `Table`, `Tree` or palette |
| `SelectedRowInactiveStyle` | The same, without focus |
| `SelectedCellStyle` | A table's cell cursor |

On a 16-colour terminal a faint background can't be seen, so these fall back to reverse video or an underline.

If you draw rows yourself, ask the theme so yours match:

```csharp
var row = ctx.Theme.ResolveSelectedRow(active: HasFocus, ctx.ColorProfile);
```

`ResolveSelection`, `ResolveSearchMatch`, `ResolveCurrentSearchMatch`, `ResolveCursorLine` and `ResolveSelectedCell` work the same way.

## Testing a style

Styles can be read back, so a test needs no escape codes: `Fg`, `Bg`, `IsBold`, `IsFaint`, `IsItalic`, `IsUnderline`, `UnderlineKind`, `IsStrikethrough`, `IsBlink` and `IsReverse`.
