using System.Data;
using System.Drawing;
using System.Reflection;
using System.Text;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Drivers;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using TgAttr = Terminal.Gui.Drawing.Attribute;
using TgColor = Terminal.Gui.Drawing.Color;

namespace ConsoleForge.Comparison;

/// <summary>
/// Terminal.Gui v2 with one reflection hook. The pure-ANSI driver is built from an
/// <see cref="AnsiComponentFactory"/> given our own <see cref="IOutput"/>, so every byte the
/// driver would send ends up in <see cref="CaptureOutput.Bytes"/> instead of a terminal.
/// </summary>
/// <remarks>
/// INTERNAL TOUCHED: <c>Terminal.Gui.App.ApplicationImpl</c>'s internal constructor taking an
/// <see cref="IComponentFactory"/>. It is the only way to hand the application a factory:
/// the public <c>Application.Create()</c> + <c>Init(name)</c> path only accepts the three
/// built-in driver names and builds its own factory (checked in 2.6.0; registering a custom
/// <c>DriverRegistry</c> entry does not help, <c>Init</c> throws "Unknown driver name").
/// Everything after construction (views, layout, drawing, the driver's dirty-cell
/// output) is public API. The constructor throws if it is not found, so a Terminal.Gui
/// update that moves it fails the benchmark instead of measuring nothing.
///
/// A frame here is <c>LayoutAndDraw</c> (views draw into the driver's cell buffer) plus
/// <c>Driver.Refresh()</c> (dirty cells are turned into ANSI and written). Terminal.Gui
/// normally does this from its own main loop; calling it directly is what the loop does
/// per iteration, minus input polling and the idle sleep.
/// </remarks>
internal sealed class TerminalGuiAdapter : IFrameSource
{
    sealed class CaptureOutput : OutputBase, IOutput
    {
        Size _size = new(Workloads.Width, Workloads.Height);
        Cursor _cursor = new();
        public readonly MemoryStream Bytes = new(8192);

        public Size GetSize() => _size;
        public void SetSize(int w, int h) => _size = new(w, h);
        public void SetCursor(Cursor c) => _cursor = c;
        public Cursor GetCursor() => _cursor;
        public void Write(ReadOnlySpan<char> s) { }
        public void Suspend() { }
        public void Dispose() { }

        protected override bool SetCursorPositionImpl(int x, int y)
        {
            Bytes.Write(Encoding.ASCII.GetBytes($"\x1b[{y + 1};{x + 1}H"));
            return true;
        }

        // Capture frame bytes directly rather than through OutputBase's capture path, which
        // decodes every write into a StringBuilder.
        protected override void Write(ReadOnlySpan<byte> output) => Bytes.Write(output);
        protected override void Write(StringBuilder output) => Bytes.Write(Encoding.UTF8.GetBytes(output.ToString()));
    }

    readonly CaptureOutput _output = new();
    readonly IApplication _app;
    readonly bool _table;
    readonly Window _top = new() { Title = "", BorderStyle = LineStyle.None, Width = Dim.Fill(), Height = Dim.Fill() };
    readonly DataTable _data = new();
    readonly Label[] _labels = new Label[Workloads.Rows];
    int _flip;

    public TerminalGuiAdapter(Workload workload)
    {
        _table = workload == Workload.Table;

        var factory = new AnsiComponentFactory(new AnsiInput(), _output, null);
        var implType = typeof(Application).Assembly.GetType("Terminal.Gui.App.ApplicationImpl")
            ?? throw new InvalidOperationException("Terminal.Gui.App.ApplicationImpl not found; Terminal.Gui changed. Update TerminalGuiAdapter.");
        var ctor = implType.GetConstructor(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null, [typeof(IComponentFactory)], null)
            ?? throw new InvalidOperationException("ApplicationImpl(IComponentFactory) constructor not found; Terminal.Gui changed. Update TerminalGuiAdapter.");
        _app = (IApplication)ctor.Invoke([factory]);
        _app.Init("ansi");

        if (_table)
        {
            _data.Columns.Add("Name"); _data.Columns.Add("Size"); _data.Columns.Add("Modified");
            for (int i = 0; i < Workloads.Rows; i++)
                _data.Rows.Add(Workloads.Name(i), Workloads.Size(i), Workloads.Modified(i));
            var view = new TableView { X = 0, Y = 0, Width = Dim.Fill(), Height = Dim.Fill(), Table = new DataTableSource(_data) };
            view.Style.AlwaysShowHeaders = true;
            var name = view.Style.GetOrCreateColumnStyle(0);
            name.MinWidth = name.MaxWidth = Workloads.NameColumnWidth;
            var size = view.Style.GetOrCreateColumnStyle(1);
            size.MinWidth = size.MaxWidth = Workloads.SizeColumnWidth;
            var (r, g, b) = Workloads.SizeColor;
            size.ColorGetter = _ => new Scheme(new TgAttr(new TgColor(r, g, b), TgColor.Black));
            _top.Add(view);
        }
        else
        {
            for (int i = 0; i < Workloads.Rows; i++)
            {
                var (r, g, b) = Workloads.Foreground(i);
                _labels[i] = new Label { X = 0, Y = i, Width = Dim.Fill(), Text = Workloads.Line(i) };
                _labels[i].SetScheme(new Scheme(new TgAttr(new TgColor(r, g, b), TgColor.Black)));
                _top.Add(_labels[i]);
            }
        }

        _app.Begin(_top);
        _app.LayoutAndDraw(true);
        _app.Driver!.Refresh();
        _output.Bytes.SetLength(0);
    }

    string TakeOutput()
    {
        var s = Encoding.UTF8.GetString(_output.Bytes.GetBuffer(), 0, (int)_output.Bytes.Length);
        _output.Bytes.SetLength(0);
        return s;
    }

    /// <summary>Marks every cell dirty, redraws the whole view tree and emits the whole screen.</summary>
    public string Cold()
    {
        _app.Driver!.ClearContents();
        _top.SetNeedsDraw();
        _app.LayoutAndDraw(true);
        _app.Driver.Refresh();
        return TakeOutput();
    }

    public string Changed()
    {
        _flip ^= 1;
        if (_table)
        {
            _data.Rows[Workloads.Changed][0] = Workloads.ChangedName(_flip);
            foreach (var v in _top.SubViews) v.SetNeedsDraw();
        }
        else
        {
            _labels[Workloads.Changed].Text = Workloads.ChangedLine(_flip);
        }
        _app.LayoutAndDraw();
        _app.Driver!.Refresh();
        return TakeOutput();
    }
}
