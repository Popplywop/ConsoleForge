using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests;

/// <summary>Color.Adaptive resolved by the renderer from the terminal's background.</summary>
public class AdaptiveColorTests
{
    // Ordinal on purpose: a culture-sensitive search ignores control characters, so the
    // default overloads find an escape sequence in almost any text.
    private static void Has(string needle, string haystack) => Assert.Contains(needle, haystack, StringComparison.Ordinal);
    private static void Lacks(string needle, string haystack) => Assert.DoesNotContain(needle, haystack, StringComparison.Ordinal);
    private static void Ends(string suffix, string text) => Assert.EndsWith(suffix, text, StringComparison.Ordinal);

    private static readonly IColor Light = Color.FromHex("#112233");
    private static readonly IColor Dark = Color.FromHex("#ddeeff");
    private static readonly Style Adaptive = Style.Default.Foreground(Color.Adaptive(Light, Dark));

    private static string Frame(bool? hasDark, Style style, ColorProfile profile = ColorProfile.TrueColor)
    {
        var root = new TextBlock();
        var layout = LayoutEngine.Resolve(root, 4, 1);
        var ctx = new RenderContext(new Region(0, 0, 4, 1), Theme.Default, profile, layout, hasDark);
        ctx.Write(0, 0, "ab", style);
        return ctx.ToAnsiFrame();
    }

    [Fact]
    public void A_dark_background_draws_the_dark_colour()
    {
        Has("\x1b[38;2;221;238;255mab", Frame(true, Adaptive));
    }

    [Fact]
    public void A_light_background_draws_the_light_colour()
    {
        Has("\x1b[38;2;17;34;51mab", Frame(false, Adaptive));
    }

    [Fact]
    public void An_unknown_background_draws_as_dark()
    {
        Assert.Equal(Frame(true, Adaptive), Frame(null, Adaptive));
    }

    [Fact]
    public void An_adaptive_colour_is_downsampled_after_it_resolves()
    {
        var light = Frame(false, Adaptive, ColorProfile.Ansi256);
        var dark = Frame(true, Adaptive, ColorProfile.Ansi256);
        Assert.NotEqual(light, dark);
        Has("38;5;", light);
        Lacks("38;2;", light);
        Lacks("\x1b[", Frame(false, Adaptive, ColorProfile.NoColor).Replace("\x1b[1;1H", "").Replace("\x1b[0m", ""));
    }

    [Fact]
    public void A_resolved_colour_gives_the_same_bytes_as_the_plain_one()
    {
        Assert.Equal(Frame(false, Style.Default.Foreground(Light)), Frame(false, Adaptive));
        Assert.Equal(Frame(true, Style.Default.Background(Dark)),
            Frame(true, Style.Default.Background(Color.Adaptive(Light, Dark))));
    }

    [Fact]
    public void Adaptive_background_and_border_colours_resolve_too()
    {
        var style = Style.Default.Background(Color.Adaptive(Light, Dark));
        Has("48;2;17;34;51", Frame(false, style));
        Assert.True(Style.Default.BorderForeground(Color.Adaptive(Light, Dark)).Resolve(false).BorderFg is TrueColor { R: 17 });
    }

    [Fact]
    public void An_adaptive_theme_base_style_paints_the_unwritten_cells_too()
    {
        var theme = new Theme("t", baseStyle: Style.Default.Background(Color.Adaptive(Light, Dark)));
        var root = new TextBlock();
        var layout = LayoutEngine.Resolve(root, 2, 1);
        var ctx = new RenderContext(new Region(0, 0, 2, 1), theme, ColorProfile.TrueColor, layout, hasDarkBackground: false);

        Has("48;2;17;34;51", ctx.ToAnsiFrame());
    }

