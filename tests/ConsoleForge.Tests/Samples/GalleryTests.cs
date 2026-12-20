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
}
