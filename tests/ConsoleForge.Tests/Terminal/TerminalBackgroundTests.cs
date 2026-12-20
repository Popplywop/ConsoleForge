using ConsoleForge.Terminal;

namespace ConsoleForge.Tests;

/// <summary>The OSC 11 background query: reply parsing, the light/dark verdict and the probe loop.</summary>
public class TerminalBackgroundTests
{
    private sealed class ScriptedReader(params string[] reads) : StdinReader
    {
        private int _next;

        internal override int Read(char[] buffer, int timeoutMs)
        {
            if (_next >= reads.Length) return Closed;
            var chunk = reads[_next++];
            chunk.CopyTo(0, buffer, 0, chunk.Length);
            return chunk.Length;
        }
    }

    private static List<InputEvent> Decode(string input)
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();
        decoder.Feed(input, events);
        decoder.Flush(events);
        return events;
    }

    [Theory]
    [InlineData("rgb:ffff/ffff/ffff", 255, 255, 255)]
    [InlineData("rgb:0000/0000/0000", 0, 0, 0)]
    [InlineData("rgb:ff/80/00", 255, 128, 0)]
    [InlineData("rgb:f/0/8", 255, 0, 136)]           // one digit scales by 17
    [InlineData("rgb:fff/000/800", 255, 0, 128)]     // three digits scale by 4095
    [InlineData("rgb:1c1c/1c1c/1c1c", 28, 28, 28)]
    [InlineData("RGB:FFFF/0000/00FF", 255, 0, 1)]
    public void Replies_of_one_to_four_digits_scale_to_eight_bits(string spec, int r, int g, int b)
    {
        Assert.True(TerminalBackground.TryParse(spec, out var pr, out var pg, out var pb));
        Assert.Equal((r, g, b), ((int)pr, (int)pg, (int)pb));
    }

    [Theory]
    [InlineData("")]
    [InlineData("rgb:")]
    [InlineData("rgb:ff/ff")]
    [InlineData("rgb:ff/ff/")]
    [InlineData("rgb://ff/ff")]
    [InlineData("rgb:fffff/00/00")]    // five digits
    [InlineData("rgb:gg/00/00")]
    [InlineData("rgb:ff/ff/ff/ff")]
    [InlineData("#ffffff")]
    [InlineData("rgb:+f/00/00")]
    [InlineData("rgb: f/00/00")]
    public void Malformed_replies_are_rejected(string spec)
    {
        Assert.False(TerminalBackground.TryParse(spec, out _, out _, out _));
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(28, 28, 28, true)]
    [InlineData(127, 127, 127, true)]
    [InlineData(128, 128, 128, false)]    // the threshold: half luminance is light
    [InlineData(255, 255, 255, false)]
    [InlineData(255, 255, 0, false)]      // yellow is bright to the eye
    [InlineData(0, 0, 255, true)]         // pure blue is dark to the eye
    public void Luminance_decides_light_or_dark(byte r, byte g, byte b, bool dark)
    {
        Assert.Equal(dark, TerminalBackground.IsDark(r, g, b));
    }

    [Theory]
    [InlineData("15;0", true)]
    [InlineData("0;15", false)]
    [InlineData("15;default;0", true)]
    [InlineData("0;7", false)]
    [InlineData("0;8", true)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("15;x", null)]
    [InlineData("15;99", null)]
    public void ColorFgBg_is_a_fallback_guess(string? value, bool? dark)
    {
        Assert.Equal(dark, TerminalBackground.FromColorFgBg(value));
    }

    [Theory]
    [InlineData("\a")]
    [InlineData("\x1b\\")]
    public void The_decoder_turns_an_osc_11_reply_into_an_event_with_either_terminator(string terminator)
    {
        var ev = Assert.Single(Decode($"\x1b]11;rgb:ffff/ffff/ffff{terminator}"));
        Assert.Equal(new BackgroundColorEvent(255, 255, 255), ev);
    }

    [Fact]
    public void A_malformed_osc_11_reply_is_dropped_and_never_typed()
    {
        Assert.Empty(Decode("\x1b]11;rgb:zz/zz/zz\a"));
        Assert.Empty(Decode("\x1b]11;?\a"));
    }

    [Fact]
    public void An_osc_11_reply_cut_off_by_the_end_of_input_is_not_typed()
    {
        Assert.Empty(Decode("\x1b]11;rgb:ffff/ff"));
    }

    [Fact]
    public void The_probe_reports_the_background_that_arrives_before_the_attributes_reply()
    {
        var result = TerminalProbe.AwaitReplies(
            new ScriptedReader("\x1b]11;rgb:ffff/ffff/ffff\a\x1b[?62c"), TimeSpan.FromSeconds(5));

        Assert.Equal(false, result.DarkBackground);
        Assert.Equal(KittyProbeResult.Unsupported, result.Kitty);
    }

    [Fact]
    public void The_probe_reads_a_dark_background_and_graphics_together_across_reads()
    {
        var result = TerminalProbe.AwaitReplies(
            new ScriptedReader("\x1b_Gi=31;OK\x1b\\\x1b]11;rgb:1c1c/", "1c1c/1c1c\x1b", "\\\x1b[?62c"), TimeSpan.FromSeconds(5));

        Assert.Equal(true, result.DarkBackground);
        Assert.Equal(KittyProbeResult.Supported, result.Kitty);
    }

    [Fact]
    public void A_terminal_that_ignores_the_query_leaves_the_background_unknown()
    {
        var result = TerminalProbe.AwaitReplies(new ScriptedReader("\x1b[?62c"), TimeSpan.FromSeconds(5));

        Assert.Null(result.DarkBackground);
    }

    [Fact]
    public void No_answer_at_all_returns_at_the_timeout_without_a_background()
    {
        var timeout = TimeSpan.FromSeconds(1);
        var result = TerminalProbe.AwaitReplies(new ScriptedReader(), timeout, elapsed: () => timeout);

        Assert.Null(result.DarkBackground);
        Assert.Equal(KittyProbeResult.Unknown, result.Kitty);
    }

    [Fact]
    public void The_query_is_osc_11_with_a_question_mark()
    {
        Assert.Equal("\x1b]11;?\a", TerminalBackground.Query);
        Assert.Contains(TerminalBackground.Query, TerminalProbe.BuildQueries());
    }
}