    [Fact]
    public void Equal_colours_are_equal_and_hash_alike()
    {
        var a = Color.Adaptive(Light, Dark);
        var b = Color.Adaptive(Color.FromHex("#112233"), Color.FromHex("#ddeeff"));
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, Color.Adaptive(Dark, Light));
        Assert.Equal(Style.Default.Foreground(a), Style.Default.Foreground(b));
    }

    [Fact]
    public void Nested_adaptive_colours_resolve_all_the_way()
    {
        var inner = Color.Adaptive(Color.Red, Color.Blue);
        var outer = (AdaptiveColor)Color.Adaptive(Color.Green, inner);
        Assert.Equal(Color.Blue, outer.Resolve(true));
        Assert.Equal(Color.Blue, outer.Resolve(null));
        Assert.Equal(Color.Green, outer.Resolve(false));
    }

    [Fact]
    public void Unresolved_it_draws_as_dark()
    {
        var c = Color.Adaptive(Light, Dark);
        Assert.Equal(Dark.ToAnsiSequence(true, ColorProfile.TrueColor), c.ToAnsiSequence(true, ColorProfile.TrueColor));
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => Color.Adaptive(null!, Dark));
        Assert.Throws<ArgumentNullException>(() => Color.Adaptive(Light, null!));
    }

    [Fact]
    public void A_style_without_adaptive_colours_resolves_to_itself()
    {
        var plain = Style.Default.Foreground(Light).Bold();
        Assert.False(plain.HasAdaptiveColors);
        Assert.Equal(plain, plain.Resolve(false));
        Assert.True(Adaptive.HasAdaptiveColors);
    }

    [Fact]
    public void A_change_of_background_between_frames_repaints_everything()
    {
        var root = new TextBlock();
        var layout = LayoutEngine.Resolve(root, 4, 1);
        var ctx = new RenderContext(new Region(0, 0, 4, 1), Theme.Default, ColorProfile.TrueColor, layout, true);
        ctx.Write(0, 0, "ab", Adaptive);
        var first = ctx.ToAnsiFrame();

        ctx.Reset(new Region(0, 0, 4, 1), Theme.Default, ColorProfile.TrueColor, layout, true);
        ctx.Write(0, 0, "ab", Adaptive);
        Assert.Equal("", ctx.ToAnsiFrame()); // same background: nothing changed

        ctx.Reset(new Region(0, 0, 4, 1), Theme.Default, ColorProfile.TrueColor, layout, false);
        ctx.Write(0, 0, "ab", Adaptive);
        var changed = ctx.ToAnsiFrame();

        Assert.NotEqual(first, changed);
        Has("38;2;17;34;51", changed);
    }

    [Fact]
    public void The_renderer_passes_the_background_to_the_frame()
    {
        var root = new TextBlock("hi") { Style = Adaptive };
        var light = new Renderer().Render(root, 6, 1, Theme.Default, ColorProfile.TrueColor, hasDarkBackground: false);
        var dark = new Renderer().Render(root, 6, 1, Theme.Default, ColorProfile.TrueColor, hasDarkBackground: true);

        Has("38;2;17;34;51", light.Content);
        Has("38;2;221;238;255", dark.Content);
    }

    [Fact]
    public void Theme_Adaptive_follows_the_background_and_Default_stays_colourless()
    {
        var root = new TextBlock("hi");
        string Draw(Theme t, bool dark) =>
            new Renderer().Render(root, 6, 1, t, ColorProfile.TrueColor, dark).Content;

        Assert.NotEqual(Draw(Theme.Adaptive, true), Draw(Theme.Adaptive, false));
        Assert.Equal(Draw(Theme.Default, true), Draw(Theme.Default, false));
        Lacks("\x1b[38", Draw(Theme.Default, true));
    }

    // ── How the app learns the background ─────────────────────────────

    private sealed class StatedTerminal(bool? dark) : ITerminal
    {
        public int Width => 80;
        public int Height => 24;
        public bool? HasDarkBackground => dark;
        public void EnterRawMode() { }
        public void ExitRawMode() { }
        public void EnterAlternateScreen() { }
        public void ExitAlternateScreen() { }
        public void Write(string text) { }
        public void Flush() { }
        public void Clear() { }
        public void SetTitle(string title) { }
        public void Dispose() { }
        public void SetCursorVisible(bool visible) { }
        public void SetCursorPosition(int col, int row) { }
        public void EnableMouse(MouseMode mode = MouseMode.ButtonEvents) { }
        public void DisableMouse() { }
        public IObservable<InputEvent> Input => throw new NotSupportedException();
        public event EventHandler<TerminalResizedEventArgs>? Resized { add { } remove { } }
    }

    [Fact]
    public void The_callers_answer_wins_over_the_terminals()
    {
        Assert.Equal(false, App.ResolveHasDarkBackground(false, new StatedTerminal(true)));
    }

    [Fact]
    public void The_terminals_answer_is_used_when_the_caller_gave_none()
    {
        Assert.Equal(false, App.ResolveHasDarkBackground(null, new StatedTerminal(false)));
    }

    [Fact]
    public void A_terminal_that_knows_nothing_leaves_it_unknown_and_is_not_asked()
    {
        bool asked = false;
        Assert.Null(App.ResolveHasDarkBackground(null, new StatedTerminal(null), () => { asked = true; return true; }));
        Assert.False(asked);
    }

    [Fact]
    public void The_console_terminal_is_asked_when_nothing_else_says()
    {
        using var terminal = new AnsiTerminal();
        Assert.Equal(false, App.ResolveHasDarkBackground(null, terminal, () => false));
    }

    [Fact]
    public void A_host_stream_terminal_states_what_its_host_gave_and_is_never_asked_here()
    {
        using var terminal = new AnsiTerminal(new AnsiTerminalOptions
        {
            Output = new MemoryStream(), Input = new MemoryStream(), GetSize = () => new Size(80, 24),
            HasDarkBackground = false,
        });
        Assert.Equal(false, App.ResolveHasDarkBackground(null, terminal, () => true));
    }

    [Fact]
    public void Capabilities_carry_the_background()
    {
        Assert.Null(TerminalCapabilities.None.HasDarkBackground);
        Assert.Equal(false, new TerminalCapabilities { HasDarkBackground = false }.HasDarkBackground);
    }
}
