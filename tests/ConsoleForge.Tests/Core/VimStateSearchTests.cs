using ConsoleForge.Core;
using static ConsoleForge.Tests.Core.VimKit;

namespace ConsoleForge.Tests.Core;

public class VimStateSearchTests
{
    private const string Doc = "|foo bar foo\nbaz foo";

    [Theory]
    [InlineData(Doc, "/foo<CR>", "foo bar |foo\nbaz foo")]
    [InlineData(Doc, "/foo<CR>n", "foo bar foo\nbaz |foo")]
    [InlineData(Doc, "/foo<CR>nn", "|foo bar foo\nbaz foo")]            // wraps
    [InlineData(Doc, "/foo<CR>N", "|foo bar foo\nbaz foo")]             // back to the start
    [InlineData(Doc, "/foo<CR>NN", "foo bar foo\nbaz |foo")]            // ... and round the other way
    [InlineData(Doc, "/baz<CR>", "foo bar foo\n|baz foo")]
    [InlineData(Doc, "/foo<CR>2n", "|foo bar foo\nbaz foo")]
    [InlineData("foo bar |foo", "?foo<CR>", "|foo bar foo")]
    [InlineData("foo bar |foo", "?foo<CR>n", "foo bar |foo")]           // n goes on in the same direction: wraps
    [InlineData("foo bar |foo", "?foo<CR>N", "foo bar |foo")]
    [InlineData(Doc, "/zzz<CR>", Doc)]
    [InlineData(Doc, "/foo<Esc>", Doc)]
    [InlineData(Doc, "/foo<CR>/<CR>", "foo bar foo\nbaz |foo")]          // empty pattern: the last one again
    [InlineData("fo|o", "/foo<CR>", "|foo")]                            // the match under the cursor, found by the wrap
    public void SearchMovesTheCursor(string before, string keys, string after) =>
        Assert.Equal(after, Show(From(before).Run(keys)));

    [Fact]
    public void Search_IsCaseInsensitiveForLowercasePatterns()
    {
        Assert.Equal("a |Foo foo", Show(From("|a Foo foo").Run("/foo<CR>")));
    }

    [Fact]
    public void Search_IsCaseSensitiveWhenThePatternHasACapital()
    {
        Assert.Equal("a foo |Foo", Show(From("|a foo Foo").Run("/Foo<CR>")));
        Assert.Equal("|a foo foo", Show(From("|a foo foo").Run("/Foo<CR>")));   // nothing matches
    }

    [Fact]
    public void Search_IsLiteral()
    {
        Assert.Equal("a |a.b", Show(From("|a a.b").Run("/a.b<CR>")));
        Assert.Equal("|axb", Show(From("|axb").Run("/a.b<CR>")));
        Assert.Equal("x |[1]", Show(From("|x [1]").Run("/[1]<CR>")));
    }

    [Fact]
    public void Search_ReportsWrapsAndMisses()
    {
        var s = From(Doc).Run("/foo<CR>nn");
        Assert.Equal("search hit BOTTOM, continuing at TOP", s.Message);
        Assert.Equal("", From(Doc).Run("/foo<CR>N").Message);
        Assert.Equal("search hit TOP, continuing at BOTTOM", From(Doc).Run("/foo<CR>NN").Message);
        Assert.Equal("E486: Pattern not found: zzz", From(Doc).Run("/zzz<CR>").Message);
        Assert.Equal("E35: No previous regular expression", From(Doc).Run("n").Message);
        Assert.Equal("E35: No previous regular expression", From(Doc).Run("/<CR>").Message);
    }

    [Fact]
    public void SearchLine_ShowsThePromptAndText()
    {
        var s = From(Doc).Run("/fo");
        Assert.Equal(VimMode.Search, s.Mode);
        Assert.Equal('/', s.Prompt);
        Assert.Equal("fo", s.CommandLine);
        Assert.Equal('?', From(Doc).Run("?").Prompt);
        Assert.Equal("foo", From(Doc).Run("/foo<CR>").LastSearch);
        Assert.True(From(Doc).Run("/foo<CR>").SearchForward);
        Assert.False(From(Doc).Run("?foo<CR>").SearchForward);
    }

    [Fact]
    public void Search_AfterBackwardSearchRemembersTheDirection()
    {
        var s = From("foo\nbar foo\n|baz foo").Run("?foo<CR>");
        Assert.Equal("foo\nbar |foo\nbaz foo", Show(s));
        Assert.Equal("|foo\nbar foo\nbaz foo", Show(s.Run("n")));
        Assert.Equal("foo\nbar |foo\nbaz foo", Show(s.Run("nN")));
    }

    [Fact]
    public void Search_InVisualModeExtendsTheSelection()
    {
        var s = From("|foo bar").Run("v/bar<CR>");
        Assert.Equal(VimMode.Visual, s.Mode);
        Assert.Equal((0, 0), s.VisualAnchor);
        Assert.Equal("foo |bar", Show(s));
        Assert.Equal("|ar", Show(s.Run("d")));
    }

    [Fact]
    public void Search_WithAnOperator_DeletesUpToTheMatch()
    {
        var s = From("|foo bar baz").Run("/baz<CR>").Run("0dn");
        Assert.Equal("|baz", Show(s));
    }

    [Fact]
    public void Search_BackspaceOnAnEmptyPatternCancels()
    {
        var s = From(Doc).Run("/<BS>");
        Assert.Equal(VimMode.Normal, s.Mode);
    }
}
