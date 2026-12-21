using Spectre.Console;
using Spectre.Console.Rendering;

namespace ConsoleForge.Comparison;

/// <summary>
/// Spectre.Console through public API only: an <see cref="IAnsiConsole"/> writing to a
/// <see cref="StringWriter"/> with ANSI forced on. Spectre is a print-once renderer with no
/// frame diff, so "changed" re-renders and returns the whole widget; there is nothing
/// smaller to ask it for.
/// </summary>
internal sealed class SpectreAdapter : IFrameSource
{
    readonly StringWriter _sw = new();
    readonly IAnsiConsole _console;
    readonly IRenderable[] _frames = new IRenderable[2];
    int _flip;

    public SpectreAdapter(Workload workload)
    {
        _console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(_sw),
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.TrueColor,
            Interactive = InteractionSupport.No,
        });
        _console.Profile.Width = Workloads.Width;
        _console.Profile.Height = Workloads.Height;
        for (int f = 0; f < 2; f++)
            _frames[f] = workload == Workload.Table ? Table(f) : Text(f);
    }

    static IRenderable Table(int flip)
    {
        var t = new Table().Border(TableBorder.Square).Width(Workloads.Width);
        t.AddColumn(new TableColumn("[bold]Name[/]") { Width = Workloads.NameColumnWidth });
        t.AddColumn(new TableColumn("[bold]Size[/]") { Width = Workloads.SizeColumnWidth });
        t.AddColumn(new TableColumn("[bold]Modified[/]"));
        var (r, g, b) = Workloads.SizeColor;
        for (int i = 0; i < Workloads.Rows; i++)
            t.AddRow(
                new Markup(Markup.Escape(i == Workloads.Changed ? Workloads.ChangedName(flip) : Workloads.Name(i))),
                new Text(Workloads.Size(i), new Style(new Color(r, g, b))),
                new Markup(Workloads.Modified(i)));
        return t;
    }

    static IRenderable Text(int flip) => new Rows(Enumerable.Range(0, Workloads.Rows).Select(i =>
    {
        var (r, g, b) = Workloads.Foreground(i);
        return (IRenderable)new Text(i == Workloads.Changed ? Workloads.ChangedLine(flip) : Workloads.Line(i), new Style(new Color(r, g, b)));
    }));

    string Draw(IRenderable renderable)
    {
        _sw.GetStringBuilder().Clear();
        _console.Write(renderable);
        return _sw.ToString();
    }

    public string Cold() => Draw(_frames[0]);

    public string Changed()
    {
        _flip ^= 1;
        return Draw(_frames[_flip]);
    }
}
