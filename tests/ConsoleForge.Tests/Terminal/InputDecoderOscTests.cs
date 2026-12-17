using System.Text;
using ConsoleForge.Core;
using ConsoleForge.Terminal;

namespace ConsoleForge.Tests;

/// <summary>
/// OSC replies in <see cref="InputDecoder"/>: the clipboard reply (OSC 52) comes out as an
/// event, any other OSC is consumed, and none of it is ever typed.
/// </summary>
public class InputDecoderOscTests
{
    private const string Bel = "\a";
    private const string St = "\x1b\\";

    private static string Reply(string text, string selection = "c", string terminator = Bel) =>
        $"\x1b]52;{selection};{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}{terminator}";

    private static List<InputEvent> Decode(string input, bool flush = true)
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();
        decoder.Feed(input, events);
        if (flush) decoder.Flush(events);
        return events;
    }

    private static List<InputEvent> DecodeInChunks(string input, int size)
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();
        for (int i = 0; i < input.Length; i += size)
            decoder.Feed(input.AsSpan(i, Math.Min(size, input.Length - i)), events);
        decoder.Flush(events);
        return events;
    }

    private static void AssertOnlyClipboard(string text, IReadOnlyList<InputEvent> events) =>
        Assert.Equal(new ClipboardInputEvent(new ClipboardMsg(text)), Assert.Single(events));

    [Theory]
    [InlineData(Bel)]
    [InlineData(St)]
    public void A_clipboard_reply_is_delivered_with_either_terminator(string terminator)
    {
        AssertOnlyClipboard("héllo 😀\nline two", Decode(Reply("héllo 😀\nline two", terminator: terminator)));
    }

    [Theory]
    [InlineData("c")]
    [InlineData("p")]
    [InlineData("s")]
    [InlineData("0")]
    [InlineData("")]
    [InlineData("pc")]
    public void Any_selection_field_is_accepted(string selection)
    {
        AssertOnlyClipboard("hi", Decode(Reply("hi", selection)));
    }

    [Fact]
    public void An_empty_clipboard_is_an_empty_text()
    {
        AssertOnlyClipboard("", Decode("\x1b]52;c;" + Bel));
    }

    [Fact]
    public void Text_is_UTF8_and_invalid_bytes_are_replaced()
    {
        string base64 = Convert.ToBase64String([0xFF, (byte)'A', 0xC3]);
        AssertOnlyClipboard("�A�", Decode($"\x1b]52;c;{base64}{Bel}"));
    }

    [Theory]
    [InlineData(Bel)]
    [InlineData(St)]
    public void A_reply_split_at_every_position_is_one_event_and_no_keys(string terminator)
    {
        string input = Reply("héllo wörld ✓ 😀", terminator: terminator);
        for (int split = 1; split < input.Length; split++)
        {
            var decoder = new InputDecoder();
            var events = new List<InputEvent>();
            decoder.Feed(input.AsSpan(0, split), events);
            decoder.Feed(input.AsSpan(split), events);
            // A key right behind it shows the decoder is back to normal.
            decoder.Feed("q", events);

            Assert.True(events.Count == 2, $"split at {split}: {events.Count} events");
            Assert.Equal(new ClipboardInputEvent(new ClipboardMsg("héllo wörld ✓ 😀")), events[0]);
            Assert.Equal(ConsoleKey.Q, Assert.IsType<KeyInputEvent>(events[1]).Key.Key);
        }
    }

    [Fact]
    public void A_large_reply_arriving_over_many_reads_is_delivered_whole()
    {
        string text = string.Concat(Enumerable.Range(0, 100_000).Select(i => (char)('a' + i % 26))) + "é😀";

        foreach (int size in new[] { 1, 7, 4096, 65536 })
        {
            string input = Reply(text);
            Assert.True(input.Length < InputDecoder.MaxOscLength);
            AssertOnlyClipboard(text, DecodeInChunks(input, size));
        }
    }

    [Fact]
    public void A_reply_longer_than_the_limit_is_dropped_whole_and_the_next_key_is_a_key()
    {
        string body = new('A', InputDecoder.MaxOscLength + 5000);
        var events = DecodeInChunks($"\x1b]52;c;{body}{Bel}q", 4096);

        Assert.Equal(ConsoleKey.Q, Assert.IsType<KeyInputEvent>(Assert.Single(events)).Key.Key);
    }

    [Fact]
    public void An_oversized_reply_whose_terminator_never_comes_is_dropped_on_flush()
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();
        decoder.Feed("\x1b]52;c;" + new string('A', InputDecoder.MaxOscLength + 10), events);
        Assert.Equal(InputDecoder.PasteTimeoutMs, decoder.PendingTimeoutMs);

        decoder.Flush(events);
        decoder.Feed("q", events);

        Assert.Equal(ConsoleKey.Q, Assert.IsType<KeyInputEvent>(Assert.Single(events)).Key.Key);
        Assert.Equal(0, decoder.PendingTimeoutMs);
    }

    [Theory]
    [InlineData("!!!!")]                // not base64 at all
    [InlineData("aGk")]                 // missing padding
    [InlineData("aG=k")]                // padding in the middle
    [InlineData("aGk===")]              // too much padding
    [InlineData("aGk=aGk=")]            // padding before the end
    [InlineData("aG k=")]               // whitespace
    [InlineData("aGk-")]                // URL-safe alphabet
    [InlineData("é===")]                // not ASCII
    [InlineData("?")]                   // the request itself, echoed back
    public void Undecodable_base64_is_dropped_and_never_typed(string data)
    {
        Assert.Empty(Decode($"\x1b]52;c;{data}{Bel}"));
        Assert.Empty(Decode($"\x1b]52;c;{data}{St}"));
    }

    [Theory]
    [InlineData("\x1b]52;c" )]          // no data field
    [InlineData("\x1b]52;x;aGk=")]      // not a selection
    [InlineData("\x1b]52;C;aGk=")]      // selections are lower case
    [InlineData("\x1b]52;c;aGk=;more")] // a field too many
    [InlineData("\x1b]52")]             // nothing after the number
    [InlineData("\x1b]520;c;aGk=")]     // another number
    public void A_malformed_52_reply_is_dropped(string prefix)
    {
        Assert.Empty(Decode(prefix + Bel));
    }

    [Theory]
    [InlineData("\x1b]11;rgb:0000/0000/0000\a")]
    [InlineData("\x1b]11;rgb:0000/0000/0000\x1b\\")]
    [InlineData("\x1b]0;a title\a")]
    [InlineData("\x1b]7;file:///tmp\a")]
    [InlineData("\x1b]999\a")]
    public void An_unknown_OSC_reply_is_consumed_and_dropped(string input)
    {
        var events = Decode(input + "q");

        Assert.Equal(ConsoleKey.Q, Assert.IsType<KeyInputEvent>(Assert.Single(events)).Key.Key);
    }

    [Fact]
    public void Replies_in_a_row_each_come_out()
    {
        var events = Decode(Reply("one") + "\x1b]11;rgb:1/2/3\a" + Reply("two", terminator: St) + "z");

        Assert.Collection(events,
            e => Assert.Equal(new ClipboardInputEvent(new ClipboardMsg("one")), e),
            e => Assert.Equal(new ClipboardInputEvent(new ClipboardMsg("two")), e),
            e => Assert.Equal(ConsoleKey.Z, Assert.IsType<KeyInputEvent>(e).Key.Key));
    }

    [Fact]
    public void A_lone_ESC_bracket_is_still_Alt_bracket_after_the_timeout()
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();

        decoder.Feed("\x1b]", events);
        Assert.Empty(events);
        Assert.Equal(InputDecoder.EscapeTimeoutMs, decoder.PendingTimeoutMs);

        decoder.Flush(events);
        var key = Assert.IsType<KeyInputEvent>(Assert.Single(events)).Key;
        Assert.Equal(']', key.Character);
        Assert.True(key.Alt);
    }

    [Fact]
    public void Alt_bracket_followed_by_a_non_digit_is_two_keys_at_once()
    {
        var events = Decode("\x1b]x", flush: false);

        Assert.Collection(events,
            e => Assert.True(Assert.IsType<KeyInputEvent>(e).Key is { Alt: true, Character: ']' }),
            e => Assert.Equal(ConsoleKey.X, Assert.IsType<KeyInputEvent>(e).Key.Key));
    }

    [Theory]
    [InlineData("\x1b]52;")]
    [InlineData("\x1b]52;c;aGk")]
    [InlineData("\x1b]11;rgb:0000/00")]
    [InlineData("\x1b]52;c;aGk=\x1b")]   // the ESC may have been the start of ST
    public void A_recognised_reply_that_goes_quiet_is_waited_for_then_dropped_not_typed(string held)
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();

        decoder.Feed(held, events);
        Assert.Empty(events);
        Assert.Equal(InputDecoder.PasteTimeoutMs, decoder.PendingTimeoutMs);

        decoder.Flush(events);
        Assert.Empty(events);
        Assert.Equal(0, decoder.PendingTimeoutMs);

        // Back to normal: the trailing ESC went with the reply instead of becoming Escape.
        decoder.Feed("q", events);
        Assert.Equal(ConsoleKey.Q, Assert.IsType<KeyInputEvent>(Assert.Single(events)).Key.Key);
    }

    [Theory]
    [InlineData("\x1b]5")]
    [InlineData("\x1b]52")]
    public void A_number_not_yet_followed_by_a_semicolon_is_Alt_bracket_and_keys_after_the_timeout(string held)
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();

        decoder.Feed(held, events);
        Assert.Empty(events);
        Assert.Equal(InputDecoder.SequenceTimeoutMs, decoder.PendingTimeoutMs);

        decoder.Flush(events);
        Assert.True(Assert.IsType<KeyInputEvent>(events[0]).Key is { Alt: true, Character: ']' });
        Assert.Equal(held.Length - 1, events.Count);
        Assert.All(events.Skip(1), e => Assert.IsType<KeyInputEvent>(e));
    }

    [Fact]
    public void A_number_followed_by_something_else_is_Alt_bracket_and_keys_at_once()
    {
        var events = Decode("\x1b]5x", flush: false);

        Assert.True(Assert.IsType<KeyInputEvent>(events[0]).Key is { Alt: true, Character: ']' });
        Assert.Equal(3, events.Count);
        Assert.DoesNotContain(events, e => e is ClipboardInputEvent);
    }

    [Fact]
    public void A_recognised_reply_broken_off_by_another_sequence_is_dropped_up_to_it()
    {
        var events = Decode("\x1b]52;c;aGk\x1b[A", flush: false);

        Assert.Equal(ConsoleKey.UpArrow, Assert.IsType<KeyInputEvent>(Assert.Single(events)).Key.Key);
    }

    [Fact]
    public void A_recognised_reply_broken_off_by_ESC_ESC_leaves_the_ESCs_to_decode_as_usual()
    {
        var events = Decode("\x1b]52;c;aGk\x1b\x1b[A", flush: false);

        Assert.Collection(events,
            e => Assert.Equal(ConsoleKey.Escape, Assert.IsType<KeyInputEvent>(e).Key.Key),
            e => Assert.Equal(ConsoleKey.UpArrow, Assert.IsType<KeyInputEvent>(e).Key.Key));
    }

    [Fact]
    public void A_pause_inside_an_oversized_reply_does_not_type_its_tail()
    {
        var decoder = new InputDecoder();
        var events = new List<InputEvent>();
        decoder.Feed("\x1b]52;c;" + new string('A', InputDecoder.MaxOscLength + 10), events);

        // A pause, but shorter than the timeout: the reader has not flushed.
        Assert.Equal(InputDecoder.PasteTimeoutMs, decoder.PendingTimeoutMs);
        decoder.Feed("QUJD\aq", events);

        Assert.Equal(ConsoleKey.Q, Assert.IsType<KeyInputEvent>(Assert.Single(events)).Key.Key);
    }

    [Fact]
    public void OSC_text_inside_a_bracketed_paste_is_paste_text()
    {
        string pasted = Reply("hi") + "\x1b]11;x\a";
        var events = Decode("\x1b[200~" + pasted + "\x1b[201~");

        Assert.Equal(pasted, Assert.IsType<PasteInputEvent>(Assert.Single(events)).Text);
    }

    [Fact]
    public void A_paste_that_follows_a_reply_is_a_paste()
    {
        var events = Decode(Reply("hi") + "\x1b[200~x\x1b[201~");

        Assert.Equal(new ClipboardInputEvent(new ClipboardMsg("hi")), events[0]);
        Assert.Equal("x", Assert.IsType<PasteInputEvent>(events[1]).Text);
    }
}
