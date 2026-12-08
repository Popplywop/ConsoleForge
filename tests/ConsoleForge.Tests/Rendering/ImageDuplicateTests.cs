using System.Text.RegularExpressions;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Rendering;

/// <summary>
/// One image shown more than once in the same frame is uploaded once.
/// </summary>
/// <remarks>
/// Kitty treats an upload under an id it already holds as a replacement: the old image and
/// every placement of it are deleted. So when the frame tracking encoded each copy of a new
/// image in full, the second upload wiped the first copy's placement — only the last copy
/// showed — and the bytes went out once per copy. Found against libghostty-vt.
/// </remarks>
public class ImageDuplicateTests
{
    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x42,
    ];

    // Large enough that its base64 spans several MaxChunkBase64Chars chunks. The content is
    // never decoded; only the emitted control sequences matter.
    private static readonly byte[] BigPng = [.. Png, .. new byte[3 * KittyProtocol.MaxChunkBase64Chars]];

    private static readonly TerminalCapabilities Kitty =
        new() { SupportsKittyGraphics = true, InsideTmux = false };

    private static readonly TerminalCapabilities KittyInTmux =
        new() { SupportsKittyGraphics = true, InsideTmux = true };

    private const int Width = 40, Height = 10;

    private static Container Twice(byte[] png, TerminalCapabilities caps) =>
        new(Axis.Horizontal,
        [
            new ImageWidget(png, caps) { Width = SizeConstraint.Fixed(8), Height = SizeConstraint.Fixed(Height) },
            new TextBlock("") { Width = SizeConstraint.Fixed(4) },
            new ImageWidget(png, caps) { Width = SizeConstraint.Fixed(8), Height = SizeConstraint.Fixed(Height) },
        ]);

    private static int Count(string haystack, string needle)
    {
        int n = 0, i = 0;
        while ((i = haystack.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
        return n;
    }

    // "_G" rather than "\x1b_G": inside tmux passthrough the ESC before it is doubled.
    private static int Uploads(string s) => Count(s, "_Ga=t,");
    private static int ContinuationChunks(string s) => Count(s, "_Gm=");

    private static string[] PlacementIds(string s) =>
        [.. Regex.Matches(s, @"_Ga=p,i=\d+,p=(\d+),").Select(m => m.Groups[1].Value)];

    private static string Frame(RenderContext ctx, IWidget root)
    {
        ctx.Reset(new Region(0, 0, Width, Height), Theme.Dark, ColorProfile.TrueColor,
                  LayoutEngine.Resolve(root, Width, Height));
        root.Render(ctx);
        return ctx.ToAnsiFrame();
    }

    private static RenderContext NewContext(IWidget root) =>
        new(new Region(0, 0, Width, Height), Theme.Dark, ColorProfile.TrueColor, LayoutEngine.Resolve(root, Width, Height));

    private static void AssertOneUploadTwoPlacements(string frame)
    {
        Assert.Equal(1, Uploads(frame));
        var ids = PlacementIds(frame);
        Assert.Equal(2, ids.Length);
        Assert.NotEqual(ids[0], ids[1]);
    }

    [Fact]
    public void NewImageTwice_IsUploadedOnce_AndPlacedTwice()
    {
        var root = Twice(Png, Kitty);
        AssertOneUploadTwoPlacements(Frame(NewContext(root), root));
    }

    [Fact]
    public void NewImageTwice_InsideTmux_IsUploadedOnce_AndPlacedTwice()
    {
        var root = Twice(Png, KittyInTmux);
        AssertOneUploadTwoPlacements(Frame(NewContext(root), root));
    }

    [Fact]
    public void ChunkedImageTwice_SendsItsChunksOnce()
    {
        var root  = Twice(BigPng, Kitty);
        var frame = Frame(NewContext(root), root);

        var single = new ImageWidget(BigPng, Kitty) { Width = SizeConstraint.Fixed(8), Height = SizeConstraint.Fixed(Height) };
        int chunksForOne = ContinuationChunks(Frame(NewContext(single), single));
        Assert.True(chunksForOne >= 2, $"fixture should span several chunks, got {chunksForOne + 1}");

        AssertOneUploadTwoPlacements(frame);
        Assert.Equal(chunksForOne, ContinuationChunks(frame));
    }

    [Fact]
    public void ForgottenImageTwice_IsUploadedOnce_AndBothCopiesPlacedAgain()
    {
        // Neither copy moved, but the re-upload replaced the image and with it every
        // placement, so both need placing — a stationary copy left to Refresh shows nothing.
        var root = Twice(Png, Kitty);
        var ctx  = NewContext(root);
        Frame(ctx, root);
        Assert.Equal(0, Uploads(Frame(ctx, root)));

        ctx.ForgetRawPayload(KittyProtocol.CreatePayload(Png, Kitty).ContentHash);
        AssertOneUploadTwoPlacements(Frame(ctx, root));
    }

    [Fact]
    public void PreloadedImageTwice_IsPlacedTwice_WithoutUpload()
    {
        var blank = new TextBlock("");
        var ctx   = NewContext(blank);
        Frame(ctx, blank);
        Assert.NotNull(ctx.Preload(KittyProtocol.CreatePayload(Png, Kitty)));

        var frame = Frame(ctx, Twice(Png, Kitty));
        Assert.Equal(0, Uploads(frame));
        Assert.Equal(2, PlacementIds(frame).Distinct().Count());
    }

    [Fact]
    public void HeldImageTwice_SendsNothingNextFrame()
    {
        var root = Twice(Png, Kitty);
        var ctx  = NewContext(root);
        Frame(ctx, root);

        var frame = Frame(ctx, root);
        Assert.Equal(0, Uploads(frame));
        Assert.Empty(PlacementIds(frame));
    }
}
