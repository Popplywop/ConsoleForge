using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

public class VimStateMotionTests
{
    [Theory]
    [InlineData("|abc def", "l", "a|bc def")]
    [InlineData("|abc def", "3l", "abc| def")]
    [InlineData("ab|c", "l", "ab|c")]                 // never past the last character
    [InlineData("ab|c", "5l", "ab|c")]
    [InlineData("abc| def", "h", "ab|c def")]
    [InlineData("abc| def", "10h", "|abc def")]
    [InlineData("|abc", "h", "|abc")]
    [InlineData("|abc", "<Right>", "a|bc")]
    [InlineData("a|bc", "<Left>", "|abc")]
    public void HorizontalMotions(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("a|bc\ndef\nghi", "j", "abc\nd|ef\nghi")]
    [InlineData("a|bc\ndef\nghi", "2j", "abc\ndef\ng|hi")]
    [InlineData("a|bc\ndef\nghi", "9j", "abc\ndef\ng|hi")]   // as far as it goes
    [InlineData("abc\ndef\ng|hi", "k", "abc\nd|ef\nghi")]
    [InlineData("a|bc", "j", "a|bc")]
    [InlineData("a|bc", "k", "a|bc")]
    [InlineData("abc\nd|ef", "<Up>", "a|bc\ndef")]
    [InlineData("a|bc\ndef", "<Down>", "abc\nd|ef")]
    public void VerticalMotions(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void VerticalMotion_RemembersTheColumnAcrossAShortLine()
    {
        var s = From("abcdef\nab\nabcdef");
        s = s.Run("$");
        Assert.Equal("abcde|f\nab\nabcdef", Show(s)); // on the last character
        Assert.Equal("abcdef\na|b\nabcdef", Show(s.Run("j")));
        Assert.Equal("abcdef\nab\nabcde|f", Show(s.Run("jj"))); // $ sticks to the end
        var t = From("abc|def\nab\nabcdef").Run("jj");
        Assert.Equal("abcdef\nab\nabc|def", Show(t));   // the column came back
    }

    [Fact]
    public void VerticalMotion_UsesDisplayColumnsForWideCharacters()
    {
        // 日本 is two cells each: column 4 is the start of the third cell pair.
        var s = From("日本語x\nabcdef").Run("ll");   // on 語, display column 4
        Assert.Equal("日本|語x\nabcdef", Show(s));
        Assert.Equal("日本語x\nabcd|ef", Show(s.Run("j")));
    }

    [Theory]
    [InlineData("  a|b c", "0", "|  ab c")]
    [InlineData("  a|b c", "^", "  |ab c")]
    [InlineData("a|b c", "$", "ab |c")]
    [InlineData("a|b\nc d\nef", "2$", "ab\nc |d\nef")]
    [InlineData("a|b", "3$", "a|b")]
    [InlineData("a|b", "<Home>", "|ab")]
    [InlineData("a|b", "<End>", "a|b")]
    [InlineData("    |", "^", "   | ")]   // blank line: the last blank
    public void LineMotions(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("a\nb\nc\n  d|", "gg", "|a\nb\nc\n  d")]
    [InlineData("  a\nb\nc|", "gg", "  |a\nb\nc")]
    [InlineData("|a\nb\n  c", "G", "a\nb\n  |c")]
    [InlineData("|a\nb\nc", "2G", "a\n|b\nc")]
    [InlineData("|a\nb\nc", "3gg", "a\nb\n|c")]
    [InlineData("|a\nb\nc", "99G", "a\nb\n|c")]
    [InlineData("|a\nb\nc", "1G", "|a\nb\nc")]
    public void LineJumps(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("|foo bar baz", "w", "foo |bar baz")]
    [InlineData("|foo bar baz", "2w", "foo bar |baz")]
    [InlineData("|foo bar baz", "9w", "foo bar ba|z")]
    [InlineData("|foo.bar baz", "w", "foo|.bar baz")]       // punctuation is its own word
    [InlineData("|foo.bar baz", "W", "foo.bar |baz")]
    [InlineData("foo| bar\nbaz", "w", "foo |bar\nbaz")]
    [InlineData("foo bar|\nbaz", "w", "foo bar\n|baz")]
    [InlineData("foo bar|\n\nbaz", "w", "foo bar\n|\nbaz")]  // an empty line is a word
    [InlineData("foo|\n   baz", "w", "foo\n   |baz")]
    [InlineData("foo |bar baz", "b", "|foo bar baz")]
    [InlineData("foo bar |baz", "2b", "|foo bar baz")]
    [InlineData("foo ba|r", "b", "foo |bar")]
    [InlineData("foo\n|bar", "b", "|foo\nbar")]
    [InlineData("foo\n\n|bar", "b", "foo\n|\nbar")]
    [InlineData("a.b|.c", "B", "|a.b.c")]
    [InlineData("|foo bar", "e", "fo|o bar")]
    [InlineData("fo|o bar", "e", "foo ba|r")]
    [InlineData("|foo bar", "2e", "foo ba|r")]
    [InlineData("|foo.bar", "e", "fo|o.bar")]
    [InlineData("|foo.bar", "E", "foo.ba|r")]
    [InlineData("fo|o\n\nbar", "e", "foo\n\nba|r")]
    [InlineData("|", "w", "|")]
    [InlineData("|", "b", "|")]
    [InlineData("|", "e", "|")]
    public void WordMotions(string before, string keys, string after) => Check(before, keys, after);

    [Theory]
    [InlineData("|a,b,c,d", "f,", "a|,b,c,d")]
    [InlineData("|a,b,c,d", "2f,", "a,b|,c,d")]
    [InlineData("|a,b,c,d", "9f,", "|a,b,c,d")]
    [InlineData("a,b,c,|d", "F,", "a,b,c|,d")]
    [InlineData("a,b,c,|d", "2F,", "a,b|,c,d")]
    [InlineData("|a,b,c,d", "t,", "|a,b,c,d")]           // already just before the comma
    [InlineData("|ab,c", "t,", "a|b,c")]
    [InlineData("a,b,c,|d", "T,", "a,b,c,|d")]
    [InlineData("a,b,c|,d", "T,", "a,b,|c,d")]
    [InlineData("|a,b,c,d", "f,;", "a,b|,c,d")]
    [InlineData("|a,b,c,d", "f,;,", "a|,b,c,d")]
    [InlineData("|a,b,c,d", "f,2;", "a,b,c|,d")]
    [InlineData("|ab,cd,e", "t,;", "ab,c|d,e")]            // ; after t moves on instead of staying
    [InlineData("ab,cd,|e", "T,;", "ab,|cd,e")]
    [InlineData("|abc", ";", "|abc")]
    public void FindMotions(string before, string keys, string after) => Check(before, keys, after);

    [Fact]
    public void Find_StepsOverAnEmojiAsOneCharacter()
    {
        var s = From("|a😀b").Run("lll");
        Assert.Equal("a😀|b", Show(s));
        Assert.Equal("a|😀b", Show(s.Run("h")));
    }

    [Fact]
    public void Find_DoesNotCrossLines()
    {
        Assert.Equal("|ab\ncd", Show(From("|ab\ncd").Run("fc")));
    }
}
