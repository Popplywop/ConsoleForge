using System.Drawing;
using System.Text;
using SharpConsoleUI;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using CharacterBuffer = SharpConsoleUI.Layout.CharacterBuffer;
using SuColor = SharpConsoleUI.Color;
using SuSize = SharpConsoleUI.Helpers.Size;

namespace ConsoleForge.Comparison;

/// <summary>
/// SharpConsoleUI through public API only. Its <c>HeadlessConsoleDriver</c> composes and
/// diffs every frame but suppresses the final write, so its output is never observable.
/// This adapter supplies its own <see cref="IConsoleDriver"/> around the public
/// <see cref="ConsoleBuffer"/> with <see cref="ConsoleBuffer.SuppressConsoleOutput"/> off;
/// the buffer then writes the diffed ANSI frame to <c>Console.Out</c>, which is pointed at
/// an in-memory writer for the duration of each frame.
/// </summary>
/// <remarks>
/// Swapping <c>Console.Out</c> per frame (rather than once) keeps BenchmarkDotNet's own
/// console traffic intact, and costs a few allocations per frame that the other frameworks
/// do not pay; it is small next to a frame but it is in the number.
/// </remarks>
internal sealed class SharpConsoleUiAdapter : IFrameSource
{
    sealed class CapturingDriver : IConsoleDriver
    {
        readonly object _lock = new();
        readonly SuSize _size = new(Workloads.Width, Workloads.Height);
        ConsoleBuffer? _buffer;

        public SuSize ScreenSize => _size;
        public bool SupportsBlockingLoop => false;
        public long FrameNumber => _buffer?.FrameNumber ?? 0;

#pragma warning disable CS0067 // never raised: no input in a benchmark
        public event EventHandler<ConsoleKeyInfo>? KeyPressed;
        public event EventHandler<string>? Paste;
        public event IConsoleDriver.MouseEventHandler? MouseEvent;
        public event EventHandler<SuSize>? ScreenResized;
#pragma warning restore CS0067

        public void Initialize(ConsoleWindowSystem windowSystem) =>
            _buffer = new ConsoleBuffer(_size.Width, _size.Height, windowSystem.Options, _lock) { SuppressConsoleOutput = false };

        public void Clear() => _buffer?.Clear();
        public void Flush() => _buffer?.Render();
        public void Start() { }
        public void Stop() { }
        public void SetCursorPosition(int x, int y) { }
        public void SetCursorVisible(bool visible) { }
        public void SetCursorShape(CursorShape shape) { }
        public void ResetCursorShape() { }
        public void SetNarrowCell(int x, int y, char character, SuColor fg, SuColor bg) => _buffer?.SetNarrowCell(x, y, character, fg, bg);
        public void FillCells(int x, int y, int width, char character, SuColor fg, SuColor bg) => _buffer?.FillCells(x, y, width, character, fg, bg);
        public int GetDirtyCharacterCount() => _buffer?.GetDirtyCharacterCount() ?? 0;
        public void InvalidateFrontBuffer() => _buffer?.InvalidateFrontBuffer();
        public void WriteBufferRegion(int destX, int destY, CharacterBuffer source, int srcX, int srcY, int width, SuColor fallbackBg) =>
            _buffer?.SetCellsFromBuffer(destX, destY, source, srcX, srcY, width, fallbackBg);
    }

    sealed class Capture : TextWriter
    {
        public readonly StringBuilder Text = new();
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) => Text.Append(value);
        public override void Write(string? value) => Text.Append(value);
        public override void Write(char[] buffer, int index, int count) => Text.Append(buffer, index, count);
        public override void Write(ReadOnlySpan<char> buffer) => Text.Append(buffer);
    }

    readonly Capture _capture = new();
    readonly ConsoleWindowSystem _system;
    readonly TableControl? _table;
    readonly MarkupControl[]? _lines;
    int _flip;

    static string Colored(string text, byte r, byte g, byte b) => $"[rgb({r},{g},{b})]{text}[/]";

    public SharpConsoleUiAdapter(Workload workload)
    {
        _system = new ConsoleWindowSystem(new CapturingDriver(),
            ConsoleWindowSystemOptions.Create(false, false, 60) with { ShowTopPanel = false, ShowBottomPanel = false });
        var window = new Window(_system)
        {
            Title = "", Left = 0, Top = 0, Width = Workloads.Width, Height = Workloads.Height,
            BorderStyle = BorderStyle.None, IsResizable = false, IsMovable = false, IsClosable = false, ShowTitle = false,
        };
        if (workload == Workload.Table)
        {
            _table = new TableControl { BorderStyle = BorderStyle.Single };
            _table.AddColumn("[bold]Name[/]");
            _table.AddColumn("[bold]Size[/]");
            _table.AddColumn("[bold]Modified[/]");
            var (r, g, b) = Workloads.SizeColor;
            for (int i = 0; i < Workloads.Rows; i++)
                _table.AddRow(Workloads.Name(i), Colored(Workloads.Size(i), r, g, b), Workloads.Modified(i));
            window.AddControl(_table);
        }
        else
        {
            _lines = new MarkupControl[Workloads.Rows];
            for (int i = 0; i < Workloads.Rows; i++)
            {
                var (r, g, b) = Workloads.Foreground(i);
                _lines[i] = new MarkupControl(new List<string> { Colored(Workloads.Line(i), r, g, b) });
                window.AddControl(_lines[i]);
            }
        }
        _system.AddWindow(window, true);
        Frame();
    }

    /// <summary>Runs one frame of the window system and returns what the driver wrote.</summary>
    string Frame()
    {
        var original = Console.Out;
        _capture.Text.Clear();
        Console.SetOut(_capture);
        try { _system.ProcessOnce(); }
        finally { Console.SetOut(original); }
        return _capture.Text.ToString();
    }

    public string Cold()
    {
        _system.ForceFullRepaint(); // also resets the driver front buffer, so every cell is re-emitted
        return Frame();
    }

    public string Changed()
    {
        _flip ^= 1;
        if (_table is not null) _table.UpdateCell(Workloads.Changed, 0, Workloads.ChangedName(_flip));
        else
        {
            var (r, g, b) = Workloads.Foreground(Workloads.Changed);
            _lines![Workloads.Changed].Text = Colored(Workloads.ChangedLine(_flip), r, g, b);
        }
        return Frame();
    }
}
