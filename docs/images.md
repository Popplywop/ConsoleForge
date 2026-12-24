# Images

```csharp
var caps = TerminalCapabilities.Detect();   // once, before App.Run
new ImageWidget(pngBytes, caps)
```

Terminals with the Kitty graphics protocol show the real picture. The rest can show coloured half-blocks, if you give the widget pixels.

## Which data to give it

| | `PngData` | `RgbaData` |
|---|---|---|
| Kitty graphics | Real picture | Real picture |
| Other terminals | **Nothing** | Half-blocks |
| Accepts | PNG only; anything else throws | Pixels you decoded, from any format |

```csharp
new ImageWidget(new RgbaImageData(rgba, width, height), caps)
```

To cover every terminal, set `RgbaData`. With both set, Kitty terminals get the PNG, which is smaller to send.

## Upload before you show it

The first draw also uploads the picture, so it can appear a moment late, most visibly in tmux. Upload it when the bytes arrive instead:

```csharp
Cmd.Preload(KittyProtocol.CreatePayload(png, caps))
```

Only do this when `caps.SupportsKittyGraphics` is true.

## Inline apps

An app [drawn under the prompt](running.md#inline-under-the-prompt) can't use Kitty graphics. Give the widget RGBA data and `null` for the capabilities, and it draws half-blocks.

## A shelf of covers

`HorizontalShelf` is a row of image cards with captions that scrolls by page, for more covers than fit the screen. Set `CardWidth`, `CardHeight`, `SelectedIndex` and `ScrollOffset`; `PageOfItem` and `PageOffset` tell you where to scroll.
