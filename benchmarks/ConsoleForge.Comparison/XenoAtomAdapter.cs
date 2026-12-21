using System.Text;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Testing;

namespace ConsoleForge.Comparison;

/// <summary>
/// XenoAtom.Terminal.UI through public API only: a <see cref="TerminalApp"/> on a
/// <see cref="VirtualTerminalBackend"/> whose output writer is ours, stepped one frame at a
/// time by <see cref="TerminalAppDriver"/> (the library's own test harness). The backend is
/// handed a writer over a <see cref="StringBuilder"/> we can clear between frames;
/// <c>InMemoryTerminalBackend.GetOutText()</c> would return everything ever written, so later
/// frames would cost more than earlier ones.
/// </summary>
internal sealed class XenoAtomAdapter : IFrameSource
{
    readonly StringBuilder _out = new();
    readonly TerminalApp _app;
    readonly TerminalAppDriver _driver;
    readonly Markup _changed;
    readonly bool _table;
    int _flip;

    static string Colored(string text, byte r, byte g, byte b) => $"[#{r:x2}{g:x2}{b:x2}]{text}[/]";

    public XenoAtomAdapter(Workload workload)
    {
        _table = workload == Workload.Table;
        Visual root;
        Markup? changed = null;
        if (_table)
        {
            var t = new Table();
            t.Headers(new Markup("[bold]Name[/]"), new Markup("[bold]Size[/]"), new Markup("[bold]Modified[/]"));
            var (r, g, b) = Workloads.SizeColor;
            for (int i = 0; i < Workloads.Rows; i++)
            {
                var name = new Markup(Workloads.Name(i));
                if (i == Workloads.Changed) changed = name;
                t.AddRow(new Visual[] { name, new Markup(Colored(Workloads.Size(i), r, g, b)), new Markup(Workloads.Modified(i)) });
            }
            root = new Border(t);
        }
        else
        {
            var lines = new Visual[Workloads.Rows];
            for (int i = 0; i < Workloads.Rows; i++)
            {
                var (r, g, b) = Workloads.Foreground(i);
                var line = new Markup(Colored(Workloads.Line(i), r, g, b));
                if (i == Workloads.Changed) changed = line;
                lines[i] = line;
            }
            root = new VStack(lines);
        }
        _changed = changed!; // set when i == Workloads.Changed, which is inside 0..Rows-1

        var backend = new VirtualTerminalBackend(
            new StringWriter(_out), new StringWriter(), new TerminalSize(Workloads.Width, Workloads.Height),
            new TerminalCapabilities
            {
                AnsiEnabled = true,
                ColorLevel = TerminalColorLevel.TrueColor,
                IsInputRedirected = false,
                IsOutputRedirected = false,
                SupportsAlternateScreen = true,
                SupportsCursorVisibility = true,
            }, disposeWriters: true);
        _app = new TerminalApp(root, new TerminalInstance(backend),
            new TerminalAppOptions { HostKind = XenoAtom.Terminal.UI.Hosting.TerminalHostKind.Fullscreen });
        _driver = new TerminalAppDriver(_app);
        _driver.Start();
        _driver.Tick();
        _out.Clear();
    }

    string TakeOutput()
    {
        var s = _out.ToString();
        _out.Clear();
        return s;
    }

    /// <summary>Asks for a full-screen render, then runs one frame.</summary>
    public string Cold()
    {
        _app.RequestFullRender();
        _driver.Tick();
        return TakeOutput();
    }

    public string Changed()
    {
        _flip ^= 1;
        if (_table) _changed.Text = Workloads.ChangedName(_flip);
        else
        {
            var (r, g, b) = Workloads.Foreground(Workloads.Changed);
            _changed.Text = Colored(Workloads.ChangedLine(_flip), r, g, b);
        }
        _driver.Tick();
        return TakeOutput();
    }
}
