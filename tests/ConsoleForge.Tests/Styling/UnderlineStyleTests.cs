using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Testing.Ghostty;
using ConsoleForge.Widgets;
using Shape = ConsoleForge.Styling.UnderlineStyle;
using Seen = ConsoleForge.Testing.UnderlineStyle;

namespace ConsoleForge.Tests.Styling;

/// <summary>Underline styles (SGR 4:n): the bytes, the style value, and what a terminal draws.</summary>
public class UnderlineStyleTests
{
    private static string Open(Style style, ColorProfile profile) =>
        style.Render("x", profile).Split('x')[0];

    // ── Bytes ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Shape.Single, "\x1b[4m")]
    [InlineData(Shape.Double, "\x1b[4:2m")]
    [InlineData(Shape.Curly, "\x1b[4:3m")]
    [InlineData(Shape.Dotted, "\x1b[4:4m")]
    [InlineData(Shape.Dashed, "\x1b[4:5m")]
    public void ColonForm_IsSent_AtTrueColorAndAnsi256(Shape shape, string expected)
    {
        var style = Style.Default.Underline(shape);
        Assert.Equal(expected, Open(style, ColorProfile.TrueColor));
        Assert.Equal(expected, Open(style, ColorProfile.Ansi256));
    }

    [Theory]
    [InlineData(ColorProfile.Ansi)]
    [InlineData(ColorProfile.NoColor)]
    public void EveryStyle_DropsToAPlainUnderline_BelowAnsi256(ColorProfile profile)
    {
        foreach (var shape in Enum.GetValues<Shape>())
            Assert.Equal("\x1b[4m", Open(Style.Default.Underline(shape), profile));
    }

    [Fact]
    public void PlainUnderline_IsByteForByteWhatItWas()
    {
        Assert.Equal("\x1b[4mx\x1b[0m", Style.Default.Underline().Render("x", ColorProfile.TrueColor));
        Assert.Equal("\x1b[4mx\x1b[0m", Style.Default.Underline(true).Render("x", ColorProfile.Ansi));
        Assert.Equal("x", Style.Default.Underline(false).Render("x", ColorProfile.TrueColor));
        Assert.Equal(Style.Default.Underline(), Style.Default.Underline(Shape.Single));
    }

    [Fact]
    public void ColonForm_SitsBetweenSemicolonCodes()
    {
        var style = Style.Default.Bold().Underline(Shape.Curly).Italic();
        Assert.Equal("\x1b[1;3;4:3m", Open(style, ColorProfile.TrueColor));
    }

