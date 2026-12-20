using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests;

/// <summary>Style.Link: validation of targets, and the OSC 8 runs the renderer emits.</summary>
public class HyperlinkTests
{
    // Ordinal on purpose: a culture-sensitive search ignores control characters, so the
    // default overloads find an escape sequence in almost any text.
    private static void Has(string needle, string haystack) => Assert.Contains(needle, haystack, StringComparison.Ordinal);
    private static void Lacks(string needle, string haystack) => Assert.DoesNotContain(needle, haystack, StringComparison.Ordinal);
    private static void Ends(string suffix, string text) => Assert.EndsWith(suffix, text, StringComparison.Ordinal);

    private const string Open = "\x1b]8;;";
    private const string St = "\x1b\\";
    private const string Close = "\x1b]8;;\x1b\\";

    private static string OpenOf(string uri) => Open + uri + St;

    private static readonly Style A = Style.Default.Link("https://example.com/a");
    private static readonly Style B = Style.Default.Link("https://example.com/b");

    private static RenderContext Ctx(int w, int h, Theme? theme = null)
    {
        var root = new TextBlock();
        var layout = LayoutEngine.Resolve(root, w, h);
        return new RenderContext(new Region(0, 0, w, h), theme ?? Theme.Default, ColorProfile.TrueColor, layout);
    }

    private static int Count(string haystack, string needle) =>
        (haystack.Length - haystack.Replace(needle, "").Length) / needle.Length;

    // ── Targets ───────────────────────────────────────────────────────

    [Fact]
    public void A_target_is_kept_in_its_escaped_absolute_form()
    {
        Assert.Equal("https://example.com/a", A.LinkTarget);
        Assert.Equal("file:///tmp/a%20b.txt", Style.Default.Link(new Uri("file:///tmp/a b.txt")).LinkTarget);
        Assert.Equal("https://example.com/%E7%95%8C", Style.Default.Link("https://example.com/界").LinkTarget);
        Assert.Equal("https://e.com/?a=1;b=2", Style.Default.Link("https://e.com/?a=1;b=2").LinkTarget);
        Assert.Equal("mailto:me@example.com", Style.Default.Link("mailto:me@example.com").LinkTarget);
    }

    [Theory]
    [InlineData("https://e.com/\x1b]52;c;AAAA\a")]   // an escape sequence of its own
    [InlineData("https://e.com/\x1b\\x")]             // ST, to end the link early
    [InlineData("https://e.com/a\ab")]                // BEL ends an OSC in many terminals
    [InlineData("https://e.com/a\nb")]
    [InlineData("https://e.com/a\rb")]
    [InlineData("https://e.com/a\tb")]
    [InlineData("https://e.com/a\u0000b")]
    [InlineData("https://e.com/a\u007Fb")]
    [InlineData("https://e.com/a\u009Bb")]            // one-byte CSI
    [InlineData("https://e.com/a\u0090b")]
    public void A_target_with_a_control_character_is_rejected(string target)
    {
        Assert.Throws<ArgumentException>(() => Style.Default.Link(target));
    }

