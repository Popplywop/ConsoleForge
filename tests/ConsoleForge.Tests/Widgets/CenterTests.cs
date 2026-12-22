using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>Unit tests for <see cref="Center"/>.</summary>
public class CenterTests
{
    [Theory]
    [InlineData(40, 10, 10, 4, 15, 3)]   // even leftovers: split evenly
    [InlineData(41, 11, 10, 4, 15, 3)]   // odd leftover: the extra cell goes right/below
    [InlineData(40, 10, 40, 10, 0, 0)]   // exactly the region
    public void BodyRegion_IsCentred(int w, int h, int cw, int ch, int col, int row)
    {
        var body = new TextBlock("x");
        var center = new Center(body, cw, ch);
        var layout = LayoutEngine.Resolve(center, w, h);
        Assert.Equal(new Region(col, row, cw, ch), layout.GetRegion(body));
    }

    [Fact]
    public void BodyRegion_OffsetOuterRegion_IsCentredInsideIt()
    {
        var center = new Center(new TextBlock("x"), 4, 2);
        Assert.Equal(new Region(12, 7, 4, 2), center.ComputeBodyRegion(new Region(10, 5, 8, 6)));
    }

    [Fact]
    public void BodyLargerThanTheRegion_IsClampedToIt()
    {
        var center = new Center(new TextBlock("x"), 100, 100);
        Assert.Equal(new Region(0, 0, 30, 8), center.ComputeBodyRegion(new Region(0, 0, 30, 8)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 5)]
    [InlineData(5, 1)]
    public void TinyOrEmptyRegions_DoNotThrow(int w, int h)
    {
        var center = new Center(new TextBlock("body"), 10, 3);
        var ex = Record.Exception(() => { LayoutEngine.Resolve(center, w, h); CellGrid.Render(center, w, h); });
        Assert.Null(ex);
    }

    [Fact]
    public void NegativeSizes_ClampToZero()
    {
        var center = new Center(new TextBlock("x"), -4, -1);
        Assert.Equal(new Region(10, 3, 0, 0), center.ComputeBodyRegion(new Region(0, 0, 20, 6)));
    }

    [Fact]
    public void NoSizes_UsesTheBodysOwnFixedSize()
    {
        var body = new TextBlock("x") { Width = SizeConstraint.Fixed(6), Height = SizeConstraint.Fixed(2) };
        var center = new Center(body);
        Assert.Equal(new Region(7, 2, 6, 2), center.ComputeBodyRegion(new Region(0, 0, 20, 6)));
    }

    [Fact]
    public void NoSizes_FlexBodyFillsTheRegion()
    {
        var center = new Center(new BorderBox("x"));
        Assert.Equal(new Region(0, 0, 20, 6), center.ComputeBodyRegion(new Region(0, 0, 20, 6)));
    }

    [Fact]
    public void OneSizeGiven_TheOtherComesFromTheBody()
    {
        var body = new TextBlock("x") { Height = SizeConstraint.Fixed(2) };
        var center = new Center(body, childWidth: 8);
        Assert.Equal(new Region(6, 2, 8, 2), center.ComputeBodyRegion(new Region(0, 0, 20, 6)));
    }

    [Fact]
    public void NullBody_RendersNothing()
    {
        var g = CellGrid.Render(new Center(), 10, 4);
        Assert.Null(g.Cell(0, 0));
    }

    [Fact]
    public void Render_DrawsTheBodyAtTheCentredRegion_AndClipsIt()
    {
        var center = new Center(new TextBlock("abcdefghijklmnop"), 6, 1);
        var g = CellGrid.Render(center, 20, 5);
        Assert.Equal(new string(' ', 7) + "abcdef" + new string(' ', 7), g.Row(2));
        Assert.Equal(new string(' ', 20), g.Row(0));
    }

    [Fact]
    public void Focus_TraversesIntoTheBody()
    {
        var input = new TextInput("hi");
        var focusable = FocusManager.CollectFocusable(new Center(input, 10, 1));
        Assert.Same(input, Assert.Single(focusable));
    }

    [Fact]
    public void IsASingleBodyWidget()
    {
        var body = new TextBlock("b");
        IWidget center = new Center(body, 1, 1);
        Assert.Same(body, Assert.IsAssignableFrom<ISingleBodyWidget>(center).Body);
    }

    [Fact]
    public void InsideAContainer_UsesItsAllocatedRegion()
    {
        var body = new TextBlock("x");
        var center = new Center(body, 4, 2) { Height = SizeConstraint.Fixed(6) };
        var root = new Container(Axis.Vertical, [new TextBlock("top") { Height = SizeConstraint.Fixed(2) }, center]);
        var layout = LayoutEngine.Resolve(root, 20, 8);
        Assert.Equal(new Region(8, 4, 4, 2), layout.GetRegion(body));
    }

    [Fact]
    public void Modal_StillCentresItsDialogTheSameWay()
    {
        // Modal and Center share Place; the dialog box is where it always was.
        var modal = new Modal("t", new TextBlock("x"), dialogWidth: 12, dialogHeight: 5);
        Assert.Equal(new Region(14 + 1, 2 + 1, 10, 3), modal.ComputeBodyRegion(new Region(0, 0, 40, 10)));
    }
}
