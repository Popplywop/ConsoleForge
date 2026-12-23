using ConsoleForge.Core;
using ConsoleForge.Gallery;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Samples;

/// <summary>
/// The Gallery's help bar comes from its key bindings, and its scrolling widgets scroll
/// by the height layout reports rather than a guess.
/// </summary>
public class GalleryTests
{
    private static GalleryModel Focused(Page page) => GalleryModel.Initial() with { ActivePage = page, FocusIndex = 1 };

    private static GalleryModel Send(GalleryModel model, params IMsg[] msgs)
    {
        foreach (var msg in msgs) model = (GalleryModel)model.Update(msg).Model;
        return model;
    }

    private static KeyMsg Key(ConsoleKey key, char? c = null) => new(key, c);

    [Fact]
    public void TheTextAreaPage_MarksEveryUseOfTheWordUnderTheCursor_AndTheCursorLine()
    {
        var lines = new[] { "select a from users", "where users.id = 1", "-- users" };
        var (matches, current) = TextAreaComponent.WordMatches(lines, 1, 8); // inside "users" on row 1

        Assert.Equal([new TextHighlight(0, 14, 19), new TextHighlight(1, 6, 11), new TextHighlight(2, 3, 8)], matches);
        Assert.Equal(1, current);
        Assert.Empty(TextAreaComponent.WordMatches(lines, 0, 0).Matches.Skip(1)); // "select" occurs once
        Assert.Equal(([], -1), (TextAreaComponent.WordMatches(["a b"], 0, 0).Matches, TextAreaComponent.WordMatches(["a b"], 0, 0).Current));
        Assert.True(TextAreaComponent.Initial.Editor(true).HighlightCursorLine);
        Assert.Equal(TextAreaComponent.StoppedAt, TextAreaComponent.Initial.Editor(false).Marks);
    }

    // ── Help ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Quit_is_listed_only_where_escape_quits()
    {
        Assert.Contains(GalleryKeys.Quit, GalleryModel.Initial().HelpBindings());
        // The hand-written help said "Esc Quit" here, but only the sidebar quits on it.
        Assert.DoesNotContain(GalleryKeys.Quit, Focused(Page.Table).HelpBindings());
    }

    [Theory]
    [InlineData("List")]
    [InlineData("ProgressBar")]
    [InlineData("Checkbox")]
    public void A_page_that_handles_its_own_keys_lists_them(string pageName)
    {
        var page = Enum.Parse<Page>(pageName); // Page is internal to the Gallery
        var keys = page switch
        {
            Page.List => ListPageComponent.Keys.Bindings,
            Page.ProgressBar => ProgressBarComponent.Keys.Bindings,
            _ => CheckboxComponent.Keys.Bindings,
        };
        Assert.NotEmpty(keys);
        Assert.All(keys, k => Assert.Contains(k, Focused(page).HelpBindings()));
    }

    [Fact]
    public void The_open_modal_lists_only_its_own_keys()
    {
        var model = Focused(Page.Modal) with { ModalOpen = true };
        Assert.Equal([GalleryKeys.Confirm, GalleryKeys.Cancel, GalleryKeys.CloseModal], model.HelpBindings());
    }

    // ── Text entry ────────────────────────────────────────────────────────────

    [Fact]
    public void Typing_t_into_the_text_area_types_it()
    {
        var model = Send(Focused(Page.TextArea), Key(ConsoleKey.T, 't'));

        Assert.Equal(0, model.ThemeIndex);
        Assert.StartsWith("t", model.TextAreaPage.ActualLines[0]);
        Assert.DoesNotContain(GalleryKeys.Theme, Focused(Page.TextArea).HelpBindings());
    }

    [Fact]
    public void F2_turns_the_text_area_into_a_Vim_editor_and_back()
    {
        var on = Send(Focused(Page.TextArea), Key(ConsoleKey.F2));
        Assert.NotNull(on.TextAreaPage.Vim);
        Assert.Contains(GalleryKeys.Vim, on.HelpBindings());
        Assert.Contains("NORMAL", on.TextAreaPage.Status);

        Assert.Null(Send(on, Key(ConsoleKey.F2)).TextAreaPage.Vim);
    }

