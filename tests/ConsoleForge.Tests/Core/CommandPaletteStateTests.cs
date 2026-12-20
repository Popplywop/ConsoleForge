using ConsoleForge.Core;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

public class CommandPaletteStateTests
{
    private sealed record SaveMsg : IMsg;
    private sealed record ClosedMsg : IMsg;
    private sealed record KeyedMsg(KeyMsg Key) : IMsg;

    private static readonly KeyBinding Save = new("ctrl+s", "Save file", KeyPattern.WithCtrl(ConsoleKey.S));
    private static readonly KeyBinding Quit = new("q", "Quit", KeyPattern.OfChar('q'));
    private static readonly KeyBinding Close = new("w", "Close tab", KeyPattern.OfChar('w'));
    private static readonly KeyBinding Hidden = new("x", "", KeyPattern.OfChar('x'));
    private static readonly KeyBinding Off = new("o", "Off", KeyPattern.OfChar('o')) { Enabled = false };

    private static readonly ICmd QuitCmd = Cmd.Quit();

    private static KeyMap Keys() => new KeyMap()
        .On(Save, () => new SaveMsg())
        .On(Quit, QuitCmd)
        .On(Close, k => new KeyedMsg(k))
        .On(Hidden, () => new SaveMsg())
        .On(Off, () => new SaveMsg())
        .On(ConsoleKey.F1, () => new SaveMsg());

    private static KeyMsg Key(ConsoleKey k, char? c = null) => new(k, c);

    private static CommandPaletteState Type(CommandPaletteState s, string text)
    {
        foreach (var ch in text)
            s = s.Handle(Key(ConsoleKey.NoName, ch)).Next!;
        return s;
    }

    private static async Task<IMsg> Run(ICmd cmd) => await cmd();

    [Fact]
    public void Lists_only_enabled_described_bindings_in_order()
    {
        var s = CommandPaletteState.From(Keys());
        Assert.Equal(["Save file", "Quit", "Close tab"], s.Entries.Select(e => e.Description));
        Assert.Equal(["ctrl+s", "q", "w"], s.Entries.Select(e => e.Key));
    }

    [Fact]
    public void Matches_description_case_insensitively()
    {
        var s = Type(CommandPaletteState.From(Keys()), "SAV");
        Assert.Equal(["Save file"], s.Matches.Select(e => e.Description));
    }

    [Fact]
    public void Matches_the_key_label()
    {
        var s = Type(CommandPaletteState.From(Keys()), "ctrl");
        Assert.Equal(["Save file"], s.Matches.Select(e => e.Description));
    }

    [Fact]
    public void Every_word_must_match()
    {
        var s = CommandPaletteState.From(Keys());
        Assert.Equal(["Close tab"], Type(s, "tab clo").Matches.Select(e => e.Description));
        Assert.Empty(Type(s, "tab save").Matches);
    }

    [Fact]
    public void Empty_query_matches_everything()
    {
        var s = Type(CommandPaletteState.From(Keys()), "q").Handle(Key(ConsoleKey.Backspace)).Next!;
        Assert.Equal(3, s.Matches.Count);
    }

    [Fact]
    public void Typing_puts_the_highlight_back_on_the_first_match()
    {
        var s = CommandPaletteState.From(Keys());
        s = s.Handle(Key(ConsoleKey.DownArrow)).Next!.Handle(Key(ConsoleKey.DownArrow)).Next!;
        Assert.Equal(2, s.Selection.SelectedIndex);

        s = Type(s, "e");
        Assert.Equal(0, s.Selection.SelectedIndex);
        Assert.Equal(s.Matches.Count, s.Selection.Count);
    }

    [Fact]
    public void Navigation_stays_within_the_matches()
    {
        var s = Type(CommandPaletteState.From(Keys()), "e");   // Save file, Close tab? no: "e" in Save file, Quit, Close tab
        for (int i = 0; i < 10; i++) s = s.Handle(Key(ConsoleKey.DownArrow)).Next!;
        Assert.Equal(s.Matches.Count - 1, s.Selection.SelectedIndex);
        for (int i = 0; i < 10; i++) s = s.Handle(Key(ConsoleKey.UpArrow)).Next!;
        Assert.Equal(0, s.Selection.SelectedIndex);
    }

    [Fact]
    public async Task Enter_on_a_message_binding_yields_that_message_and_closes()
    {
        var (next, cmd) = CommandPaletteState.From(Keys()).Handle(Key(ConsoleKey.Enter));
        Assert.Null(next);
        Assert.Equal(new SaveMsg(), await Run(cmd!));
    }

    [Fact]
    public void Enter_on_a_command_binding_yields_that_command()
    {
        var s = Type(CommandPaletteState.From(Keys()), "quit");
        var (next, cmd) = s.Handle(Key(ConsoleKey.Enter));
        Assert.Null(next);
        Assert.Same(QuitCmd, cmd);
    }

