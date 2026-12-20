using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Rendering.Fuzz;

/// <summary>A terminal a program can be drawn on and read back from.</summary>
internal sealed record FuzzTerminal(ITerminal Terminal, Func<ScreenSnapshot> Snapshot, Action<int, int> Resize) : IDisposable
{
    public static FuzzTerminal Virtual(int width, int height)
    {
        var terminal = new VirtualTerminal(width, height);
        return new FuzzTerminal(terminal, terminal.Snapshot, terminal.SimulateResize);
    }

    public void Dispose() => Terminal.Dispose();
}

/// <summary>The frame a <see cref="RenderProgram"/> is at, and the renderer drawing it.</summary>
internal sealed class FuzzRun
{
    private readonly IWidget[] _panels;
    private Node _view;
    private Theme _theme;
    private ColorProfile _profile = ColorProfile.TrueColor;
    private bool? _dark;

    public FuzzRun(RenderProgram program)
    {
        Width = program.Width;
        Height = program.Height;
        _view = program.First;
        _theme = RenderProgram.Themes[program.Theme];
        var panels = new List<IWidget>();
        foreach (var panel in program.Panels) panels.Add(panel.Build(panels));
        _panels = [.. panels];
    }

    public Renderer Renderer { get; } = new();

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>Takes one step; <paramref name="terminal"/> is the one it is being drawn on.</summary>
    public void Apply(Step step, FuzzTerminal terminal)
    {
        switch (step)
        {
            case Show s: _view = s.View; break;
            case Replace r: _view = _view.Replaced(r.At, r.With); break;
            case Cover c: _view = new Layers([_view, c.Top]); break;
            case Uncover: _view = _view is Layers { Nodes: [.. var under, _] } ? new Layers(under) : _view; break;
            case Resize r:
                (Width, Height) = (r.Width, r.Height);
                terminal.Resize(Width, Height);
                break;
            case UseTheme t: _theme = RenderProgram.Themes[t.Index]; break;
            case UseProfile p: _profile = p.Profile; break;
            case UseBackground b: _dark = b.Dark; break;
            case Invalidate: Renderer.Invalidate(); break;
            case Redraw: break;
            default: throw new InvalidOperationException($"no such step: {step}");
        }
    }

    /// <summary>Draws the current frame with <paramref name="renderer"/>, returning its bytes.</summary>
    public string Draw(Renderer renderer, ITerminal terminal)
    {
        var frame = renderer.Render(_view.Build(_panels), Width, Height, _theme, _profile, _dark);
        renderer.Flush(terminal);
        return frame.Content;
    }
}

/// <summary>Runs <see cref="RenderProgram"/>s and checks the screen after every frame.</summary>
internal static class RenderFuzz
{
    /// <summary>
    /// Checks <paramref name="tests"/> random programs. The seed is fixed, so a normal run
    /// tries the same ones every time and cannot turn red on a change that is not to blame.
    /// <c>CONSOLEFORGE_FUZZ_TESTS=n</c> tries n new ones instead, to go looking for bugs.
    /// </summary>
    public static void Check(Arbitrary<RenderProgram> programs, int tests, Action<RenderProgram> check)
    {
        var config = int.TryParse(Environment.GetEnvironmentVariable("CONSOLEFORGE_FUZZ_TESTS"), out int wanted)
            ? Config.QuickThrowOnFailure.WithMaxTest(wanted)
            : Config.QuickThrowOnFailure.WithMaxTest(tests).WithReplay(20261216, 1);
        Prop.ForAll(programs, check).Check(config);
    }

    /// <summary>
    /// Draws the program frame by frame on one terminal. After each, the screen must be what
    /// a new renderer draws on a blank terminal: it has no previous frame to diff against and
    /// no cached widgets, so neither can be wrong.
    /// </summary>
    /// <returns>The screen after each frame.</returns>
    public static List<ScreenSnapshot> AssertMatchesFullRedraw(RenderProgram program, Func<int, int, FuzzTerminal> create)
    {
        var run = new FuzzRun(program);
        var screens = new List<ScreenSnapshot>();
        using var terminal = create(program.Width, program.Height);
        // Where a full-screen app draws. On the primary screen a resize may re-wrap rows.
        terminal.Terminal.EnterAlternateScreen();

        Frame("the first frame");
        for (var i = 0; i < program.Steps.Length; i++)
        {
            run.Apply(program.Steps[i], terminal);
            Frame($"step {i}, {program.Steps[i]}");
        }
        return screens;

        void Frame(string when)
        {
            run.Draw(run.Renderer, terminal.Terminal);
            var screen = terminal.Snapshot();

            using var blank = create(run.Width, run.Height);
            blank.Terminal.EnterAlternateScreen();
            run.Draw(new Renderer(), blank.Terminal);
            AssertSame(blank.Snapshot(), screen, $"a full redraw (left) and the diffed frame (right) differ after {when}");
            screens.Add(screen);
        }
    }

    /// <summary>Compares everything a user can see: the cells, and the cursor unless it is hidden.</summary>
    public static void AssertSame(ScreenSnapshot expected, ScreenSnapshot actual, string message)
    {
        // A hidden cursor rests wherever the last cell drawn left it.
        var diffs = expected.Diff(actual)
            .Where(d => expected.CursorVisible || !d.StartsWith("cursor:", StringComparison.Ordinal))
            .ToList();
        Assert.True(diffs.Count == 0, $"{message}:\n  {string.Join("\n  ", diffs)}");
    }
}
