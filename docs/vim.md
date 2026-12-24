# Vim keys

`VimState` adds Vim editing to any `TextArea`. It holds the text, the mode, the registers and the scroll position. You keep it in the model and draw a normal `TextArea`.

<!-- doccheck: snippet -->
```csharp
sealed record Editor(VimState Vim) : IModel
{
    public Step Update(IMsg msg)
    {
        // Paging and scrolling need the editor's height.
        if (msg is RegionChangedMsg { FocusKey: "editor" } r)
            return (this with { Vim = Vim.WithViewport(r.Region.Height) }, null);
        if (msg is not KeyMsg key) return (this, null);

        var (vim, cmd, ex) = Vim.HandleKey(key);
        var next = this with { Vim = vim };
        return ex?.Kind switch
        {
            VimExKind.Quit => (next, Cmd.Quit()),
            VimExKind.Write => (next, cmd),        // save the file here
            _ => (next, cmd),
        };
    }

    public IWidget View() => new Container(Axis.Vertical,
    [
        new TextArea(Vim.DisplayText, Vim.ScrollRow)
        {
            HasFocus = true, FocusKey = "editor",
            CursorShape = Vim.CursorShape, SelectionEnd = Vim.HighlightEnd,
        },
        new TextBlock(Vim.Prompt is { } prompt ? $"{prompt}{Vim.CommandLine}" : $"{Vim.Label} {Vim.PendingKeys}")
            { Height = SizeConstraint.Fixed(1) },
    ]);
}
```

`HandleKey` returns three things: the next state, a clipboard command (or null), and an ex command if the user ran one.

## What works

| | |
|---|---|
| **Modes** | Normal, Insert, Visual (`v`), Visual line (`V`), `:` and `/` `?` |
| **Motions** | `h j k l` `w b e` `W B E` `0 ^ $` `gg G` `f F t T` `; ,` `n N` `%` `{ }`, all with counts |
| **Operators** | `d c y > <` with a motion, an object, doubled (`dd`) or on a selection; `x X D C s S Y` |
| **Text objects** | Words, quotes, brackets and paragraphs: `ciw` `di"` `ya(` `dap` |
| **Other** | `p P` `u` Ctrl+R `.` `r` `J` `i a I A o O`, with counts where Vim has them |
| **Paging** | Ctrl+D/U/F/B/E/Y, `H M L`, `zz zt zb` |

**Not there:** named registers, macros, marks, Visual block, `~`, regular expressions, ranges in `:`.

## Ex commands are yours

You own the file, so saving and quitting are up to you:

| Typed | `ex` |
|---|---|
| `:w` | `Kind = Write` |
| `:q`, `:q!` | `Kind = Quit`; `Force` is true with `!` |
| `:wq`, `:x` | `Kind = WriteQuit` |
| `:foo bar` | `Kind = Unknown`, `Name = "foo"`, `Args = "bar"` |

`Unknown` is how you add your own. `:42` just moves the cursor.

## Options

| Property | Default | Does |
|---|---|---|
| `SyncClipboard` | off | Yanks and deletes also go to the system clipboard |
| `AutoIndent` | off | A new line keeps the indent of the one before |
| `IndentUnit` | 4 spaces | What `>` adds. Also the tab width; use `"\t"` for tabs |
| `ExpandTab` | on | Tab and Backspace [move by tab stops](text-editing.md#tab) with spaces |

## Good to know

- **Undo:** each command is one step, and so is a whole stay in Insert mode.
- **Paste:** pass a `PasteMsg` to `Vim.Paste(text)`.
- **Scrolling:** `ScrollRow` is the only copy. Don't use `ComputeScrollRow` as well.
- **Search** ignores case unless you type a capital letter.
- **`%` and brackets** don't skip strings or comments.