    [Fact]
    public void A_uri_that_would_carry_a_control_character_is_escaped_never_sent_raw()
    {
        // Built from an already-parsed Uri, which has escaped the control character.
        var style = Style.Default.Link(new Uri("https://e.com/a%1Bb"));
        Assert.DoesNotContain('\x1b', style.LinkTarget!);
        Assert.All(style.LinkTarget!, c => Assert.InRange(c, '\x21', '\x7E'));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative/path")]
    [InlineData("/etc/passwd")]
    [InlineData("example.com")]
    public void A_target_that_is_not_absolute_is_rejected(string target)
    {
        Assert.Throws<ArgumentException>(() => Style.Default.Link(target));
    }

    [Fact]
    public void A_relative_uri_is_rejected_and_null_throws()
    {
        Assert.Throws<ArgumentException>(() => Style.Default.Link(new Uri("a/b", UriKind.Relative)));
        Assert.Throws<ArgumentNullException>(() => Style.Default.Link((Uri)null!));
        Assert.Throws<ArgumentNullException>(() => Style.Default.Link((string)null!));
    }

    [Fact]
    public void A_target_over_the_length_limit_is_rejected()
    {
        var ok = "https://e.com/" + new string('a', Hyperlink.MaxLength - "https://e.com/".Length);
        Assert.Equal(Hyperlink.MaxLength, Style.Default.Link(ok).LinkTarget!.Length);
        Assert.Throws<ArgumentException>(() => Style.Default.Link(ok + "a"));
    }

    // ── The style value ───────────────────────────────────────────────

    [Fact]
    public void Equality_includes_the_target()
    {
        Assert.Equal(A, Style.Default.Link("https://example.com/a"));
        Assert.NotEqual(A, B);
        Assert.NotEqual(A, Style.Default);
        Assert.NotEqual(A, A.UnsetLink());
        Assert.Equal(Style.Default, A.UnsetLink());
    }

    [Fact]
    public void A_link_survives_the_other_builders_and_inherits_when_unset()
    {
        var styled = A.Bold().Padding(1).Width(5).Align(HorizontalAlign.Center).Border(Borders.Rounded)
            .BorderTop(false).UnsetBold().UnsetForeground().UnsetBorder().Background(Color.Red);
        Assert.Equal("https://example.com/a", styled.LinkTarget);

        Assert.Equal("https://example.com/a", Style.Default.Bold().Inherit(A).LinkTarget);
        Assert.Equal("https://example.com/b", B.Inherit(A).LinkTarget);
        Assert.Equal("https://example.com/a", Style.Default.Foreground(Color.Red).Resolve(true).Link("https://example.com/a").LinkTarget);
    }

    [Fact]
    public void A_style_with_a_link_is_not_empty()
    {
        Assert.NotEqual(Style.Default, A);
        Assert.NotEqual("x", A.RenderChar('x'));
    }

    [Fact]
    public void Render_wraps_the_whole_text()
    {
        Assert.Equal(OpenOf("https://example.com/a") + "hi" + Close, A.Render("hi"));
        Assert.Equal(OpenOf("https://example.com/a") + "\x1b[1mhi\x1b[0m" + Close, A.Bold().Render("hi", ColorProfile.TrueColor));
    }

    // ── Emitted bytes ─────────────────────────────────────────────────

    [Fact]
    public void A_run_of_one_link_is_opened_once_and_closed_once()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "abc", A);

        var frame = ctx.ToAnsiFrame();

