using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Comparison;

/// <summary>
/// ConsoleForge through public API only: <see cref="ViewDescriptor.From"/>, which runs
/// <see cref="LayoutEngine.Resolve"/>, renders into a <see cref="RenderContext"/> and calls
/// <see cref="RenderContext.ToAnsiFrame"/> for the diffed frame.
/// </summary>
/// <remarks>
/// This is not the path a running <c>App</c> takes: that goes through the internal
/// <c>Renderer</c>, which also reuses layout buffers and the widget render cache. The
/// public path allocates a fresh layout per frame, so it is expected to cost the same or a
/// little more than a live app; it is the honest number for someone calling the library
/// themselves. Cold uses a fresh <see cref="RenderContext"/> (an empty previous frame, so
/// every cell is emitted); changed keeps one context so only the flipped row is emitted.
/// </remarks>
internal sealed class ConsoleForgeAdapter : IFrameSource
{
    readonly IWidget[] _frames = new IWidget[2];
    // ViewDescriptor.From only accepts a context it can Reset, and does not hand back the one it
    // creates, so build one here; the first Draw resets it to the real layout.
    readonly RenderContext _ctx = new(new Region(0, 0, Workloads.Width, Workloads.Height), Theme.Default, ColorProfile.TrueColor,
        LayoutEngine.Resolve(new TextBlock(""), Workloads.Width, Workloads.Height));
    int _flip;

    public ConsoleForgeAdapter(Workload workload)
    {
        for (int f = 0; f < 2; f++)
            _frames[f] = workload == Workload.Table ? Table(f) : Text(f);
        // Draw the unchanged frame once so the persistent context holds a previous frame to diff against.
        Draw(_frames[0], _ctx);
    }

    static IWidget Table(int flip)
    {
        var rows = Enumerable.Range(0, Workloads.Rows).Select(i => (IReadOnlyList<string>)new[]
        {
            i == Workloads.Changed ? Workloads.ChangedName(flip) : Workloads.Name(i),
            Workloads.Size(i),
            Workloads.Modified(i),
        }).ToList();
        var (r, g, b) = Workloads.SizeColor;
        var columns = new[]
        {
            new TableColumn("Name", Workloads.NameColumnWidth),
            new TableColumn("Size", Workloads.SizeColumnWidth, Style.Default.Foreground(Color.FromRgb(r, g, b))),
            new TableColumn("Modified", 0),
        };
        return new BorderBox("", new Widgets.Table { Columns = columns, Rows = rows, HeaderStyle = Style.Default.Bold(true) });
    }

    static IWidget Text(int flip)
    {
        var lines = Enumerable.Range(0, Workloads.Rows).Select(i =>
        {
            var (r, g, b) = Workloads.Foreground(i);
            return (IWidget)new TextBlock(i == Workloads.Changed ? Workloads.ChangedLine(flip) : Workloads.Line(i), Style.Default.Foreground(Color.FromRgb(r, g, b)))
            {
                Height = SizeConstraint.Fixed(1),
                Wrap = false,
            };
        }).ToArray();
        return new Container(Axis.Vertical, lines);
    }

    static string Draw(IWidget root, RenderContext? ctx) =>
        ViewDescriptor.From(root, ctx, Workloads.Width, Workloads.Height, Theme.Default, ColorProfile.TrueColor).Content;

    public string Cold() => Draw(_frames[0], null);

    public string Changed()
    {
        _flip ^= 1;
        return Draw(_frames[_flip], _ctx);
    }
}
