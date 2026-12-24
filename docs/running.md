# Ways to run an app

`App.Run` takes the whole screen by default. Everything here is an option on top.

## Inline, under the prompt

For progress views, prompts and pickers:

```csharp
await App.Run(model, viewport: Viewport.Inline());                  // as tall as its content
await App.Run(model, viewport: Viewport.Inline(height: 3));         // always three rows
await App.Run(model, viewport: Viewport.Inline(clearOnExit: true)); // leaves nothing behind
```

`Cmd.Println` prints a permanent line above it:

```csharp
return (this with { Done = Done + 1 }, Cmd.Println($"✓ {step}"));
```

- The last frame stays in the scrollback unless you set `clearOnExit`.
- `Cmd.Println` does nothing in full screen, so one model can run both ways.
- Inline there is no mouse, and images need [half-block mode](images.md#inline-apps).

## Hot reload

```bash
dotnet watch run
```

Edit `View`, `Update` or a widget's `Render`, and the running app redraws with the same model.

Some edits can't be applied in place, such as a new field on a record. `dotnet watch` then restarts the app. Run `dotnet watch --quiet run` if its status line gets in the way.

## Filter messages

A `filter` sees each message before `Update`. Return it, return another, or return null to drop it. The usual reason is to ask before quitting:

```csharp
await App.Run(model, filter: (m, msg) =>
    msg is QuitMsg && ((Editor)m).Dirty ? new ConfirmQuitMsg() : msg);
```

It must be pure. Messages the framework handles itself, such as batches, never reach it.

## Logging

`Console.WriteLine` would corrupt the screen, so log to a file and follow it from another terminal:

```csharp
using var log = TraceLog.ToFile("app.log");
Trace.WriteLine("starting");
await App.Run(model);
```

```bash
tail -f app.log
```

A write that fails is dropped, so logging never ends the app. A path that can't be opened throws at once. With `Microsoft.Extensions.Logging`, use any file provider.

## One native file

Compile your app ahead of time, and people can run it without installing .NET. Add this to your project file:

```xml
<PublishAot>true</PublishAot>
```

Then publish once for each system, on that system:

```bash
dotnet publish -c Release -r linux-x64     # or win-x64, osx-arm64
```

- **Size:** a small app is about 4 MB. [Kiln](https://github.com/Popplywop/kiln), with SQL Server's client and parser inside, is a 12 MB download.
- **You need** a C compiler: clang on Linux, the Visual Studio C++ tools on Windows, Xcode's command line tools on macOS.
- **ConsoleForge is ready for it.** CI compiles an app natively on Linux and Windows and runs it.
- **Your own code** has to be too. `System.Text.Json` needs a [source-generated context](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/source-generation), and any warning about AOT or trimming when you publish is worth fixing.

## Over SSH or a socket

Give `AnsiTerminal` streams, and an app runs on any connection:

```csharp
var terminal = new AnsiTerminal(new AnsiTerminalOptions
{
    Output  = channel,
    Input   = channel,
    GetSize = () => new Size(cols, rows),
    // What the client can show. Left out, it is 16 colours.
    ColorProfile = ColorProfiles.FromEnvironment(remoteTerm, remoteColorTerm),
});

using (terminal) await App.Run(model, terminal);
```

- **Resizing:** update what `GetSize` returns, then call `terminal.NotifyResize(cols, rows)`.
- **Colours** never come from the server's own `TERM`; it describes the wrong machine.
- **Streams** are yours to close. `Dispose` only stops reading.
- **Images:** ask the client before `App.Run` with `TerminalCapabilities.Detect(terminal, fallback)`. If it doesn't answer, `fallback` is used.

The [SocketServer sample](https://github.com/Popplywop/ConsoleForge/tree/main/samples/ConsoleForge.SocketServer) puts it all together.

## See what's going on

Set `CONSOLEFORGE_INSPECT=1` and press F12 for the [inspector](inspector.md).