    [Fact]
    public void UndefinedStyle_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Style.Default.Underline((Shape)9));

    // ── Unset, override, inherit ──────────────────────────────────────────────

    [Fact]
    public void LastCallWins_BetweenStylesAndPlainSwitches()
    {
        var curly = Style.Default.Underline(Shape.Curly);
        Assert.Equal("\x1b[4:4m", Open(curly.Underline(Shape.Dotted), ColorProfile.TrueColor));
        Assert.Equal("\x1b[4m", Open(curly.Underline(), ColorProfile.TrueColor));
        Assert.Equal(Style.Default.Underline(), curly.Underline());
        Assert.Equal("x", curly.Underline(false).Render("x", ColorProfile.TrueColor));
    }

    [Fact]
    public void UnderlineFalse_ForgetsTheStyle()
    {
        var off = Style.Default.Underline(Shape.Curly).Underline(false);
        Assert.Equal(Style.Default.Underline(false), off);
        Assert.Equal("\x1b[4m", Open(off.Underline(), ColorProfile.TrueColor));
    }

    [Fact]
    public void UnsetUnderline_ClearsTheStyleToo()
    {
        Assert.Equal(Style.Default, Style.Default.Underline(Shape.Curly).UnsetUnderline());
        Assert.Equal("\x1b[1m", Open(Style.Default.Bold().Underline(Shape.Curly).UnsetUnderline(), ColorProfile.TrueColor));
    }

    [Fact]
    public void Inherit_CarriesTheStyleWithTheUnderline()
    {
        var parent = Style.Default.Underline(Shape.Dashed);
        Assert.Equal("\x1b[4:5m", Open(Style.Default.Inherit(parent), ColorProfile.TrueColor));
        Assert.Equal("\x1b[1;4:5m", Open(Style.Default.Bold().Inherit(parent), ColorProfile.TrueColor));
    }

    [Fact]
    public void Inherit_ChildsOwnUnderlineWins_WhateverItsStyle()
    {
        var parent = Style.Default.Underline(Shape.Dashed);
        Assert.Equal("\x1b[4:3m", Open(Style.Default.Underline(Shape.Curly).Inherit(parent), ColorProfile.TrueColor));
        Assert.Equal("\x1b[4m", Open(Style.Default.Underline().Inherit(parent), ColorProfile.TrueColor));
        Assert.Equal("x", Style.Default.Underline(false).Inherit(parent).Render("x", ColorProfile.TrueColor));
    }

    [Fact]
    public void Inherit_AnOffUnderline_StaysOff()
    {
        var parent = Style.Default.Underline(Shape.Curly).Underline(false);
        Assert.Equal("x", Style.Default.Inherit(parent).Render("x", ColorProfile.TrueColor));
    }

    // ── Equality and caches ───────────────────────────────────────────────────

    [Fact]
    public void StylesDifferingOnlyInUnderlineStyle_AreNotEqual()
    {
        var curly = Style.Default.Underline(Shape.Curly);
        var dotted = Style.Default.Underline(Shape.Dotted);
        Assert.NotEqual(curly, dotted);
        Assert.True(curly != dotted);
        Assert.Equal(curly, Style.Default.Underline(Shape.Dotted).Underline(Shape.Curly));
        Assert.Equal(curly.GetHashCode(), Style.Default.Underline(Shape.Curly).GetHashCode());
    }

    [Fact]
    public void StylesDifferingOnlyInUnderlineStyle_DoNotShareACachedCell()
    {
        var curly = Style.Default.Underline(Shape.Curly);
        var dotted = Style.Default.Underline(Shape.Dotted);
        // Same colours, same char, same profile: only the cache key's props differ.
        Assert.Equal("\x1b[4:3mq\x1b[0m", curly.RenderChar('q', ColorProfile.TrueColor));
        Assert.Equal("\x1b[4:4mq\x1b[0m", dotted.RenderChar('q', ColorProfile.TrueColor));
        Assert.Equal("\x1b[4:3mq\x1b[0m", curly.RenderCell("q", ColorProfile.TrueColor));
        Assert.Equal("\x1b[4:4mq\x1b[0m", dotted.RenderCell("q", ColorProfile.TrueColor));
    }

    // ── The colon form survives the frame ─────────────────────────────────────

    [Fact]
    public void AppendCell_KeepsTheColonFormIntact()
    {
        var sb = new System.Text.StringBuilder();
        ReadOnlySpan<char> active = default;
        var curly = Style.Default.Underline(Shape.Curly).RenderChar('a', ColorProfile.TrueColor);
        var curly2 = Style.Default.Underline(Shape.Curly).RenderChar('b', ColorProfile.TrueColor);
        var dotted = Style.Default.Underline(Shape.Dotted).RenderChar('c', ColorProfile.TrueColor);

        RenderContext.AppendCell(sb, curly, ref active);
        RenderContext.AppendCell(sb, curly2, ref active);
        RenderContext.AppendCell(sb, dotted, ref active);

        Assert.Equal("\x1b[4:3mab\x1b[0m\x1b[4:4mc", sb.ToString());
    }

    private static IWidget Row(Shape shape) =>
        new TextBlock("abc", Style.Default.Underline(shape));

    [Fact]
    public void ARedrawHappens_WhenOnlyTheUnderlineStyleChanges()
    {
        var renderer = new Renderer();
        var terminal = new VirtualTerminal(6, 1);

        renderer.Render(Row(Shape.Curly), 6, 1, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        Assert.Equal(Seen.Curly, terminal.Snapshot()[0, 1].Style.Underline);

        renderer.Render(Row(Shape.Dotted), 6, 1, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
        var snap = terminal.Snapshot();
        for (int c = 0; c < 3; c++)
            Assert.Equal(Seen.Dotted, snap[0, c].Style.Underline);
        Assert.Equal(Seen.None, snap[0, 3].Style.Underline);
    }

    [Fact]
    public void TheVirtualTerminal_ReadsEachStyleBack()
    {
        var terminal = new VirtualTerminal(6, 1);
        var renderer = new Renderer();
        foreach (var (shape, seen) in new[]
        {
            (Shape.Single, Seen.Single), (Shape.Double, Seen.Double), (Shape.Curly, Seen.Curly),
            (Shape.Dotted, Seen.Dotted), (Shape.Dashed, Seen.Dashed),
        })
        {
            renderer.Render(Row(shape), 6, 1, Theme.Dark, ColorProfile.TrueColor);
            renderer.Flush(terminal);
            Assert.Equal(seen, terminal.Snapshot()[0, 0].Style.Underline);
        }
    }

    [GhosttyFact]
    public void Ghostty_DrawsEachStyle_AndRedrawsWhenOnlyTheStyleChanges()
    {
        var terminal = new GhosttyTerminal(6, 1);
        var renderer = new Renderer();
        foreach (var (shape, seen) in new[]
        {
            (Shape.Single, Seen.Single), (Shape.Double, Seen.Double), (Shape.Curly, Seen.Curly),
            (Shape.Dotted, Seen.Dotted), (Shape.Dashed, Seen.Dashed), (Shape.Curly, Seen.Curly),
        })
        {
            renderer.Render(Row(shape), 6, 1, Theme.Dark, ColorProfile.TrueColor);
            renderer.Flush(terminal);
            Assert.Equal(seen, terminal.Snapshot()[0, 1].Style.Underline);
        }
        terminal.Dispose();
    }
}
