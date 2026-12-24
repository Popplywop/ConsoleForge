# Inspector

See where every widget landed and what the last messages did. No code changes needed.

```bash
CONSOLEFORGE_INSPECT=1 dotnet run
```

Then press **F12** to show or hide it.

## What it shows

**Widget regions.** Each widget is marked at its corners and labelled:

```
┌TextInput 40x1 #name (+1)
```

That is the type, width x height, its `FocusKey`, and how many other widgets start at the same corner.

**Messages.** A panel at the bottom lists the last ten that reached `Update`, with the model properties each one changed, or `(no change)`.

## Good to know

- It only looks. It never sends a message or changes the model.
- While it is enabled, `Update` never sees a plain F12. With Shift, Alt or Ctrl it does.
- It compares top-level properties. A change inside a list that keeps its reference isn't reported.
- The variable is read when `App.Run` starts and must be exactly `1`. Without it, the inspector costs nothing.
