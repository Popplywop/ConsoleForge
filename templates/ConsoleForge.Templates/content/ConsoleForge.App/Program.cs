using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

// The Elm loop: App.Run reads a key, wraps it in a message, calls Update(msg) to get the
// next model, then View() to turn that model into widgets, which it draws. Repeat.
//#if (inline)
// Inline: the app takes a few rows under the shell prompt and leaves its last frame behind.
await App.Run(new AppModel(), theme: Theme.Dark, viewport: Viewport.Inline());
//#else
await App.Run(new AppModel(), theme: Theme.Dark);
//#endif

// Each binding carries its help text, so the HelpBar below lists exactly the keys handled.
static class Keys
{
    public static readonly KeyBinding Move = new("↑↓", "move",
        KeyPattern.Of(ConsoleKey.UpArrow), KeyPattern.Of(ConsoleKey.DownArrow));
    public static readonly KeyBinding Quit = new("q", "quit",
        KeyPattern.OfChar('q'), KeyPattern.WithCtrl(ConsoleKey.C));
}

// The model is an immutable record holding all state. Widgets are not state: View builds
// them fresh each frame. Deriving from Model lets Update return the next model alone, or
// (model, command) when it also wants something done, like Cmd.Quit().
sealed record AppModel(ListState Rows) : Model
{
    static readonly string[] Items = ["Edit Program.cs", "Press the arrow keys", "Press q to quit"];

    public AppModel() : this(new ListState(Items.Length)) { }

    static readonly KeyMap Map = new KeyMap()
        .On(Keys.Move, k => k)      // pass arrow keys on, ListState decides what they do
        .On(Keys.Quit, Cmd.Quit());

    // Update is the only place the model changes, and it never mutates: `with` copies.
    public override Step Update(IMsg msg)
    {
        if (Map.Command(msg) is { } cmd) return (this, cmd);
        if (Map.Handle(msg) is { } action) msg = action;

        return msg switch
        {
            KeyMsg k => this with { Rows = Rows.HandleKey(k) },
            _ => this,
        };
    }

    public override IWidget View()
    {
        var box = new BorderBox("ConsoleForge",
            body: new Container(Axis.Vertical,
            [
                new TextBlock($"Selected: {Items[Rows.SelectedIndex]}") { Height = SizeConstraint.Fixed(1) },
                new List(Items, Rows),
                new HelpBar(Map.Bindings) { Style = Style.Default.Faint(true) },
            ]));
//#if (inline)
        // Inline rows have no terminal to fill, so say how tall: list + selected line + help + border.
        return box with { Height = SizeConstraint.Fixed(Items.Length + 4) };
//#else
        return box;
//#endif
    }
}
