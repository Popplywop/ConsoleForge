using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.TodoApp;

// ── Domain ───────────────────────────────────────────────────────────────────

public sealed record TodoItem(string Text, bool Done);

public enum AppMode { Browse, Add }

// ── Messages ─────────────────────────────────────────────────────────────────

public sealed record StartAddMsg : IMsg;
public sealed record ConfirmAddMsg : IMsg;
public sealed record CancelAddMsg : IMsg;
public sealed record ToggleMsg : IMsg;
public sealed record DeleteMsg : IMsg;

// ── Keys ─────────────────────────────────────────────────────────────────────

// Each binding carries its help text, so the status bar lists exactly the keys the
// current mode handles.
public static class TodoKeys
{
    public static readonly KeyBinding Move   = new("↑↓", "move", KeyPattern.Of(ConsoleKey.UpArrow), KeyPattern.Of(ConsoleKey.DownArrow));
    public static readonly KeyBinding Toggle = new("space", "toggle", KeyPattern.Of(ConsoleKey.Spacebar));
    public static readonly KeyBinding Add    = new("a", "add", KeyPattern.OfChar('a'));
    public static readonly KeyBinding Delete = new("d", "delete", KeyPattern.OfChar('d'));
    public static readonly KeyBinding Quit   = new("q", "quit", KeyPattern.OfChar('q'));
    public static readonly KeyBinding Save   = new("enter", "add", KeyPattern.Of(ConsoleKey.Enter));
    public static readonly KeyBinding Cancel = new("esc", "cancel", KeyPattern.Of(ConsoleKey.Escape));
}

// ── Model ────────────────────────────────────────────────────────────────────

// The model holds state, not widgets: the draft is a TextInputState and the selection a
// ListState, and View builds the widgets from them each frame. Deriving from Model lets a
// branch that sends no command return the next model alone.
public sealed record TodoModel(
    IReadOnlyList<TodoItem> Items,
    ListState Rows,
    AppMode Mode,
    TextInputState Draft) : Model
{
    public static TodoModel Initial()
    {
        TodoItem[] items =
        [
            new("Buy groceries", false),
            new("Read the ConsoleForge docs", true),
            new("Write a TUI app", false),
        ];
        return new(items, new ListState(items.Length), AppMode.Browse, new TextInputState());
    }

    // Built per call so Enabled can follow the model; the map is a handful of objects.
    public KeyMap Keys => Mode == AppMode.Browse
        ? new KeyMap()
            .On(TodoKeys.Move, k => k)    // passed through to ListState below
            .On(TodoKeys.Toggle with { Enabled = Items.Count > 0 }, () => new ToggleMsg())
            .On(TodoKeys.Add, () => new StartAddMsg())
            .On(TodoKeys.Delete with { Enabled = Items.Count > 0 }, () => new DeleteMsg())
            .On(TodoKeys.Quit, () => new QuitMsg())
        : new KeyMap()
            .On(TodoKeys.Save, () => new ConfirmAddMsg())
            .On(TodoKeys.Cancel, () => new CancelAddMsg());

    public override Step Update(IMsg msg)
    {
        if (Keys.Handle(msg) is { } action) msg = action;

        return msg switch
        {
            // A KeyMap only renames the message, so the quit it maps to is sent from here.
            QuitMsg => (this, Cmd.Quit()),

            // The list's height comes from layout, so paging and scrolling know the viewport.
            RegionChangedMsg { FocusKey: "items" } r => this with { Rows = Rows.WithViewport(r.Region.Height) },

            StartAddMsg   => this with { Mode = AppMode.Add },
            CancelAddMsg  => this with { Mode = AppMode.Browse, Draft = Draft.Clear() },
            ConfirmAddMsg => Add(),
            ToggleMsg     => Toggle(),
            DeleteMsg     => Delete(),
            PasteMsg p when Mode == AppMode.Add => this with { Draft = Draft.Insert(p.Text) },

            KeyMsg k when Mode == AppMode.Add => this with { Draft = Draft.HandleKey(k) },
            KeyMsg k                          => this with { Rows = Rows.HandleKey(k) },

            _ => this,
        };
    }

    private TodoModel Add()
    {
        var text = Draft.Value.Trim();
        var done = this with { Mode = AppMode.Browse, Draft = Draft.Clear() };
        if (text.Length == 0) return done;

        TodoItem[] items = [.. Items, new TodoItem(text, false)];
        return done with { Items = items, Rows = Rows.WithCount(items.Length).MoveTo(items.Length - 1) };
    }

    private TodoModel Toggle()
    {
        var i = Rows.SelectedIndex;
        return this with { Items = [.. Items.Select((t, j) => j == i ? t with { Done = !t.Done } : t)] };
    }

    private TodoModel Delete()
    {
        var i = Rows.SelectedIndex;
        TodoItem[] items = [.. Items.Where((_, j) => j != i)];
        return this with { Items = items, Rows = Rows.WithCount(items.Length) };
    }

    public override IWidget View()
    {
        var adding = Mode == AppMode.Add;
        var selectedDone = Items.Count > 0 && Items[Rows.SelectedIndex].Done;

        IWidget body = Items.Count > 0
            ? new List([.. Items.Select(t => (t.Done ? "[x] " : "[ ] ") + t.Text)], Rows,
                selectedItemStyle: Style.Default.Background(Color.Blue)
                    .Foreground(selectedDone ? Color.Green : Color.White))
                { FocusKey = "items" }
            : new TextBlock("No todos yet! Press A to add one.", style: Style.Default.Foreground(Color.DarkGray));

        var inputRow = new Container(Axis.Horizontal, height: SizeConstraint.Fixed(1), children:
        [
            new TextBlock(adding ? "> " : "  ", style: Style.Default.Foreground(Color.Yellow))
                { Width = SizeConstraint.Fixed(2) },
            new TextInput(Draft, placeholder: adding ? "New todo…" : "") { HasFocus = adding },
        ]);

        return new BorderBox(
            title: adding ? "Todo List — Add Mode" : "Todo List",
            body: new Container(Axis.Vertical,
            [
                new Container(Axis.Vertical, [body]),
                new TextBlock("─", style: Style.Default.Foreground(Color.DarkGray)),
                inputRow,
                new HelpBar(Keys.Bindings) { Style = Style.Default.Faint(true) },
            ]),
            style: Style.Default.BorderForeground(adding ? Color.Yellow : Color.Cyan));
    }
}

// ── Entry point ───────────────────────────────────────────────────────────────

static class EntryPoint
{
    static async Task Main()
    {
        var theme = new Theme(
            name: "TodoApp",
            baseStyle: Style.Default.Foreground(Color.White),
            borderStyle: Style.Default.BorderForeground(Color.Cyan),
            focusedStyle: Style.Default.BorderForeground(Color.Yellow)
        );

        await App.Run(TodoModel.Initial(), theme: theme, enableBracketedPaste: true);
    }
}
