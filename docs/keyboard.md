# Keyboard and mouse

Keys arrive in `Update` as `KeyMsg`, the same on Linux, macOS and Windows.

## Key maps

A `KeyMap` turns keys into your own messages, so `Update` doesn't fill up with key checks:

```csharp
static readonly KeyMap Keys = new KeyMap()
    .On(ConsoleKey.UpArrow,   () => new NavUpMsg())
    .On(ConsoleKey.DownArrow, () => new NavDownMsg())
    .On('?',                  () => new ShowHelpMsg())
    .On(KeyPattern.WithCtrl(ConsoleKey.C), Cmd.Quit());

// At the top of Update:
if (Keys.Command(msg) is { } cmd) return (this, cmd);     // keys bound to a command
if (Keys.Handle(msg) is { } action) msg = action;         // keys bound to a message
```

`globalKeys.Merge(pageKeys)` combines two maps. The first one wins.

> [!WARNING]
> To quit, bind `Cmd.Quit()`, not `new QuitMsg()`. A message from `Handle` stays inside your `Update`, so the app would never see it.

### Key or character?

| Binding | Use for | Example |
|---|---|---|
| By key | Arrows, Enter, Tab, F-keys, Ctrl and Alt chords | `KeyPattern.WithCtrl(ConsoleKey.S)` |
| By character | Letters and symbols | `.On('?', …)` |

Bind symbols by character. `?` is on a different key on a German keyboard, but it is still `'?'`. Characters are case-sensitive: `'n'` and `'N'` are two bindings.

## A help bar for free

A `KeyBinding` holds the keys and their description together, so the help can't go out of date:

<!-- doccheck: snippet -->
```csharp
public sealed record SaveMsg : IMsg;

public static class EditorKeys
{
    static readonly KeyBinding Quit = new("q", "quit", KeyPattern.OfChar('q'));
    static readonly KeyBinding Save = new("ctrl+s", "save", KeyPattern.WithCtrl(ConsoleKey.S));

    public static KeyMap For(bool isDirty) => new KeyMap()
        .On(Quit, Cmd.Quit())
        .On(Save with { Enabled = isDirty }, () => new SaveMsg());

    // Draws "q quit · ctrl+s save", or just "q quit" when there is nothing to save.
    public static IWidget Help(bool isDirty) => new HelpBar(For(isDirty).Bindings);
}
```

A disabled binding does nothing and isn't listed.

## A command palette

The same key map can become a searchable list of commands:

<!-- doccheck: snippet -->
```csharp
public sealed record SaveMsg : IMsg;

public sealed record Editor(bool Saved = false, CommandPaletteState? Palette = null) : IModel
{
    static readonly KeyMap Keys = new KeyMap()
        .On(new KeyBinding("ctrl+s", "save", KeyPattern.WithCtrl(ConsoleKey.S)), () => new SaveMsg())
        .On(new KeyBinding("q", "quit", KeyPattern.OfChar('q')), Cmd.Quit());

    public Step Update(IMsg msg)
    {
        // While open, the palette takes every key. Enter returns the chosen command;
        // next is null once it has closed.
        if (Palette is { } palette && msg is KeyMsg k)
        {
            var (next, cmd) = palette.Handle(k);
            return (this with { Palette = next }, cmd);
        }

        if (msg is KeyMsg { Key: ConsoleKey.P, Ctrl: true })
            return (this with { Palette = CommandPaletteState.From(Keys) }, null);

        if (Keys.Command(msg) is { } command) return (this, command);
        if (Keys.Handle(msg) is { } action) msg = action;
        return (msg is SaveMsg ? this with { Saved = true } : this, null);
    }

    public IWidget View()
    {
        var screen = new TextBlock(Saved ? "saved" : "edit me");
        return Palette is { } p
            ? new ZStack([screen, new Modal(" Commands ", new CommandPalette(p),
                dialogWidth: 44, dialogHeight: p.Selection.ViewportHeight + 3)])
            : screen;
    }
}
```

- Every word typed must appear in the description or the key.
- Only enabled bindings with a description are listed. For commands without a key, build the state from `CommandPaletteEntry` values.

## Mouse

```csharp
await App.Run(model, enableMouse: true);
```

| Action | What your model gets |
|---|---|
| Click on a widget with a `FocusKey` | `FocusRequestedMsg`, which `FocusState` handles |
| Any click, release or movement | `MouseMsg` with the button, column and row |
| Wheel | `MouseMsg` with `ScrollUp` or `ScrollDown` |

A key map can take the wheel too:

```csharp
.OnScroll(m => m.Button == MouseButton.ScrollUp ? new NavUpMsg() : new NavDownMsg())
```

To select a list row with a click, see [List](widgets.md#list).

## Paste

```csharp
await App.Run(model, enableBracketedPaste: true);

// in Update:
PasteMsg paste => this with { Input = Input.Insert(paste.Text) },
```

The whole paste is one message, so a line break in it can't press Enter. Without this option, a paste arrives as separate key presses.

## Window focus

```csharp
await App.Run(model, enableFocusReporting: true);

// in Update:
TerminalFocusChangedMsg focus => this with { WindowFocused = focus.Focused },
```

Useful for pausing work in the background. Not every terminal sends it, so assume you have focus until told otherwise. tmux needs `set -g focus-events on`.

## Which keys can I use?

Older terminals can't tell some keys apart: Ctrl+I is Tab, and Ctrl+Enter is Enter.

Terminals with the [Kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/) can, and ConsoleForge turns it on by itself. Kitty, Ghostty, foot, Alacritty and WezTerm (with `enable_kitty_keyboard`) have it.

**Give important commands a second key** that works everywhere, such as an F-key.

To turn the protocol off, pass your own terminal and dispose of it:

```csharp
using var terminal = new AnsiTerminal { KittyKeyboard = false };
await App.Run(model, terminal);
```
