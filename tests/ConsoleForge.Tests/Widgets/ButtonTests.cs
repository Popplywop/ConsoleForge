using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Testing;
using ConsoleForge.Tests.Rendering;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

public class ButtonTests
{
    private sealed record SubmitMsg : IMsg;

    private static string[] Screen(IWidget root, int width, int height)
    {
        var sim = new TerminalSim(width, height);
        sim.Apply(new Renderer().Render(root, width, height, Theme.Dark, ColorProfile.TrueColor).Content);
        return [.. sim.Lines.Select(l => l.TrimEnd())];
    }

    [Fact]
    public void Constructor_SetsLabelAndMessage()
    {
        var msg = new SubmitMsg();
        var button = new Button("Submit", msg);

        Assert.Equal(("Submit", msg), (button.Label, button.Message));
        Assert.Equal(SizeConstraint.Auto, button.Width);
        Assert.Equal(SizeConstraint.Fixed(1), button.Height);
    }

    [Theory]
    [InlineData(ConsoleKey.Enter)]
    [InlineData(ConsoleKey.Spacebar)]
    public async Task Update_Press_SendsTheMessage(ConsoleKey key)
    {
        var msg = new SubmitMsg();
        var button = new Button("Submit", msg);

        var (next, cmd) = button.Update(new KeyMsg(key, null));

        Assert.Same(button, next);
        Assert.NotNull(cmd);
        Assert.Same(msg, await cmd());
    }

    [Theory]
    [InlineData(ConsoleKey.A, false, false)]
    [InlineData(ConsoleKey.Enter, true, false)]
    [InlineData(ConsoleKey.Enter, false, true)]
    public void Update_AnyOtherKey_SendsNothing(ConsoleKey key, bool ctrl, bool alt)
    {
        var button = new Button("Submit", new SubmitMsg());
        var (next, cmd) = button.Update(new KeyMsg(key, null, Ctrl: ctrl, Alt: alt));

        Assert.Same(button, next);
        Assert.Null(cmd);
        Assert.False(Button.Presses(new KeyMsg(key, null, Ctrl: ctrl, Alt: alt)));
    }

    [Fact]
    public void Update_WithNoMessage_SendsNothing()
    {
        var (_, cmd) = new Button { Label = "x" }.Update(new KeyMsg(ConsoleKey.Enter, null));
        Assert.Null(cmd);
    }

    [Fact]
    public void Measure_IsTheBracketedLabel_OneRow()
    {
        Assert.Equal(new Size(10, 1), new Button("Submit", null).Measure(80, 24));
        Assert.Equal(new Size(4, 1), new Button("Submit", null).Measure(4, 24));
    }

    [Fact]
    public void Render_DrawsTheBracketedLabel()
    {
        Assert.Equal(["[ OK ]"], Screen(new Button("OK", null), 20, 1));
        Assert.Equal(["[ Su"], Screen(new Button("Submit", null), 4, 1));
    }

    [Fact]
    public void InARow_TakesItsOwnWidth_AndLeavesTheRest()
    {
        var ok = new Button("OK", null);
        var cancel = new Button("Cancel", null);
        var row = new Container(Axis.Horizontal, [ok, cancel]) { Gap = 1, Height = SizeConstraint.Fixed(1) };

        var layout = LayoutEngine.Resolve(row, 30, 1);

        Assert.Equal((0, 6), (layout.GetRegion(ok)!.Value.Col, layout.GetRegion(ok)!.Value.Width));
        Assert.Equal((7, 10), (layout.GetRegion(cancel)!.Value.Col, layout.GetRegion(cancel)!.Value.Width));
        Assert.Equal(["[ OK ] [ Cancel ]"], Screen(row, 30, 1));
    }

    [Fact]
    public void Focused_DrawsTheLabelInTheFocusedStyle_AndTheRestOfTheRowInTheBase()
    {
        var focused = new Renderer().Render(new Button("OK", null) { HasFocus = true, Width = SizeConstraint.Fixed(10) },
            10, 1, Theme.Dark, ColorProfile.TrueColor).Content;
        var plain = new Renderer().Render(new Button("OK", null) { Width = SizeConstraint.Fixed(10) },
            10, 1, Theme.Dark, ColorProfile.TrueColor).Content;

        Assert.NotEqual(plain, focused);
    }
}
