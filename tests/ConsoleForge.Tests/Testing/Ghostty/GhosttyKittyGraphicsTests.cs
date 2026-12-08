using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// Kitty graphics as a real terminal keeps them. The renderer's own tests count the
/// commands it emits; these read ghostty's image storage after the commands ran, so they
/// catch a command that is well-formed but does something other than what the renderer
/// assumed: a place that stacks instead of replacing, a delete naming the wrong placement,
/// an image the terminal no longer holds.
/// </summary>
/// <remarks>
/// Images are raw RGBA (<c>f=32</c>, <c>o=z</c>): ghostty decodes PNG only through a
/// process-wide callback, which these tests do not install.
/// </remarks>
public sealed class GhosttyKittyGraphicsTests
{
    private const int Width = 40, Height = 12;
    private const int ImageCols = 6, ImageRows = 3;

    private static readonly TerminalCapabilities Kitty = new() { SupportsKittyGraphics = true, InsideTmux = false };

    // Distinct pixels, so distinct content hashes and image ids.
    private static readonly RgbaImageData Red = Solid(200, 0, 0), Green = Solid(0, 200, 0), Blue = Solid(0, 0, 200);

    private static RgbaImageData Solid(byte r, byte g, byte b)
    {
        var pixels = new byte[4 * 4 * 4];
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (r, g, b, 255);
        return new RgbaImageData(pixels, 4, 4);
    }

    private static uint IdOf(RgbaImageData image) => (uint)KittyProtocol.CreatePayload(image, Kitty).ContentHash;

    private static IWidget Picture(RgbaImageData image) =>
        new ImageWidget(image, Kitty) { Width = SizeConstraint.Fixed(ImageCols), Height = SizeConstraint.Fixed(ImageRows) };

    /// <summary>
    /// A shelf: <paramref name="images"/> side by side, <paramref name="row"/> rows down and
    /// <paramref name="col"/> columns in, so each image's cell is known without a layout pass.
    /// </summary>
    private static IWidget Shelf(int row, int col, params RgbaImageData[] images) => new Container(Axis.Vertical,
    [
        new TextBlock("") { Height = SizeConstraint.Fixed(row) },
        new Container(Axis.Horizontal,
        [
            new TextBlock("") { Width = SizeConstraint.Fixed(col) },
            .. images.Select(Picture),
            new TextBlock(""),
        ]) { Height = SizeConstraint.Fixed(ImageRows) },
        new TextBlock(""),
    ]);

    private static (uint ImageId, (int Row, int Column)? Position)[] Expected(int row, int col, params RgbaImageData[] images) =>
        images.Select((image, i) => (IdOf(image), ((int, int)?)(row, col + i * ImageCols))).ToArray();

    private static (uint ImageId, (int Row, int Column)? Position)[] Placed(GhosttyTerminal terminal) =>
        terminal.Screen.KittyPlacements()
            .Select(p => (p.ImageId, p.Position))
            .OrderBy(p => p.Position?.Column).ThenBy(p => p.Position?.Row)
            .ToArray();

    private sealed class Frames(GhosttyTerminal terminal)
    {
        private readonly Renderer _renderer = new();

        public void Draw(IWidget view)
        {
            _renderer.Render(view, Width, Height, Theme.Dark, ColorProfile.TrueColor);
            _renderer.Flush(terminal);
        }
    }

    // ── Through Renderer ──────────────────────────────────────────────────────

    [GhosttyFact]
    public void A_stationary_image_keeps_one_placement_across_frames()
    {
        using var terminal = new GhosttyTerminal(Width, Height);
        var frames = new Frames(terminal);

        for (int i = 0; i < 5; i++) frames.Draw(Shelf(1, 0, Red));

        var placement = Assert.Single(terminal.Screen.KittyPlacements());
        Assert.Equal(IdOf(Red), placement.ImageId);
        Assert.Equal((1, 0), placement.Position);
        Assert.Equal((ImageCols, ImageRows), (placement.Columns, placement.Rows));
        Assert.Empty(terminal.TakeReplies()); // q=1: nothing to report means nothing failed
    }

    [GhosttyFact]
    public void A_moved_image_leaves_no_placement_behind()
    {
        using var terminal = new GhosttyTerminal(Width, Height);
        var frames = new Frames(terminal);

        foreach (var (row, col) in new[] { (1, 0), (4, 0), (4, 9), (2, 3), (2, 3) })
        {
            frames.Draw(Shelf(row, col, Red));
            Assert.Equal(Expected(row, col, Red), Placed(terminal));
        }
        Assert.Empty(terminal.TakeReplies());
    }

    [GhosttyFact]
    public void A_scrolling_shelf_shows_each_image_once_per_frame()
    {
        using var terminal = new GhosttyTerminal(Width, Height);
        var frames = new Frames(terminal);

        // Every region changes every frame: the case region-keyed tracking could not pair.
        for (int col = 8; col >= 0; col--)
        {
            frames.Draw(Shelf(2, col, Red, Green, Blue));
            Assert.Equal(Expected(2, col, Red, Green, Blue), Placed(terminal));
        }
        Assert.Empty(terminal.TakeReplies());
    }

