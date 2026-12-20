# Keyboard

ConsoleForge reads input as raw bytes and decodes them itself, on every platform, so the
same key produces the same `KeyMsg` on Linux, macOS and Windows — modified keys such as
Ctrl+PageUp or Shift+F5 included. Keys reach your model through `Update` like any other
message; `KeyMap` turns them into your own messages without a switch statement.

## Binding keys with `KeyMap`

A `KeyMap` maps keys to the messages your `Update` already handles:

```csharp
static readonly KeyMap SidebarKeys = new KeyMap()
    .On(ConsoleKey.UpArrow,   () => new NavUpMsg())
    .On(ConsoleKey.DownArrow, () => new NavDownMsg())
    .On(ConsoleKey.Enter,     () => new SelectMsg())
    .On('?',                  () => new ShowHelpMsg())
    .On(KeyPattern.WithCtrl(ConsoleKey.C), Cmd.Quit());

// In Update: run a key's command, or translate the key and handle the message it stands for.
if (SidebarKeys.Command(msg) is { } cmd) return (this, cmd);
if (SidebarKeys.Handle(msg) is { } action) msg = action;
```

A key bound to a command, such as `Cmd.Quit()`, is not a message, so `Handle` returns null for
it and `Command` returns the command. Binding a key to `new QuitMsg()` instead would not quit:
`Handle` only renames the message inside `Update`, and the loop never sees it.

`globalKeys.Merge(pageKeys)` combines maps; the first map's bindings take priority.

### Keys and characters

`KeyPattern` matches a key in one of two ways, and the choice matters for anything
printable.

- **By key:** `Of`, `Plain`, `WithCtrl`, `WithAlt` and `WithShift` match a `ConsoleKey` with
  the named modifiers. Use these for keys that produce no character: arrows, Enter, Tab,
  Escape, function keys.
- **By character:** `OfChar` — or the `On(char, …)` shorthand — matches the character the
  terminal produced. Use this for printable keys. It does not assume a keyboard layout: `?`
  is `Shift+Oem2` on a US keyboard and somewhere else on a German or French one, but it is
  `'?'` on all of them. It is case-sensitive, so `'n'` and `'N'` are separate bindings.

Shift is ignored for a character pattern, since it was already used to produce the
character. Ctrl and Alt must be absent: Ctrl+letter arrives as a control character, and
Alt+key is a binding of its own.

## Help text from the same bindings

A `KeyBinding` holds its key patterns together with the help text that describes them, so
the keys a map handles and the keys a `HelpBar` lists cannot drift apart. Whether a binding
is enabled is part of its value: derive it from the model with `with`, rather than toggling
it.

<!-- doccheck: snippet -->
```csharp
public sealed record SaveMsg : IMsg;

public static class EditorKeys
{
    public static readonly KeyBinding Quit =
        new("q", "quit", KeyPattern.OfChar('q'), KeyPattern.WithCtrl(ConsoleKey.C));
    public static readonly KeyBinding Save =
        new("ctrl+s", "save", KeyPattern.WithCtrl(ConsoleKey.S));

    // Build the map from the model's state; Save is only live while there is something to save.
    public static KeyMap For(bool isDirty) => new KeyMap()
        .On(Quit, Cmd.Quit())
        .On(Save with { Enabled = isDirty }, () => new SaveMsg());

    // In View: renders "q quit · ctrl+s save", or just "q quit" when nothing is dirty.
    public static IWidget Help(bool isDirty) => new HelpBar(For(isDirty).Bindings);
}
```

A disabled binding matches nothing and is left out of the help. When the help does not fit
its width, entries are dropped from the end and replaced by `…`.

## A command palette

`CommandPaletteState` turns a `KeyMap` into a searchable list of what the keys do. Like every
reducer here it is a value in your model: you open it, route keys to it while it is open, and
draw it with `CommandPalette`, usually inside a `Modal`. There is no overlay and no state in
the widget.

