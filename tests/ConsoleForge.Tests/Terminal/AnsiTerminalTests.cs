using System.Text;
using ConsoleForge.Layout;
using ConsoleForge.Terminal;

// note: not ConsoleForge.Tests.Terminal — that would shadow the
// ConsoleForge.Terminal namespace for sibling tests using Terminal.* refs
namespace ConsoleForge.Tests;

/// <summary>Regression tests for terminal teardown — the quit path must
/// restore the hardware cursor (issue: cursor stayed hidden after quit).</summary>
public class AnsiTerminalTests
{
    [Theory]
    [InlineData("é")]   // 2 bytes in UTF-8, 1 in Latin-1
    [InlineData("─")]   // box drawing: no Latin-1 / code page 1252 equivalent
    [InlineData("😀")]  // outside the BMP: a surrogate pair in UTF-16
    public void Flush_WritesUtf8_WhateverTheConsoleEncoding(string text)
    {
        // Regression: output followed Console.OutputEncoding, so under a non-UTF-8 locale
        // or Windows code page a wide glyph became '?', one column where the frame diff
        // assumed two, and the rest of the row drifted.
        var output = new MemoryStream();
        using var terminal = Over(output);

        terminal.Write(text);
        terminal.Flush();

        Assert.Equal(new UTF8Encoding(false).GetBytes(text), output.ToArray());
    }

    // Output is captured from the stream AnsiTerminal writes to: it encodes UTF-8 itself
    // and writes bytes, so Console.SetOut no longer sees it.
    private static string Text(MemoryStream output) => Encoding.UTF8.GetString(output.ToArray());

    private static AnsiTerminal Over(Stream output, Stream? input = null) => new(new AnsiTerminalOptions
    {
        Output  = output,
        Input   = input ?? Stream.Null,
        GetSize = () => new Size(80, 24),
    });

    [Fact]
    public void SetCursorVisible_WritesImmediately_NotBuffered()
    {
        var output = new MemoryStream();
        using var terminal = Over(output);

        terminal.SetCursorVisible(true);

        // Regression: this used to land in the render buffer, which the
        // quit path never flushes — the cursor stayed hidden after exit.
        Assert.Contains("\x1b[?25h", Text(output));
    }

    [Fact]
    public void Dispose_ShowsCursor_AfterLeavingAlternateScreen()
    {
        var output = new MemoryStream();
        var terminal = Over(output);

        terminal.Dispose();

        string text = Text(output);
        int altScreenExit = text.IndexOf("\x1b[?1049l", StringComparison.Ordinal);
        int cursorShow = text.LastIndexOf("\x1b[?25h", StringComparison.Ordinal);
        Assert.True(altScreenExit >= 0, "Dispose must exit the alternate screen");
        // Order matters: ?1049l restores saved cursor state on VTE/tmux,
        // re-hiding a cursor that was shown while still on the alt screen.
        Assert.True(cursorShow > altScreenExit,
            "Dispose must show the cursor after exiting the alternate screen");
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var output = new MemoryStream();
        var terminal = Over(output);

        terminal.Dispose();
        long lengthAfterFirst = output.Length;
        terminal.Dispose();

        Assert.True(lengthAfterFirst > 0, "the first Dispose must write its teardown");
        Assert.Equal(lengthAfterFirst, output.Length);
    }
}