    [GhosttyFact]
    public void Removing_one_of_two_copies_keeps_the_other()
    {
        using var terminal = new GhosttyTerminal(Width, Height);
        var frames = new Frames(terminal);

        // Red is held before its second copy appears; a first appearance of both copies in
        // one frame is the case below.
        frames.Draw(Shelf(1, 0, Red));
        frames.Draw(Shelf(1, 0, Red, Red));
        Assert.Equal(Expected(1, 0, Red, Red), Placed(terminal));

        // The same image twice is one image id with two placements; the delete for the
        // copy that went away must name its placement, not the image.
        frames.Draw(Shelf(1, 0, Red, Green));
        Assert.Equal(Expected(1, 0, Red, Green), Placed(terminal));

        frames.Draw(Shelf(1, 0, Green));
        Assert.Equal(Expected(1, 0, Green), Placed(terminal));
    }

    // Re-transmitting an image id replaces the image and deletes its placements, so the
    // renderer must upload a new image once per frame however many copies it draws.
    // Before PR #15 each copy re-uploaded it and only the last copy survived.
    [GhosttyFact]
    public void A_new_image_shown_twice_in_one_frame_shows_both()
    {
        using var terminal = new GhosttyTerminal(Width, Height);
        var frames = new Frames(terminal);

        frames.Draw(Shelf(1, 0, Red, Red));

        Assert.Equal(Expected(1, 0, Red, Red), Placed(terminal));
        Assert.Empty(terminal.TakeReplies());
    }

    [GhosttyFact]
    public void A_view_without_images_leaves_no_placements()
    {
        using var terminal = new GhosttyTerminal(Width, Height);
        var frames = new Frames(terminal);

        frames.Draw(Shelf(1, 0, Red, Green));
        frames.Draw(new TextBlock("no pictures"));

        Assert.Empty(terminal.Screen.KittyPlacements());
    }

    // ── Eviction through App (WISHLIST 13) ────────────────────────────────────

    private enum Phase { Text, Preloaded, Shown }

    /// <summary>
    /// Keys arrive through the input pipe, behind any reply delivered before them: <c>p</c>
    /// preloads Red then Green, <c>s</c> shows Red, <c>r</c> redraws, <c>q</c> quits.
    /// </summary>
    private sealed record EvictionModel(Phase Phase, int Redraws, TaskCompletionSource Resized) : IModel
    {
        public ICmd? Init() => null;

        public (IModel Model, ICmd? Cmd) Update(IMsg msg)
        {
            if (msg is WindowResizeMsg) Resized.TrySetResult();
            return msg switch
            {
                KeyMsg { Character: 'p' } => (this with { Phase = Phase.Preloaded },
                    Cmd.Batch(Cmd.Preload(KittyProtocol.CreatePayload(Red, Kitty)),
                              Cmd.Preload(KittyProtocol.CreatePayload(Green, Kitty)))),
                KeyMsg { Character: 's' } => (this with { Phase = Phase.Shown }, null),
                KeyMsg { Character: 'r' } => (this with { Redraws = Redraws + 1 }, null),
                KeyMsg { Character: 'q' } => (this, Cmd.Quit()),
                _ => (this, null),
            };
        }

        public IWidget View() => Phase == Phase.Shown ? Shelf(1, 0, Red) : new TextBlock($"{Phase} {Redraws}");
    }

    /// <summary>
    /// Waits frame by frame until <paramref name="done"/> holds. The timeout only bounds a
    /// failure; a passing run never waits on it.
    /// </summary>
    private static async Task FramesUntil(GhosttyTerminal terminal, Func<bool> done, string what)
    {
        while (true)
        {
            int baseline = terminal.FramesFlushed;
            if (done()) return;
            try
            {
                await terminal.WaitForFrames(baseline + 1).WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch (TimeoutException)
            {
                Assert.Fail($"no frame brought {what}");
            }
        }
    }

    [GhosttyFact]
    public async Task An_image_the_terminal_evicted_is_uploaded_again()
    {
        using var terminal = new GhosttyTerminal(Width, Height);
        var resized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = App.Run(new EvictionModel(Phase.Text, 0, resized), terminal, Theme.Dark);

        // Past startup: the startup resize redraws from scratch and drops held images, so a
        // preload before it would not be held, and the eviction never asked about.
        await resized.Task.WaitAsync(TimeSpan.FromSeconds(10));
        terminal.SendInput("r");
        await FramesUntil(terminal, () => terminal.Screen.PlainText().Contains("Text 1"), "the startup redraw");

        // Room for one 4x4 RGBA image, so preloading the second evicts the first, which has
        // no placement: what a terminal reclaims first.
        terminal.Screen.SetKittyStorageLimit(100);
        terminal.SendInput("p");
        await FramesUntil(terminal,
            () => terminal.Screen.HasKittyImage(IdOf(Green)) && terminal.Screen.PlainText().Contains("Preloaded"),
            "the preloads");
        Assert.False(terminal.Screen.HasKittyImage(IdOf(Red)), "ghostty kept Red; the test no longer evicts it");

        // The renderer believes Red is held, so it only places it, and the terminal refuses.
        terminal.SendInput("s");
        await FramesUntil(terminal, () => terminal.Screen.PlainText().Trim().Length == 0, "the image frame");
        Assert.Empty(terminal.Screen.KittyPlacements());
        var replies = terminal.DeliverReplies();
        Assert.Contains($"i={IdOf(Red)}", replies);
        Assert.Contains("ENOENT", replies);

        // The reply reaches App ahead of the key, so the redraw uploads Red in full.
        terminal.SendInput("r");
        await FramesUntil(terminal, () => terminal.Screen.KittyPlacements().Count > 0, "the re-upload");
        Assert.Equal(Expected(1, 0, Red), Placed(terminal));
        Assert.True(terminal.Screen.HasKittyImage(IdOf(Red)));

        terminal.SendInput("q");
        await run.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