<!-- doccheck: snippet -->
```csharp
public sealed record SaveMsg : IMsg;

public sealed record Editor(bool IsDirty = true, bool Saved = false, CommandPaletteState? Palette = null) : IModel
{
    static readonly KeyBinding OpenPalette = new("ctrl+p", "commands", KeyPattern.WithCtrl(ConsoleKey.P));
    static readonly KeyBinding Save = new("ctrl+s", "save", KeyPattern.WithCtrl(ConsoleKey.S));
    static readonly KeyBinding Quit = new("q", "quit", KeyPattern.OfChar('q'));

    // The palette lists what this map lists: a disabled or undescribed binding is left out.
    KeyMap Keys => new KeyMap()
        .On(Save with { Enabled = IsDirty }, () => new SaveMsg())
        .On(Quit, Cmd.Quit());

    public Step Update(IMsg msg)
    {
        // While it is open the palette takes every key. Enter hands back the command the
        // chosen key would have run, and Next is null once it has closed.
        if (Palette is { } palette && msg is KeyMsg k)
        {
            var (next, cmd) = palette.Handle(k);
            return (this with { Palette = next }, cmd);
        }

        if (msg is KeyMsg open && OpenPalette.Matches(open))
            return (this with { Palette = CommandPaletteState.From(Keys) }, null);

        if (Keys.Command(msg) is { } command) return (this, command);
        if (Keys.Handle(msg) is { } action) msg = action;
        return msg is SaveMsg ? (this with { Saved = true, IsDirty = false }, null) : (this, null);
    }

    public IWidget View()
    {
        var screen = new TextBlock(Saved ? "saved" : "edit me");
        return Palette is { } p
            ? new ZStack([screen, new Modal(
                title: " Commands ",
                body: new CommandPalette(p),
                dialogWidth: 44,
                dialogHeight: p.Selection.ViewportHeight + 3)])   // border, query row, rows
            : screen;
    }
}
```

- **What is listed.** The bindings registered through the `KeyBinding` overloads of `KeyMap`
  (`KeyMap.Actions`) that are enabled and have a non-blank description, in registration order.
  For commands with no key, build the state from `CommandPaletteEntry` values instead.
- **Matching.** The query is split on whitespace; an entry matches when every word occurs,
  ignoring case, in its description or its key label. Matches stay in registration order, so the
  list does not reshuffle as you type, and the highlight returns to the first match.
- **Keys.** Up, Down, PageUp and PageDown move the highlight, Enter chooses, Escape closes,
  and everything else edits the query as `TextInputState` does.
- **Choosing** returns the command the key itself would have run and closes the palette. A
  binding on a message factory yields a command delivering that message; one whose factory
  takes the `KeyMsg` is handed a key synthesized from the binding's first pattern.

## The Kitty keyboard protocol

Where the terminal supports the
[Kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/) — Kitty,
Ghostty, foot, Alacritty, and WezTerm with `enable_kitty_keyboard` — ConsoleForge turns it
on automatically. Escape then arrives without a timeout, and chords that legacy terminals
cannot express — Ctrl+Enter, Shift+Enter, Ctrl+Tab, Ctrl+I as distinct from Tab — arrive as
ordinary `KeyMsg`s with the right modifiers. Other terminals use the legacy encodings, which
are decoded as before.

To opt out, pass your own terminal, and dispose of it yourself, since `App.Run` only
restores a terminal it created:

```csharp
using var terminal = new AnsiTerminal { KittyKeyboard = false };
await App.Run(model, terminal);
```

Replies the terminal sends to queries — capability probes, Kitty graphics acknowledgements —
are decoded and kept from your model, so they never arrive as keystrokes.

## Pasting

Bracketed paste is opt-in, because your model has to handle the message it produces:

```csharp
await App.Run(model, enableBracketedPaste: true);

// In Update — one message for the whole paste, so a pasted newline cannot press Enter:
case PasteMsg paste => (this with { Input = Input.Insert(paste.Text) }, null),
```

Without it, a paste arrives as one `KeyMsg` per character.

## Window focus

Focus reporting is opt-in too. With it, the model hears when the terminal window gains or
loses focus, which is the moment to pause a spinner or a poll:

```csharp
await App.Run(model, enableFocusReporting: true);

// In Update:
case TerminalFocusChangedMsg focus => (this with { WindowFocused = focus.Focused }, null),
```

A terminal without support sends nothing, so assume the window is focused until a message
says otherwise. tmux needs `set -g focus-events on`. This is unrelated to
`FocusRequestedMsg`, which moves focus between widgets.

## Windows

Windows decodes the same VT input as Unix, so key values match the other platforms rather
than Win32 virtual-key codes. Punctuation keeps its `Character` but may carry a different
`Key` than it did before 0.5.0 — `/` is `ConsoleKey.Divide`, not `Oem2` — and number-pad
digits arrive as digits. Bindings made with `OfChar` are unaffected; see
[Upgrading to 0.5](upgrading-to-0.5.md).

Consoles that cannot provide VT input (Windows before 10 version 1809) fall back to reading
the console's key records, which covers arrows, function keys and Alt+key.
