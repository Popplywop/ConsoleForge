using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

public class RendererTests
{
    /// <summary>Records the calls <see cref="Renderer.Flush"/> makes, optionally failing a write.</summary>
    private sealed class RecordingTerminal(bool failWrite = false) : ITerminal
    {
        public List<string> Calls { get; } = [];
        public int Width => 20;
        public int Height => 2;
        public void Write(string ansiText)
        {
            Calls.Add("Write");
            if (failWrite) throw new IOException("the terminal went away");
        }
        public void Clear() => Calls.Add("Clear");
        public void Flush() => Calls.Add("Flush");
        public void SetCursorVisible(bool visible) => Calls.Add("SetCursorVisible");
        public void SetCursorPosition(int col, int row) => Calls.Add("SetCursorPosition");
        public void SetTitle(string title) => Calls.Add("SetTitle");
        public void EnterAlternateScreen() { }
        public void ExitAlternateScreen() { }
        public void EnterRawMode() { }
        public void ExitRawMode() { }
        public void EnableMouse(MouseMode mode = MouseMode.ButtonEvents) { }
        public void DisableMouse() { }
        public void BeginSynchronizedUpdate() => Calls.Add("Begin");
        public void EndSynchronizedUpdate() => Calls.Add("End");
        public IObservable<InputEvent> Input => System.Reactive.Linq.Observable.Never<InputEvent>();
#pragma warning disable CS0067 // never raised: these tests do not resize
        public event EventHandler<TerminalResizedEventArgs>? Resized;
#pragma warning restore CS0067
        public void Dispose() { }
    }

    private static Renderer Rendered()
    {
        var renderer = new Renderer();
        renderer.Render(new TextBlock("hello"), 20, 2, Theme.Dark, ColorProfile.TrueColor);
        return renderer;
    }

    [Fact]
    public void Flush_WrapsTheFrameInASynchronizedUpdate()
    {
        var terminal = new RecordingTerminal();

        Rendered().Flush(terminal);

        // Begin before anything of the frame, End before the bytes go out.
        Assert.Equal("Begin", terminal.Calls[0]);
        Assert.Equal(["End", "Flush"], terminal.Calls[^2..]);
        Assert.Single(terminal.Calls, "Begin");
        Assert.Single(terminal.Calls, "End");
    }

    [Fact]
    public void Flush_EndsTheSynchronizedUpdate_WhenAWriteThrows()
    {
        var terminal = new RecordingTerminal(failWrite: true);

        Assert.Throws<IOException>(() => Rendered().Flush(terminal));

        Assert.Equal("Begin", terminal.Calls[0]);
        Assert.Equal("End", terminal.Calls[^1]);
    }
}
