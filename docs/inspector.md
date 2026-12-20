# Inspector

The inspector is a debugging overlay built into the framework. It shows where every widget
was placed and what the last few messages did to the model, and it never changes either.

## Turning it on

Set `CONSOLEFORGE_INSPECT=1` in the environment of the process that calls `App.Run`:

```bash
CONSOLEFORGE_INSPECT=1 dotnet run
```

The variable is read once, when `App.Run` starts. Only the value `1` enables it. Once
enabled, **F12** shows and hides the overlay; it starts hidden. No code in the app changes.

## What it shows

**Widget regions.** Every widget in the frame gets a `┌` at the top-left corner of its
region and a `┘` at the bottom-right, with a label after the first: the widget's type name,
its size as `width x height`, and `#key` when it has a `FocusKey`. Labels are cut at the
widget's own width, so a small widget shows only the start of its label. Widgets that share
a top-left corner, such as a container and its first child, share one label: the innermost
widget's, with `(+n)` counting the widgets around it at that corner.

**Message log.** A panel along the bottom edge lists the last ten messages that reached
`Update`, oldest first. Each line is `#n MessageType: Prop, Prop`: the sequence number, the
message's type name, and the names of the model's public top-level properties whose values
differ between the model before `Update` and the one it returned (compared with `Equals`).
A message that left the model alone shows `(no change)`. Messages the framework handles
itself and never delivers to `Update` are not listed.

The log records from the start of the run, so opening the overlay shows what already
happened.

## What it does not do

- It is read-only. It sends no message to `Update` and does not change the model.
- F12 is consumed while the inspector is enabled, so `Update` never sees it. F12 with
  Shift, Alt or Ctrl held is not the toggle and reaches the app. A message filter given to
  `App.Run` still sees F12 before the inspector takes it.
- Without `CONSOLEFORGE_INSPECT=1`, F12 reaches the app like any key and nothing is drawn.
  A frame then costs one null check: no reflection, no allocation.
- Only top-level properties are compared. A change inside a list that keeps the same
  reference is not reported; a nested record that is replaced is, under the property's name.