    [Fact]
    public void In_Vim_mode_t_is_a_motion_and_the_status_shows_the_pending_keys()
    {
        var model = Send(Focused(Page.TextArea), Key(ConsoleKey.F2), Key(ConsoleKey.D, 'd'), Key(ConsoleKey.D2, '2'));
        Assert.Equal(0, model.ThemeIndex);
        Assert.Contains("d2", model.TextAreaPage.Status);

        model = Send(model, Key(ConsoleKey.D, 'd'));   // d2d: two lines
        Assert.Equal(3, model.TextAreaPage.ActualLines.Count);
        Assert.Contains("NORMAL", model.TextAreaPage.Status);
        Assert.NotNull(model.TextAreaPage.Highlighted);
        Assert.Equal(model.TextAreaPage.ActualLines.Count, model.TextAreaPage.Highlighted!.Count);
    }

    [Fact]
    public void In_Vim_mode_insert_edits_the_same_text_and_esc_returns()
    {
        var model = Send(Focused(Page.TextArea), Key(ConsoleKey.F2), Key(ConsoleKey.I, 'i'), Key(ConsoleKey.X, 'x'));
        Assert.Contains("INSERT", model.TextAreaPage.Status);
        Assert.StartsWith("x", model.TextAreaPage.ActualLines[0]);

        model = Send(model, Key(ConsoleKey.Escape));
        Assert.Contains("NORMAL", model.TextAreaPage.Status);
        Assert.Equal(ConsoleForge.Layout.CursorShape.Block, model.TextAreaPage.Editor(true).CursorShape);
    }

    [Fact]
    public void In_Vim_mode_the_state_owns_the_scroll_and_the_region_feeds_its_height()
    {
        var model = Send(Focused(Page.TextArea), Key(ConsoleKey.F2),
            new RegionChangedMsg(TextAreaComponent.TextAreaKey, new Region(0, 0, 40, 3)));
        Assert.Equal(3, model.TextAreaPage.Vim!.ViewportHeight);

        // Five lines in a three-line window: G scrolls it, and the widget is drawn from the same position.
        model = Send(model, Key(ConsoleKey.G, 'G'));
        Assert.Equal(2, model.TextAreaPage.Vim!.ScrollRow);
        Assert.Equal(2, model.TextAreaPage.ScrollRow);
        Assert.Equal(2, model.TextAreaPage.Editor(true).ScrollRow);

        model = Send(model, Key(ConsoleKey.Home, null), Key(ConsoleKey.G, 'g'), Key(ConsoleKey.G, 'g'));
        Assert.Equal(0, model.TextAreaPage.ScrollRow);
    }

    [Fact]
    public void An_ex_command_is_reported_not_run()
    {
        var model = Send(Focused(Page.TextArea), Key(ConsoleKey.F2),
            Key(ConsoleKey.Oem1, ':'), Key(ConsoleKey.W, 'w'), Key(ConsoleKey.Enter, '\r'));
        Assert.Contains(":w", model.TextAreaPage.Status);
        Assert.Contains("nothing to write", model.TextAreaPage.Status);
    }

    [Fact]
    public void Typing_t_into_a_text_input_types_it()
    {
        var model = Send(Focused(Page.TextInput), Key(ConsoleKey.T, 't'));

        Assert.Equal(0, model.ThemeIndex);
        Assert.Contains("t", model.Input1.Value);
    }

    [Fact]
    public void T_still_changes_the_theme_everywhere_else()
    {
        var (_, cmd) = Focused(Page.Table).Update(Key(ConsoleKey.T, 't'));
        Assert.NotNull(cmd);
        Assert.Contains(GalleryKeys.Theme, Focused(Page.Table).HelpBindings());
    }

    // ── Viewports ─────────────────────────────────────────────────────────────

    [Fact]
    public void The_text_area_scrolls_by_its_reported_height()
    {
        var lines = Enumerable.Range(0, 10).Select(i => $"line {i}").ToArray();
        // Reported while the sidebar still has focus, as it is when the page first shows.
        var model = GalleryModel.Initial() with
        {
            ActivePage = Page.TextArea,
            TextAreaPage = new TextAreaComponent(lines),
        };
        model = Send(model, new RegionChangedMsg(TextAreaComponent.TextAreaKey, new Region(0, 0, 40, 3)));
        Assert.Equal(3, model.TextAreaPage.ViewportHeight);

        model = Send(model with { FocusIndex = 1 },
            Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow));