    [Fact]
    public async Task A_handler_taking_the_key_gets_one_synthesized_from_the_first_pattern()
    {
        var s = Type(CommandPaletteState.From(Keys()), "close");
        var msg = Assert.IsType<KeyedMsg>(await Run(s.Handle(Key(ConsoleKey.Enter)).Cmd!));
        Assert.Equal('w', msg.Key.Character);
        Assert.False(msg.Key.Ctrl);
        Assert.True(Close.Matches(msg.Key));
    }

    [Fact]
    public void Enter_with_no_match_does_nothing()
    {
        var s = Type(CommandPaletteState.From(Keys()), "zzz");
        var (next, cmd) = s.Handle(Key(ConsoleKey.Enter));
        Assert.Same(s, next);
        Assert.Null(cmd);
        Assert.Null(s.Selected);
    }

    [Fact]
    public void Escape_closes_without_a_command()
    {
        var (next, cmd) = CommandPaletteState.From(Keys()).Handle(Key(ConsoleKey.Escape));
        Assert.Null(next);
        Assert.Null(cmd);
    }

    [Fact]
    public void A_key_that_changes_nothing_returns_the_same_state()
    {
        var s = CommandPaletteState.From(Keys());
        Assert.Same(s, s.Handle(Key(ConsoleKey.UpArrow)).Next);
    }

    [Fact]
    public void A_merged_map_offers_both_halves()
    {
        var other = new KeyMap().On(new KeyBinding("f", "Find", KeyPattern.OfChar('f')), () => new SaveMsg());
        var s = CommandPaletteState.From(Keys().Merge(other));
        Assert.Equal(4, s.Entries.Count);
    }

    [Fact]
    public void Scrolls_after_the_visible_rows()
    {
        var entries = Enumerable.Range(0, 20)
            .Select(i => new CommandPaletteEntry("", $"item {i}", Cmd.Quit())).ToList();
        var s = CommandPaletteState.From(entries, visibleRows: 5);
        for (int i = 0; i < 7; i++) s = s.Handle(Key(ConsoleKey.DownArrow)).Next!;
        Assert.Equal(7, s.Selection.SelectedIndex);
        Assert.Equal(3, s.Selection.ScrollOffset);
    }

    [Fact]
    public void Selection_is_always_inside_the_matches()
    {
        var entries = Enumerable.Range(0, 30)
            .Select(i => new CommandPaletteEntry($"k{i}", $"command {i} {(i % 3 == 0 ? "alpha" : "beta")}", Cmd.Quit())).ToList();
        var keys = new[]
        {
            Key(ConsoleKey.UpArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.PageUp), Key(ConsoleKey.PageDown),
            Key(ConsoleKey.Backspace), Key(ConsoleKey.NoName, 'a'), Key(ConsoleKey.NoName, '1'),
            Key(ConsoleKey.NoName, 'b'), Key(ConsoleKey.NoName, ' '), Key(ConsoleKey.NoName, 'z'),
        };

        Prop.ForAll(Arb.From(Gen.Choose(0, keys.Length - 1).ListOf()), (Action<IEnumerable<int>>)(picks =>
        {
            var s = CommandPaletteState.From(entries, visibleRows: 4);
            foreach (var i in picks)
            {
                s = s.Handle(keys[i]).Next!;
                Assert.Equal(s.Matches.Count, s.Selection.Count);
                if (s.Matches.Count == 0) Assert.Null(s.Selected);
                else Assert.InRange(s.Selection.SelectedIndex, 0, s.Matches.Count - 1);
            }
        })).QuickCheckThrowOnFailure();
    }

    // ── The model pattern the docs show ──────────────────────────────────────

    private sealed record Model(CommandPaletteState? Palette = null, bool Saved = false) : IModel
    {
        private static readonly KeyBinding OpenPalette = new("ctrl+p", "commands", KeyPattern.WithCtrl(ConsoleKey.P));
        private KeyMap Keys => new KeyMap().On(Save, () => new SaveMsg()).On(OpenPalette, () => new ClosedMsg());

        public Step Update(IMsg msg)
        {
            if (Palette is { } palette && msg is KeyMsg k)
            {
                var (next, cmd) = palette.Handle(k);
                return (this with { Palette = next }, cmd);
            }
            if (msg is KeyMsg open && OpenPalette.Matches(open))
                return (this with { Palette = CommandPaletteState.From(Keys) }, null);
            if (msg is SaveMsg) return (this with { Saved = true }, null);
            return (this, null);
        }

        public ConsoleForge.Layout.IWidget View() => new ConsoleForge.Widgets.TextBlock("");
    }

    [Fact]
    public async Task A_model_opens_the_palette_runs_the_choice_and_closes_it()
    {
        IModel model = new Model();
        model = model.Update(new KeyMsg(ConsoleKey.P, 'p', Ctrl: true)).Model;
        Assert.NotNull(((Model)model).Palette);

        var step = model.Update(Key(ConsoleKey.Enter));
        model = step.Model;
        Assert.Null(((Model)model).Palette);

        model = model.Update(await step.Cmd!()).Model;
        Assert.True(((Model)model).Saved);
    }
}
