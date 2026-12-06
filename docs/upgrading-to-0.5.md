# Upgrading to 0.5

0.5.0 has two breaking changes and two behaviour changes worth checking for. Everything else
in the release is additive or a fix; the [changelog](../CHANGELOG.md) lists all of it.

## Images: `PngData` must be a PNG

`ImageWidget.PngData` and `KittyProtocol.CreatePayload(byte[], …)` now throw
`ArgumentException` for bytes that do not start with the PNG signature.

Before, any bytes were sent to the terminal declared as PNG. JPEG happened to draw on
WezTerm, which inspects the content, and drew nothing at all on kitty or Ghostty — with no
error, because the framework asks the terminal not to reply. If your images come from a
server that returns JPEG, you were relying on that.

To fix it, do one of these:

- **Decode the image yourself** with whatever image library you already use, and pass the
  pixels as `RgbaData`. On a Kitty terminal they are sent compressed; elsewhere they are
  drawn as half-blocks:

  ```csharp
  var image = new ImageWidget(new RgbaImageData(rgba, width, height), caps);
  ```

- **Ask the source for PNG**, if it can return one. It is usually larger to fetch than
  JPEG, but smaller to send to the terminal than raw pixels.

`KittyProtocol.IsPng(bytes)` applies the same test the framework does, if you need to
decide before building the widget.

## Windows: key values match Unix

Windows input is now decoded the same way as on Linux and macOS, rather than through Win32
virtual-key codes. Two things change for a Windows user:

- **Punctuation** keeps its `Character`, but its `Key` can differ from what it was: `/` is
  now `ConsoleKey.Divide` rather than `ConsoleKey.Oem2`. A binding such as
  `KeyPattern.WithShift(ConsoleKey.Oem2)` for `?` no longer matches.
- **Number-pad digits** arrive as digits.

Bind printable keys by character, which works on every platform and keyboard layout:

```csharp
// Before — matches '?' only on a US layout, and no longer on Windows:
.On(KeyPattern.WithShift(ConsoleKey.Oem2), () => new ShowHelpMsg())

// After:
.On('?', () => new ShowHelpMsg())
```

Arrows, Enter, Tab, Escape and function keys are unaffected. See [Keyboard](keyboard.md).

## Behaviour changes

- **Backspace's `KeyMsg.Character`** is `'\b'` on every platform. It was `'\x7f'` on Unix.
  Code that matches `ConsoleKey.Backspace` is unaffected; code that compared the character
  needs `'\b'`.
- **`TerminalCapabilities.Detect()` asks the terminal** whether it supports Kitty graphics,
  rather than reading environment variables only. Call it once at startup, before
  `App.Run`: once an app is running and reading input, the terminal cannot be asked, and
  `Detect()` falls back to the environment. `TerminalCapabilities.FromEnvironment()` gives
  the old behaviour.