        Has(OpenOf("https://example.com/a") + "abc" + Close, frame);
        Assert.Equal(1, Count(frame, Open + "https"));
        Ends(Close, frame.TrimEnd());
    }

    [Fact]
    public void A_link_run_keeps_one_style_open_inside_it()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "abc", A.Foreground(Color.Red));

        var frame = ctx.ToAnsiFrame();

        Has(OpenOf("https://example.com/a") + "\x1b[31mabc" + Close, frame);
    }

    [Fact]
    public void Adjacent_links_to_different_targets_are_closed_and_reopened()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "ab", A);
        ctx.Write(2, 0, "cd", B);

        var frame = ctx.ToAnsiFrame();

        Has(
            OpenOf("https://example.com/a") + "ab" + Close + OpenOf("https://example.com/b") + "cd" + Close, frame);
    }

    [Fact]
    public void Adjacent_cells_of_the_same_link_written_apart_are_one_run()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "ab", A);
        ctx.Write(2, 0, "cd", A);

        var frame = ctx.ToAnsiFrame();

        Has(OpenOf("https://example.com/a") + "abcd" + Close, frame);
    }

    [Fact]
    public void A_link_followed_by_plain_text_is_closed_before_it()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "ab", A);
        ctx.Write(2, 0, "cd", Style.Default);

        var frame = ctx.ToAnsiFrame();

        Has(OpenOf("https://example.com/a") + "ab" + Close + "cd", frame);
    }

    [Fact]
    public void A_link_is_closed_before_the_cursor_moves_over_a_gap()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "ab", A);
        ctx.Write(5, 0, "cd", A);

        var frame = ctx.ToAnsiFrame();

        // The cells between them are drawn as the default blank, which is not a link.
        Lacks("ab" + Close + OpenOf("https://example.com/a") + "cd", frame);
        Assert.Equal(2, Count(frame, Open + "https"));
        Assert.Equal(2, Count(frame, Close));
    }

    [Fact]
    public void A_link_ending_a_row_is_closed_before_the_next_row()
    {
        var ctx = Ctx(4, 2);
        ctx.Write(0, 0, "abcd", A);
        ctx.Write(0, 1, "efgh", A);

        var frame = ctx.ToAnsiFrame();

        var first = frame.IndexOf(OpenOf("https://example.com/a") + "abcd" + Close, StringComparison.Ordinal);
        var second = frame.IndexOf(OpenOf("https://example.com/a") + "efgh" + Close, StringComparison.Ordinal);
        Assert.True(first >= 0 && second > first, frame);
        Assert.Equal(2, Count(frame, Open + "https"));
        Assert.Equal(2, Count(frame, Close));
    }

    [Fact]
    public void Wrapped_text_is_a_link_on_each_row_and_never_across_them()
    {
        var root = new TextBlock("hello world", A) { Wrap = true };
        var frame = new Renderer().Render(root, 6, 3, Theme.Default, ColorProfile.TrueColor).Content;

        Assert.Equal(Count(frame, Open + "https"), Count(frame, Close));
        // Every glyph is printed inside an open link, and the cursor moves are not.
        foreach (var move in System.Text.RegularExpressions.Regex.Matches(frame, @"\x1b\[\d+;\d+H"))
        {
            var before = frame[..((System.Text.RegularExpressions.Match)move).Index];
            Assert.Equal(Count(before, Open + "https"), Count(before, Close));
        }
    }

    [Fact]
    public void A_link_is_never_left_open_at_the_end_of_a_frame()
    {
        var ctx = Ctx(5, 1);
        ctx.Write(2, 0, "ab", A);
        var frame = ctx.ToAnsiFrame();

        Assert.Equal(Count(frame, Open + "https"), Count(frame, Close));
    }

    [Fact]
    public void A_frame_without_links_has_no_osc_8()
    {
        var ctx = Ctx(10, 2, Theme.Dark);
        ctx.Write(0, 0, "plain", Style.Default.Bold());
        ctx.Write(0, 1, "text", Style.Default.Foreground(Color.Red));

        Lacks("\x1b]8", ctx.ToAnsiFrame());
    }

    [Fact]
    public void Only_a_changed_target_is_emitted_again()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "ab", A);
        ctx.ToAnsiFrame();

        // The same link again: nothing changed.
        var layout = ctx.Layout;
        ctx.Reset(ctx.Region, Theme.Default, ColorProfile.TrueColor, layout);
        ctx.Write(0, 0, "ab", A);
        Assert.Equal("", ctx.ToAnsiFrame());

        // The same text and colours, another target.
        ctx.Reset(ctx.Region, Theme.Default, ColorProfile.TrueColor, layout);
        ctx.Write(0, 0, "ab", B);
        var changed = ctx.ToAnsiFrame();
        Has(OpenOf("https://example.com/b") + "ab" + Close, changed);
        Lacks("example.com/a", changed);

        // The link removed, text unchanged.
        ctx.Reset(ctx.Region, Theme.Default, ColorProfile.TrueColor, layout);
        ctx.Write(0, 0, "ab", Style.Default);
        var removed = ctx.ToAnsiFrame();
        Has("ab", removed);
        Lacks("\x1b]8;;h", removed);
    }

    [Fact]
    public void A_link_run_that_changes_in_the_middle_emits_only_the_changed_cells()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "abcd", A);
        ctx.ToAnsiFrame();

        ctx.Reset(ctx.Region, Theme.Default, ColorProfile.TrueColor, ctx.Layout);
        ctx.Write(0, 0, "ab", A);
        ctx.Write(2, 0, "cd", B);
        var frame = ctx.ToAnsiFrame();

        Has(OpenOf("https://example.com/b") + "cd" + Close, frame);
        Lacks("ab", frame);
        Lacks("example.com/a", frame);
    }

    [Fact]
    public void A_wide_glyph_inside_a_link_stays_one_run()
    {
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "a界b", A);

        Has(OpenOf("https://example.com/a") + "a界b" + Close, ctx.ToAnsiFrame());
    }

    [Fact]
    public void A_target_cannot_inject_through_the_frame()
    {
        // Whatever Uri makes of the text, the frame holds the escapes it was built from and
        // no other.
        var ctx = Ctx(10, 1);
        ctx.Write(0, 0, "ab", Style.Default.Link(new Uri("https://e.com/%1B%5D52%3Bc%3BAAAA%07")));

        var frame = ctx.ToAnsiFrame();

        Assert.Equal(1, Count(frame, Open + "https"));
        Lacks("\x1b]52", frame);
        Assert.False(frame.Contains('\a'));
    }

    [Fact]
    public void An_inline_frame_closes_the_link_before_each_relative_move()
    {
        var ctx = Ctx(4, 3);
        ctx.Write(0, 0, "ab", A);
        ctx.Write(0, 2, "cd", A);
        int row = 0;

        var frame = ctx.ToRelativeAnsiFrame(ref row);

        Assert.Equal(2, Count(frame, Open + "https"));
        Assert.Equal(2, Count(frame, Close));
        Has("ab" + Close, frame);
        Has("cd" + Close, frame);
    }

    [Fact]
    public void AppendCell_closes_a_link_it_was_not_asked_to_track()
    {
        var sb = new System.Text.StringBuilder();
        ReadOnlySpan<char> active = default;

        RenderContext.AppendCell(sb, A.RenderChar('x'), ref active);

        Assert.Equal(OpenOf("https://example.com/a") + "x" + Close, sb.ToString());
    }

    [Fact]
    public void Printing_above_an_inline_viewport_keeps_each_link_self_contained()
    {
        var renderer = new Renderer();
        renderer.UseInlineViewport(sizeToContent: true);
        using var terminal = new VirtualTerminal(20, 5);
        renderer.PrintAbove(StyledText.Of("see ", new StyledSpan("docs", A), " now"), ColorProfile.TrueColor);
        renderer.Render(new TextBlock("hi"), 20, 3, Theme.Default, ColorProfile.TrueColor);
        renderer.Flush(terminal);

        var snap = terminal.Snapshot();
        Assert.Equal("see docs now", snap.RowText(0).TrimEnd());
        Assert.Null(snap[0, 3].Style.Link);
        Assert.Equal("https://example.com/a", snap[0, 4].Style.Link);
        Assert.Equal("https://example.com/a", snap[0, 7].Style.Link);
        Assert.Null(snap[0, 8].Style.Link);
        Assert.Null(snap[1, 0].Style.Link);
    }

    // ── Through widgets, on a terminal ────────────────────────────────

    [Fact]
    public void A_span_can_be_a_link_inside_a_sentence()
    {
        var text = StyledText.Of("see ", new StyledSpan("the docs", A.Bold()), " now");
        var screen = Draw(new TextBlock(text), 20, 1);

        Assert.Equal("see the docs now", screen.RowText(0).TrimEnd());
        for (int c = 0; c < 16; c++)
            Assert.Equal(c is >= 4 and < 12 ? "https://example.com/a" : null, screen[0, c].Style.Link);
    }

    [Fact]
    public void A_wrapped_span_is_a_link_on_every_row_it_reaches()
    {
        var text = StyledText.Of("ab ", new StyledSpan("cd ef", A), " gh");
        var screen = Draw(new TextBlock(text), 5, 3);

        var linked = string.Concat(Enumerable.Range(0, 3).SelectMany(r => Enumerable.Range(0, 5).Select(c => (r, c)))
            .Where(p => screen[p.r, p.c].Style.Link is not null)
            .Select(p => screen[p.r, p.c].Grapheme)).Replace(" ", "");

        Assert.Equal("cdef", linked);
    }

    [Fact]
    public void A_block_style_link_reaches_every_span_that_sets_none_and_a_span_can_override()
    {
        var text = StyledText.Of("x", new StyledSpan("y", B), "z");
        var screen = Draw(new TextBlock(text, A), 5, 1);

        Assert.Equal("https://example.com/a", screen[0, 0].Style.Link);
        Assert.Equal("https://example.com/b", screen[0, 1].Style.Link);
        Assert.Equal("https://example.com/a", screen[0, 2].Style.Link);
    }

    [Fact]
    public void A_diffed_frame_that_moves_a_link_leaves_no_link_behind()
    {
        var renderer = new Renderer();
        using var terminal = new VirtualTerminal(10, 1);
        renderer.Render(new TextBlock("ab cd", A), 10, 1, Theme.Default, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        renderer.Render(new TextBlock("ab cd", B), 10, 1, Theme.Default, ColorProfile.TrueColor);
        renderer.Flush(terminal);

        var screen = terminal.Snapshot();
        for (int c = 0; c < 5; c++) Assert.Equal("https://example.com/b", screen[0, c].Style.Link);
        Assert.Null(screen[0, 7].Style.Link);
    }

    [Fact]
    public void Text_drawn_after_a_link_is_not_part_of_it_whatever_the_terminal_does_with_the_cursor()
    {
        using var terminal = new VirtualTerminal(10, 2);
        terminal.Write("\x1b[1;1H" + OpenOf("https://example.com/a") + "ab" + Close + "\x1b[2;1Hcd");

        var screen = terminal.Snapshot();
        Assert.Equal("https://example.com/a", screen[0, 1].Style.Link);
        Assert.Null(screen[1, 0].Style.Link);
    }

    private static ScreenSnapshot Draw(IWidget root, int w, int h)
    {
        var renderer = new Renderer();
        using var terminal = new VirtualTerminal(w, h);
        renderer.Render(root, w, h, Theme.Default, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        return terminal.Snapshot();
    }
}
