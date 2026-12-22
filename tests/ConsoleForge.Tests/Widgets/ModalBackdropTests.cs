using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary><see cref="Modal.Backdrop"/>: dimming what the layers below drew.</summary>
public class ModalBackdropTests
{
    private static readonly Style Red = Style.Default.Foreground(Color.FromRgb(255, 0, 0));

    private static IWidget Stack(Modal modal) => new ZStack([
        new Container(Axis.Vertical, [
            new TextBlock("behind one", style: Red),
            new TextBlock("behind two"),
            new TextBlock("behind three", style: Style.Default.Bold()),
            new TextBlock("", style: Style.Default),
        ]),
        modal,
    ]);

    private static Modal Dialog(ModalBackdrop backdrop = ModalBackdrop.None) =>
        new("Dlg", new TextBlock("inside"), dialogWidth: 12, dialogHeight: 5) { Backdrop = backdrop };

    private static bool IsFaint(string? cell) => cell is not null && cell.StartsWith("\x1b[") &&
        cell[2..cell.IndexOf('m')].Split(';').Contains("2");

    [Fact]
    public void Default_IsNone()
    {
        Assert.Equal(ModalBackdrop.None, new Modal().Backdrop);
        Assert.Equal(ModalBackdrop.None, new Modal("t").Backdrop);
    }

    [Fact]
    public void None_LeavesBackgroundCellsUntouched()
    {
        var g = CellGrid.Render(Stack(Dialog()), 40, 10);
        Assert.Equal(Red.RenderChar('b'), g.Cell(0, 0));
        Assert.False(IsFaint(g.Cell(0, 1)));
        Assert.False(IsFaint(g.Cell(0, 2)));
    }

    [Fact]
    public void None_IsIdenticalToAPlainModal_CellForCell()
    {
        var plain = CellGrid.Render(Stack(new Modal("Dlg", new TextBlock("inside"), 12, 5)), 40, 10);
        var none  = CellGrid.Render(Stack(Dialog(ModalBackdrop.None)), 40, 10);
        for (int r = 0; r < 10; r++)
            for (int c = 0; c < 40; c++)
                Assert.Equal(plain.Cell(c, r), none.Cell(c, r));
    }

    [Fact]
    public void Dim_MakesCellsBehindTheModalFaint_KeepingTheirGlyphAndColour()
    {
        var g = CellGrid.Render(Stack(Dialog(ModalBackdrop.Dim)), 40, 10);
        Assert.Equal("behind one", g.Row(0)[..10]);
        for (int c = 0; c < 10; c++)
        {
            Assert.True(IsFaint(g.Cell(c, 0)), $"col {c}");
            Assert.Contains("38;2;255;0;0", g.Cell(c, 0)!);
        }
        // Unstyled text is dimmed too; bold stays bold.
        Assert.True(IsFaint(g.Cell(0, 1)));
        Assert.True(IsFaint(g.Cell(0, 2)));
        Assert.Contains("1", g.Cell(0, 2)![2..g.Cell(0, 2)!.IndexOf('m')].Split(';'));
    }

    [Fact]
    public void Dim_LeavesTheDialogCellsAlone()
    {
        var plain = CellGrid.Render(Stack(Dialog()), 40, 10);
        var dim   = CellGrid.Render(Stack(Dialog(ModalBackdrop.Dim)), 40, 10);
        // 12x5 dialog centred in 40x10: cols 14..25, rows 2..6 (the extra row goes below).
        for (int r = 2; r < 7; r++)
            for (int c = 14; c < 26; c++)
            {
                Assert.Equal(plain.Cell(c, r), dim.Cell(c, r));
                Assert.False(IsFaint(dim.Cell(c, r)), $"({c},{r})");
            }
        Assert.Equal("inside", dim.Row(3)[15..21]);
    }

    [Fact]
    public void Dim_DoesNotInventContentInEmptyCells()
    {
        var g = CellGrid.Render(Stack(Dialog(ModalBackdrop.Dim)), 40, 10);
        Assert.Null(g.Cell(30, 0));
        Assert.Null(g.Cell(0, 9));
    }

    [Fact]
    public void Dim_ErasedByShowBackdrop()
    {
        var modal = Dialog(ModalBackdrop.Dim) with { ShowBackdrop = true };
        var g = CellGrid.Render(Stack(modal), 40, 10);
        Assert.DoesNotContain("behind", g.Row(0));
    }

    [Fact]
    public void Dim_HandlesWideGlyphsAndLinks()
    {
        var linked = Style.Default.Link("https://example.com");
        var bg = new Container(Axis.Vertical, [
            new TextBlock("日本語 wide"),
            new TextBlock("link", style: linked),
        ]);
        var g = CellGrid.Render(new ZStack([bg, Dialog(ModalBackdrop.Dim)]), 40, 10);
        Assert.StartsWith("日本語 wide", g.Row(0));
        Assert.True(IsFaint(g.Cell(0, 0)));
        Assert.Equal("", g.Glyph(1, 0)); // the spacer is left as the sentinel
        Assert.Contains("\x1b]8;;https://example.com", g.Cell(0, 1));
        Assert.True(g.Cell(0, 1)!.Contains("\x1b[2"), g.Cell(0, 1)!.Replace("\x1b", "ESC"));
    }

    [Fact]
    public void Dim_IsClippedToTheModalRegion()
    {
        // A modal given only the right half of the screen dims only that half.
        var bg = new TextBlock("0123456789abcdefghij");
        var modal = new Modal("D", new TextBlock("x"), 4, 3) { Backdrop = ModalBackdrop.Dim };
        var row = new Container(Axis.Horizontal, [new TextBlock("") { Width = SizeConstraint.Fixed(10) }, new ZStack([bg, modal])]);
        var g = CellGrid.Render(row, 20, 6);
        // Left half of the row is the empty TextBlock's column: nothing of bg is drawn there,
        // and the stack's own half is fully dimmed where bg drew.
        Assert.True(IsFaint(g.Cell(10, 0)));
        Assert.Null(g.Cell(2, 0));
    }

    [Fact]
    public void Dim_OnACustomContext_DoesNothingAndDoesNotThrow()
    {
        var rec = new WriteRecorder(40, 10);
        Dialog(ModalBackdrop.Dim).Render(rec);
        Assert.NotEmpty(rec.Writes);
    }

    [Fact]
    public void Dim_Frame_MatchesAFullRedrawAfterTheModalCloses()
    {
        // The widget cache must not serve cells that were dimmed last frame.
        var rows = new Container(Axis.Vertical, [new TextBlock("alpha"), new TextBlock("beta")]);
        var renderer = new Renderer();
        var open = new ZStack([rows, Dialog(ModalBackdrop.Dim)]);
        var closed = new ZStack([rows, new TextBlock("")]);
        renderer.Render(open, 40, 10, Theme.Default, ColorProfile.TrueColor);
        var again = renderer.Render(closed, 40, 10, Theme.Default, ColorProfile.TrueColor).Content;
        // The cells that were dimmed come back in the diff, undimmed.
        Assert.Contains("alpha", again);
        Assert.DoesNotMatch(@"\x1b\[2(;[0-9;]*)?m", again);
    }
}
