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

        model = Send(model with { FocusIndex = 1 },
            Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow), Key(ConsoleKey.DownArrow));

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
}