        Assert.Equal(4, model.TextAreaPage.CursorRow);
        Assert.Equal(2, model.TextAreaPage.ScrollRow); // rows 2–4 visible
    }

    [Fact]
    public void The_list_scrolls_by_its_reported_height()
    {
        var model = Send(GalleryModel.Initial() with { ActivePage = Page.List },
            new RegionChangedMsg(ListPageComponent.ListKey, new Region(0, 0, 40, 3)));
        Assert.Equal(3, model.ListPage.ViewportHeight);

        // The page opens with no row marked (-1): the first Down marks row 0.
        Assert.Equal(-1, model.ListPage.SelectedIndex);
        model = Send(model with { FocusIndex = 1 },
            Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow));

        Assert.Equal(4, model.ListPage.SelectedIndex);
        Assert.Equal(2, model.ListPage.ScrollOffset);
    }

    // ── Button and Justify ────────────────────────────────────────────────────

    [Fact]
    public async Task Pressing_a_button_sends_its_message_and_the_model_records_it()
    {
        var model = Send(Focused(Page.Button), Key(ConsoleKey.RightArrow));
        Assert.Equal(1, model.ButtonFocus);

        var (_, cmd) = model.Update(Key(ConsoleKey.Enter));
        Assert.NotNull(cmd);
        var sent = await cmd();
        Assert.Equal(new ButtonPressedMsg("Discard"), sent);

        model = Send(model, sent!);
        Assert.Equal(("Discard", 1), (model.LastPressed, model.PressCount));
        Assert.Contains(GalleryKeys.Press, model.HelpBindings());
    }

    [Fact]
    public void Reset_clears_the_count()
    {
        var model = Send(Focused(Page.Button), new ButtonPressedMsg("Save"), new ButtonPressedMsg("Reset"));
        Assert.Equal(("Reset", 0), (model.LastPressed, model.PressCount));
    }

    [Fact]
    public void Clicking_a_button_focuses_it_and_the_content()
    {
        var model = Send(GalleryModel.Initial() with { ActivePage = Page.Button }, new FocusRequestedMsg("button-Reset"));
        Assert.Equal((1, 2), (model.FocusIndex, model.ButtonFocus));
        Assert.False(model.NavList.HasFocus);
    }

    [Fact]
    public void Arrows_on_the_layout_page_cycle_the_justify_demo()
    {
        var model = Focused(Page.Layout);
        Assert.Equal(Justify.Center, model.LayoutJustify);

        Assert.Equal(Justify.SpaceBetween, Send(model, Key(ConsoleKey.RightArrow)).LayoutJustify);
        Assert.Equal(Justify.End, Send(model, Key(ConsoleKey.LeftArrow)).LayoutJustify);
        Assert.Equal(Justify.SpaceAround, Send(model, Key(ConsoleKey.LeftArrow), Key(ConsoleKey.LeftArrow), Key(ConsoleKey.LeftArrow)).LayoutJustify); // wraps past Start
    }

    // ── Animation ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Spinner", "spinner")]
    [InlineData("Styles", "gradient")]
    [InlineData("TextBlock", null)]
    [InlineData("Table", null)]
    public void Only_the_page_that_animates_runs_a_timer(string pageName, string? key)
    {
        var subs = (GalleryModel.Initial() with { ActivePage = Enum.Parse<Page>(pageName) }).Subscriptions();
        Assert.Equal(key is null ? [] : [key], subs.Select(s => s.Key));
    }

    [Fact]
    public void A_spinner_tick_advances_the_frame()
    {
        var model = Send(GalleryModel.Initial() with { ActivePage = Page.Spinner },
            new SpinnerTickMsg("spinner", DateTimeOffset.UnixEpoch), new SpinnerTickMsg("spinner", DateTimeOffset.UnixEpoch));
        Assert.Equal(2, model.SpinnerFrame);
        Assert.Null(((IModel)GalleryModel.Initial()).Init()); // nothing chained at start any more
    }

    // ── Command palette ───────────────────────────────────────────────────────

    private static readonly KeyMsg CtrlP = new(ConsoleKey.P, 'p', Ctrl: true);

    [Fact]
    public void Ctrl_p_opens_a_palette_of_the_keys_here_without_its_own()
    {
        var model = Send(Focused(Page.Table), CtrlP);

        Assert.NotNull(model.Palette);
        var listed = model.Palette!.Entries.Select(e => e.Description).ToList();
        Assert.Contains("theme", listed);
        Assert.DoesNotContain("commands", listed);
        Assert.Contains(GalleryKeys.Palette, Focused(Page.Table).HelpBindings());
    }

    [Fact]
    public async Task Choosing_an_entry_closes_the_palette_and_runs_what_its_key_would()
    {
        var model = Send(Focused(Page.Table), CtrlP, Key(ConsoleKey.NoName, 't'), Key(ConsoleKey.NoName, 'h'));
        var step = model.Update(Key(ConsoleKey.Enter));
        model = (GalleryModel)step.Model;

        Assert.Null(model.Palette);
        Assert.IsType<CycleThemeMsg>(await step.Cmd!());
        Assert.Equal(0, model.ThemeIndex);
        Assert.Equal(1, Send(model, new CycleThemeMsg()).ThemeIndex);
    }

    [Fact]
    public void An_open_palette_takes_every_key_and_escape_closes_it()
    {
        var typed = Send(Focused(Page.TextInput), CtrlP, Key(ConsoleKey.NoName, 'z'));
        Assert.Equal("", typed.Input1.Value);
        Assert.Equal("z", typed.Palette!.Query.Value);

        Assert.Null(Send(typed, Key(ConsoleKey.Escape)).Palette);
    }

    [Fact]
    public void An_open_palette_is_drawn_over_the_page()
    {
        var view = Send(Focused(Page.Table), CtrlP).View();
        var layers = Assert.IsType<ZStack>(view);
        Assert.IsType<Modal>(layers.Layers[^1]);
    }

    // ── Wide table ────────────────────────────────────────────────────────────

    private static string[] Screen(GalleryModel model, int width, int height)
    {
        var terminal = new ConsoleForge.Testing.VirtualTerminal(width, height);
        var renderer = new Renderer();
        renderer.Render(model.View(), width, height, ConsoleForge.Styling.Theme.Dark, ConsoleForge.Styling.ColorProfile.TrueColor);
        renderer.Flush(terminal);
        var screen = terminal.Snapshot();
        return [.. Enumerable.Range(0, height).Select(r =>
            string.Concat(Enumerable.Range(0, width).Select(c => screen[r, c].Grapheme ?? " ")))];
    }

    // What the running app does after a frame: report where the keyed widgets ended up.
    private static GalleryModel Settle(GalleryModel model, int width, int height)
    {
        var view = model.View();
        var posted = new List<IMsg>();
        new RegionReporter().Report(view, LayoutEngine.Resolve(view, width, height), posted.Add);
        foreach (var msg in posted.OfType<RegionChangedMsg>()) model = Send(model, msg);
        return model;
    }

    [Fact]
    public void The_wide_table_keeps_its_cell_cursor_on_screen_as_it_scrolls_right()
    {
        var model = Settle(Send(Focused(Page.Table), new WindowResizeMsg(100, 40)), 100, 40);
        for (var column = 0; column < 20; column++)
        {
            Assert.Contains(Screen(model, 100, 40), line => line.Contains($"r0c{column}"));
            model = Send(model, Key(ConsoleKey.RightArrow));
        }
    }

    [Fact]
    public void The_wide_table_draws_where_its_state_says()
    {
        // The state is told the table's own region, from layout. If it were off, the widget
        // would scroll on its own and walking left would jump.
        var model = Settle(Send(Focused(Page.Table), new WindowResizeMsg(100, 40)), 100, 40);
        model = Send(model, Key(ConsoleKey.End));
        var offset = model.WideGrid!.ColumnOffset;
        var header = Screen(model, 100, 40).First(line => line.Contains("Col 19"));
        Assert.Contains($"Col {offset}", header);
        Assert.DoesNotContain($"Col {offset - 1}", header);
    }

    // ── Tree ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Opening_a_folder_lists_it_through_a_command_and_the_answer_fills_it_in()
    {
        var model = Send(Focused(Page.Tree), new RegionChangedMsg(TreePageComponent.TreeKey, new ConsoleForge.Layout.Region(0, 0, 40, 10)));
        // Select a lazy folder, open it: the id goes out as a command, a loading row shows.
        model = Send(model, Key(ConsoleKey.DownArrow), Key(ConsoleKey.Home));
        var tree = model.TreePage;
        var lazy = tree.Nav.Rows(tree.Roots) is var rows
            ? Enumerable.Range(0, rows.Count).Select(i => rows[i]).First(r => r.Node is { Children: null, HasChildren: true }).Node!
            : null!;
        model = model with { TreeDemo = tree with { Nav = tree.Nav.Select(lazy.Id, tree.Roots) } };

        var (next, cmd) = model.Update(Key(ConsoleKey.RightArrow));
        model = (GalleryModel)next;
        Assert.True(model.TreePage.Nav.IsLoading(lazy.Id));
        Assert.NotNull(cmd);

        var answer = await cmd!();
        model = Send(model, answer);
        Assert.False(model.TreePage.Nav.IsLoading(lazy.Id));
        Assert.NotNull(ConsoleForge.Core.TreeNode.Find(model.TreePage.Roots, lazy.Id)!.Children);
    }

    [Fact]
    public void The_tree_page_lists_its_keys()
    {
        Assert.Contains(GalleryKeys.TreeMove, Focused(Page.Tree).HelpBindings());
        Assert.Contains(GalleryKeys.TreeOpen, Focused(Page.Tree).HelpBindings());
    }

    [Fact]
    public void The_tree_page_draws_the_first_folder_open()
    {
        var model = Focused(Page.Tree);
        var terminal = new ConsoleForge.Testing.VirtualTerminal(80, 24);
        var renderer = new Renderer();
        renderer.Render(model.View(), 80, 24, ConsoleForge.Styling.Theme.Dark, ConsoleForge.Styling.ColorProfile.TrueColor);
        renderer.Flush(terminal);
        var text = TestHelpers.StripAnsi(string.Join("\n", Enumerable.Range(0, 24).Select(r =>
            string.Concat(Enumerable.Range(0, 80).Select(c => terminal.Snapshot()[r, c].Grapheme ?? " ")))));
        Assert.Contains("▾ ▪ demo", text);
        Assert.Contains("▸ ▪ etc", text);
    }

    // ── Completion ────────────────────────────────────────────────────────────

    private static GalleryModel Typed(string text) =>
        Send(Focused(Page.TextArea), [.. text.Select(c => (IMsg)Key(Enum.Parse<ConsoleKey>(char.ToUpperInvariant(c) == '_' ? "OemMinus" : char.ToUpperInvariant(c).ToString()), c))]);

    [Fact]
    public void Typing_a_word_start_opens_the_completion_list_without_taking_focus()
    {
        var model = Typed("or");

        Assert.Equal(["ORDER", "orders", "order_items"], model.TextAreaPage.Suggestions);
        Assert.Equal(1, model.FocusIndex);
        Assert.Contains(LayoutEngine.Resolve(model.View(), 100, 30).Allocations.Keys, w => w is Popup);
    }

    [Fact]
    public void Down_and_enter_choose_a_completion_and_close_the_list()
    {
        var model = Send(Typed("or"), Key(ConsoleKey.DownArrow), Key(ConsoleKey.Enter));

        Assert.StartsWith("orders", model.TextAreaPage.ActualLines[0]);
        Assert.Equal(6, model.TextAreaPage.CursorCol);
        Assert.Null(model.TextAreaPage.Suggestions);
    }

    [Fact]
    public void Escape_closes_the_list_and_leaves_the_text()
    {
        var model = Send(Typed("or"), Key(ConsoleKey.Escape));

        Assert.Null(model.TextAreaPage.Suggestions);
        Assert.StartsWith("or", model.TextAreaPage.ActualLines[0]);
    }

    [Fact]
    public void Moving_the_cursor_closes_the_list()
        => Assert.Null(Send(Typed("or"), Key(ConsoleKey.LeftArrow)).TextAreaPage.Suggestions);

    [Fact]
    public void The_list_is_drawn_under_the_word_it_completes()
    {
        var model = Typed("or") with { };
        var root = model.View();
        var layout = LayoutEngine.Resolve(root, 100, 30);
        var editor = model.TextAreaPage.Editor(hasFocus: true);
        var area = layout.Allocations.First(kv => kv.Key is TextArea { FocusKey: TextAreaComponent.TextAreaKey }).Value;
        var list = layout.Allocations.First(kv => kv.Key is ConsoleForge.Widgets.List { Items.Count: 3 }).Value;

        // One row under the word's line, and the list's text a column right of the border.
        Assert.Equal(area.Row + 1, list.Row - 1);
        Assert.Equal(area.Col - 1, list.Col);
    }
}
