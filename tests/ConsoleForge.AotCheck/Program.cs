using System.IO.Pipes;
using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;
using List = ConsoleForge.Widgets.List;

// The inspector reads the model by reflection, the one place ConsoleForge does.
Environment.SetEnvironmentVariable("CONSOLEFORGE_INSPECT", "1");

// The runtime lists its assemblies here; a native program has none.
Console.WriteLine(AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is null ? "running as native code" : "running on the JIT: publish it to check native code");

using var keys = new AnonymousPipeServerStream(PipeDirection.Out);
using var input = new AnonymousPipeClientStream(PipeDirection.In, keys.ClientSafePipeHandle);
var screen = new Capture();
using var terminal = new AnsiTerminal(new AnsiTerminalOptions
{
    Output = screen,
    Input = input,
    GetSize = () => new Size(100, 40),
    ColorProfile = ColorProfile.TrueColor,
    HasDarkBackground = true,
});

var run = App.Run(new CheckModel(), terminal, Theme.Dracula);
var failed = 0;

await Expect("first frame", "", "Native check");
await Expect("a command's message", "", "loaded=42");
await Expect("a System.Reactive timer", "", "ticks=3");
await Expect("a decoded key", "p", "count=1");
await Expect("the command palette", "\x10", "raise the count");
await Expect("closing it with Escape", "\x1b", "palette=closed");
await Expect("the inspector's model properties", "p\x1b[24~", "KeyMsg: Count");

Send("q");
var ended = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(20))) == run;
if (ended) await run;
Report("quitting", ended);
return failed == 0 ? 0 : 1;

void Send(string text) { keys.Write(Encoding.UTF8.GetBytes(text)); keys.Flush(); }

// Send the keys, then wait for the text to be drawn.
async Task Expect(string what, string send, string text)
{
    if (send.Length > 0) Send(send);
    var deadline = DateTime.UtcNow.AddSeconds(20);
    while (!screen.Contains(text) && !run.IsCompleted && DateTime.UtcNow < deadline) await Task.Delay(20);
    if (run.IsFaulted) Console.WriteLine(run.Exception);
    Report(what, screen.Contains(text));
}

void Report(string what, bool ok)
{
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  {what}");
}

internal sealed record LoadedMsg(int Value) : IMsg;
internal sealed record TickMsg : IMsg;
internal sealed record RaiseMsg : IMsg;

internal sealed record CheckModel(
    int Count = 0, int Loaded = 0, int Ticks = 0, CommandPaletteState? Palette = null, bool Closed = false) : Model, IHasSubscriptions
{
    private static readonly KeyMap Keys = new KeyMap()
        .On(new KeyBinding("p", "raise the count", KeyPattern.OfChar('p')), () => new RaiseMsg())
        .On(new KeyBinding("q", "quit", KeyPattern.OfChar('q')), Cmd.Quit());

    public override ICmd? Init() => Cmd.Run(async ct => { await Task.Delay(10, ct); return new LoadedMsg(42); });

    public IReadOnlyList<(string Key, ISub Sub)> Subscriptions() =>
        Ticks < 3 ? [("tick", Sub.Interval(TimeSpan.FromMilliseconds(20), _ => new TickMsg()))] : [];

    public override Step Update(IMsg msg)
    {
        if (Palette is { } palette && msg is KeyMsg typed)
        {
            var (next, cmd) = palette.Handle(typed);
            return (this with { Palette = next, Closed = next is null }, cmd);
        }
        if (msg is KeyMsg { Key: ConsoleKey.P, Ctrl: true }) return this with { Palette = CommandPaletteState.From(Keys) };
        if (Keys.Command(msg) is { } command) return (this, command);
        return (Keys.Handle(msg) ?? msg) switch
        {
            RaiseMsg => this with { Count = Count + 1 },
            LoadedMsg m => this with { Loaded = m.Value },
            TickMsg => this with { Ticks = Ticks + 1 },
            _ => this,
        };
    }

    public override IWidget View()
    {
        IWidget page = new BorderBox("Native check", new Container(Axis.Vertical,
        [
            Line($"count={Count}"), Line($"loaded={Loaded}"), Line($"ticks={Ticks}"), Line(Closed ? "palette=closed" : "-"),
            new TextInput(new TextInputState("text")) { Height = SizeConstraint.Fixed(1) },
            new TextArea(new TextAreaState(["SELECT 1", "GO"])) { LineNumbers = true, Height = SizeConstraint.Fixed(2) },
            new List(["one", "two"]) { Height = SizeConstraint.Fixed(2) },
            new Table([TableColumn.Auto("Name"), new TableColumn("Size", 8)], [["a", "1"]], new TableState(1, 2)) { Height = SizeConstraint.Fixed(3) },
            new Tree([new TreeNode("r", "root") { Children = [new TreeNode("c", "child")] }], new TreeState()) { Height = SizeConstraint.Fixed(2) },
            new Tabs { Labels = ["a", "b"], Body = new TextBlock("body"), Height = SizeConstraint.Fixed(2) },
            new Checkbox { Label = "check", IsChecked = true }, new Button("press", new RaiseMsg()),
            new ProgressBar(40), new Spinner(Ticks, "working") { Height = SizeConstraint.Fixed(1) }, new HelpBar(Keys.Bindings),
        ]));
        return Palette is { } p
            ? new ZStack([page, new Modal("Commands", new CommandPalette(p)) { DialogWidth = 40, DialogHeight = 10, Backdrop = ModalBackdrop.Dim }])
            : page;
    }

    private static TextBlock Line(string text) => new(text) { Height = SizeConstraint.Fixed(1) };
}

/// <summary>The screen as the app has drawn it. A frame only writes the cells that changed, so its bytes alone do not hold the text.</summary>
internal sealed class Capture : Stream
{
    private readonly char[][] _rows = [.. Enumerable.Range(0, 40).Select(_ => Enumerable.Repeat(' ', 100).ToArray())];
    private int _row, _col;

    public bool Contains(string text)
    {
        lock (_rows) return _rows.Any(r => new string(r).Contains(text, StringComparison.Ordinal));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        var s = Encoding.UTF8.GetString(buffer);
        lock (_rows)
        {
            for (var i = 0; i < s.Length; i++)
            {
                if (s[i] == '\x1b' && i + 1 < s.Length && s[i + 1] == '[')
                {
                    var from = i += 2;
                    while (i < s.Length && s[i] is < '@' or > '~') i++;
                    // Where the next text goes is the one sequence that matters here; colours and modes do not.
                    if (i < s.Length && s[i] == 'H' && s[from..i].Split(';') is [var row, var col]) (_row, _col) = (int.Parse(row) - 1, int.Parse(col) - 1);
                }
                else if (s[i] >= ' ' && _row < _rows.Length && _col < _rows[_row].Length) _rows[_row][_col++] = s[i];
            }
        }
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public override void Flush() { }
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
