using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Testing;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Rendering;

/// <summary>
/// A Kitty image that leaves the screen keeps its data in the terminal, so coming back
/// costs a placement, not an upload; past a byte limit the oldest is freed with
/// <c>a=d,d=I</c>. Counted by the sequences each frame emits.
/// </summary>
public class ImageReuseTests
{
    // A PNG header declaring 1x1, so each image counts 4 bytes against the limit.
    private static byte[] Png(byte tag) =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, tag,
    ];

    private static readonly TerminalCapabilities Kitty =
        new() { SupportsKittyGraphics = true, InsideTmux = false };

    private static readonly TerminalCapabilities KittyInTmux =
        new() { SupportsKittyGraphics = true, InsideTmux = true };

    private const int Width = 40, Height = 10;

    private static IWidget Image(byte[] png, TerminalCapabilities caps) =>
        new ImageWidget(png, caps) { Width = SizeConstraint.Fixed(8), Height = SizeConstraint.Fixed(Height) };

    private static IWidget Row(params IWidget[] images) => new Container(Axis.Horizontal, images);

    private static readonly IWidget Blank = new TextBlock("");

    private static RenderContext Drawn(IWidget first, long limit = HeldPayloads.DefaultLimitBytes)
    {
        var ctx = new RenderContext(new Region(0, 0, Width, Height), Theme.Dark,
                                    ColorProfile.TrueColor, LayoutEngine.Resolve(first, Width, Height))
        {
            HeldLimitBytes = limit,
        };
        first.Render(ctx);
        ctx.ToAnsiFrame();
        return ctx;
    }

    private static string Frame(RenderContext ctx, IWidget root, int width = Width)
    {
        ctx.Reset(new Region(0, 0, width, Height), Theme.Dark, ColorProfile.TrueColor,
                  LayoutEngine.Resolve(root, width, Height));
        root.Render(ctx);
        return ctx.ToAnsiFrame();
    }

    private static int Count(string haystack, string needle)
    {
        int n = 0, i = 0;
        while ((i = haystack.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
        return n;
    }

    private static int Uploads(string s) => Count(s, "_Ga=t,");
    private static int Placements(string s) => Count(s, "_Ga=p,");
    private static int Frees(string s) => Count(s, "d=I");
    private static string FreeOf(byte[] png) => $"d=I,i={KittyProtocol.ImageIdFromBytes(png)},";

    [Fact]
    public void AnImageThatLeavesAndReturns_IsPlaced_NotUploaded()
    {
        var png = Png(1);
        var ctx = Drawn(Image(png, Kitty));

        string gone = Frame(ctx, Blank);
        string back = Frame(ctx, Image(png, Kitty));

        Assert.Equal(0, Frees(gone)); // its placement goes, its data stays
        Assert.Equal(0, Uploads(back));
        Assert.Equal(1, Placements(back));
    }

    [Fact]
    public void InsideTmux_AnImageThatLeavesAndReturns_IsUploadedAgain()
    {
        // No reply comes back through tmux, so an image the terminal evicted could not be
        // told from one it kept: nothing is kept, and nothing is freed.
        var png = Png(1);
        var ctx = Drawn(Image(png, KittyInTmux), limit: 0);

        string gone = Frame(ctx, Blank);
        string back = Frame(ctx, Image(png, KittyInTmux));

        Assert.Equal(0, Frees(gone));
        Assert.Equal(1, Uploads(back));
    }

    [Fact]
    public void PastTheLimit_TheImageThatLeftFirstIsFreed_AndUploadedAgainWhenItReturns()
    {
        byte[] a = Png(1), b = Png(2), c = Png(3);
        var ctx = Drawn(Image(a, Kitty), limit: 8); // room for two 1x1 images

        Frame(ctx, Image(b, Kitty));            // a leaves: 4 bytes held
        Frame(ctx, Image(c, Kitty));            // b leaves: 8 bytes, at the limit
        string over = Frame(ctx, Blank);        // c leaves: 12 bytes, a goes

        Assert.Equal(1, Frees(over));
        Assert.Contains(FreeOf(a), over);

        string backA = Frame(ctx, Image(a, Kitty));
        Assert.Equal(1, Uploads(backA));

        string backC = Frame(ctx, Image(c, Kitty));
        Assert.Equal(0, Uploads(backC));
    }

    [Fact]
    public void AnImageOnScreen_IsNeverFreed_HoweverLowTheLimit()
    {
        byte[] a = Png(1), b = Png(2);
        var ctx = Drawn(Row(Image(a, Kitty), Image(b, Kitty)), limit: 0);

        string still = Frame(ctx, Row(Image(a, Kitty), Image(b, Kitty)));
        string oneGone = Frame(ctx, Image(a, Kitty));

        Assert.Equal(0, Frees(still));
        Assert.Equal(1, Frees(oneGone));
        Assert.Contains(FreeOf(b), oneGone);
        Assert.DoesNotContain(FreeOf(a), oneGone);
    }

    [Fact]
    public void AnImageThatMoves_IsNotHeld_OrFreed()
    {
        var png = Png(1);
        var ctx = Drawn(Image(png, Kitty), limit: 0);

        string moved = Frame(ctx, Row(Blank, Image(png, Kitty)));

        Assert.Equal(0, Frees(moved));
        Assert.Equal(0, Uploads(moved));
        Assert.Equal(1, Placements(moved));
    }

    [Fact]
    public void Leaving_AgainAfterReturning_MakesItTheNewest()
    {
        byte[] a = Png(1), b = Png(2), c = Png(3);
        var ctx = Drawn(Image(a, Kitty), limit: 8);

        Frame(ctx, Image(b, Kitty));     // held: a
        Frame(ctx, Image(a, Kitty));     // a back on screen; held: b
        Frame(ctx, Image(c, Kitty));     // held: b, a
        string over = Frame(ctx, Blank); // held: b, a, c, over the limit by b

        Assert.Contains(FreeOf(b), over);
        Assert.DoesNotContain(FreeOf(a), over);
    }

    [Fact]
    public void A_resize_frees_what_is_held_before_it_uploads_anything()
    {
        var png = Png(1);
        var ctx = Drawn(Image(png, Kitty));
        Frame(ctx, Blank);

        string resized = Frame(ctx, Image(png, Kitty), width: Width + 2);

        Assert.Equal(1, Frees(resized));
        Assert.Equal(1, Uploads(resized));
        Assert.True(resized.IndexOf("d=I", StringComparison.Ordinal) < resized.IndexOf("_Ga=t,", StringComparison.Ordinal));
    }

    [Fact]
    public void Teardown_frees_what_is_held_and_forgets_it()
    {
        var png = Png(1);
        var ctx = Drawn(Image(png, Kitty));
        Frame(ctx, Blank);

        string? cleanup = ctx.BuildRawCleanup();
        Assert.NotNull(cleanup);
        Assert.Contains(FreeOf(png), cleanup);

        // Handed back and taken again (Cmd.Exec): the image is uploaded afresh.
        string back = Frame(ctx, Image(png, Kitty));
        Assert.Equal(1, Uploads(back));
    }

    [Fact]
    public void AnEvictedImage_IsUploadedAgain_WhenItReturns()
    {
        var png = Png(1);
        var ctx = Drawn(Image(png, Kitty));
        Frame(ctx, Blank);

        ctx.ForgetRawPayload(KittyProtocol.CreatePayload(png, Kitty).ContentHash);
        string back = Frame(ctx, Image(png, Kitty));

        Assert.Equal(1, Uploads(back));
    }

    [Fact]
    public void A_frame_with_nothing_changed_still_emits_nothing()
    {
        var png = Png(1);
        var ctx = Drawn(Image(png, Kitty));
        Frame(ctx, Blank);

        Assert.Equal("", Frame(ctx, Blank));
    }

    [Fact]
    public void A_renderer_that_starts_over_frees_what_its_old_context_held()
    {
        var png = Png(1);
        var renderer = new Renderer();
        renderer.Render(Image(png, Kitty), Width, Height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Render(Blank, Width, Height, Theme.Dark, ColorProfile.TrueColor);

        renderer.Invalidate();
        var next = renderer.Render(Image(png, Kitty), Width, Height, Theme.Dark, ColorProfile.TrueColor);

        Assert.Contains(FreeOf(png), next.Content);
        Assert.True(next.Content.IndexOf("d=I", StringComparison.Ordinal) < next.Content.IndexOf("_Ga=t,", StringComparison.Ordinal));
    }

    private sealed record Toggle(bool Shown) : IModel
    {
        public static readonly byte[] Poster = Png(9);
        public ICmd? Init() => null;
        public (IModel Model, ICmd? Cmd) Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.T } => (this with { Shown = !Shown }, null),
            KeyMsg { Key: ConsoleKey.Q } => (this, Cmd.Quit()),
            _ => (this, null),
        };
        public IWidget View() => Shown ? Image(Poster, Kitty) : new TextBlock("hidden");
    }

    [Fact]
    public async Task App_DoesNotUploadAgain_WhenTheImageReturns_AndFreesItOnExit()
    {
        var terminal = new VirtualTerminal(Width, Height);
        var run = App.Run(new Toggle(true), terminal, Theme.Dark, targetFps: 30);
        await terminal.WaitForFrames(1);

        var timeout = TimeSpan.FromSeconds(5);
        var ct = TestContext.Current.CancellationToken;
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.T, 't'));
        await terminal.WaitForWrite(w => w.Contains("d=i,")).WaitAsync(timeout, ct);
        // Counted from here: the first frames may upload twice, once more for the redraw
        // the initial size causes, and the key was queued behind that resize.
        int uploaded = terminal.WriteHistory.Sum(w => Uploads(w));
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.T, 't'));
        await terminal.WaitForWrite(w => Placements(w) > 0).WaitAsync(timeout, ct);
        terminal.EnqueueKey(new KeyMsg(ConsoleKey.Q, 'q'));
        await run;

        var writes = terminal.WriteHistory;
        Assert.Equal(uploaded, writes.Sum(w => Uploads(w)));
        Assert.Contains(writes, w => w.Contains(FreeOf(Toggle.Poster)));
    }
}
