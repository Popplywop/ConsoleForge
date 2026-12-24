# Dialogs and popups

To draw one thing over another, put them in a `ZStack`. The last layer is on top:

```csharp
Confirming ? new ZStack([screen, dialog]) : screen
```

## Modal

A dialog in the middle of the screen:

```csharp
new Modal("Delete file?", body)
{
    DialogWidth  = 44,
    DialogHeight = 7,
    Backdrop = ModalBackdrop.Dim,   // fade what is behind it
}
```

`ShowBackdrop = true` blanks what is behind it instead, and also blocks clicks to it. With `Dim`, clicks still get through, so send input to the dialog in your model.

## Center

One child in the middle of its region:

```csharp
new Center(new TextBlock("Nothing here yet"), childWidth: 20, childHeight: 1)
```

Leave a size out to use the child's own.

## Popup

A box that hangs off something else: completions under the cursor, a menu under a button.

```csharp
new Popup(new BorderBox(body: new List(Words, Pick)), anchorKey: "editor")
{
    AnchorText  = (Text.CursorRow, WordStart),   // under this character
    ChildWidth  = 24,
    ChildHeight = 8,
}
```

**Where it goes:**

- Below its anchor, or above when there is no room below.
- Moved left as far as needed to stay on screen.
- Never over the anchor's own row, so you can see what you type.

**What to anchor to:**

| Set | Anchors to |
|---|---|
| `anchorKey` | The corner of the widget with that `FocusKey` |
| `anchorKey` and `AnchorText` | A line and column of a `TextArea`, wherever it has scrolled |
| `AnchorCol`, `AnchorRow` | A cell; with a key, an offset from it |

**Keys stay with the editor.** A popup never takes focus. Your model knows it is open, so it sends Up, Down, Enter and Escape to the list:

```csharp
KeyMsg { Key: ConsoleKey.UpArrow or ConsoleKey.DownArrow } k when Words.Count > 0 =>
    this with { Pick = Pick.HandleKey(k) },
```

> [!TIP]
> Anchor completions to the start of the word, not the cursor. The list then stays put while you type.

A `List` can't measure itself, so give its popup a size. The Gallery's TextArea page is a working example.
