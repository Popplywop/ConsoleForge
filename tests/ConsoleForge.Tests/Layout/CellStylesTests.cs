using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Tests.Styling;
using ConsoleForge.Widgets;
using static ConsoleForge.Tests.Performance.Allocations;

namespace ConsoleForge.Tests.Layout;

/// <summary>
/// The numbers a cell buffer holds: equal exactly when two cells send the same thing, and still so after the tables behind
/// them were trimmed. What a cell sends must be what <see cref="Style.RenderChar"/> gives.
/// </summary>
// Draws tens of thousands of colours, which empties the style caches every thread shares; see StyleCacheCollection.
[Collection(StyleCacheCollection.Name)]
public class CellStylesTests
{
    private static readonly IColor Red = Color.FromRgb(255, 0, 0), Blue = Color.FromRgb(0, 0, 255);

    private static RenderContext Context(int width, ColorProfile profile = ColorProfile.TrueColor, int height = 1) =>
        new(new Region(0, 0, width, height), Theme.Default, profile, LayoutEngine.Resolve(new TextBlock(""), width, height));

    private static void Reset(RenderContext ctx) => ctx.Reset(ctx.Region, ctx.Theme, ctx.ColorProfile, ctx.Layout, ctx.HasDarkBackground);

    private static CellStyles Table(ColorProfile profile = ColorProfile.TrueColor, bool? dark = null)
    {
        var styles = new CellStyles();
        styles.Use(profile, dark);
        return styles;
    }

    /// <summary>One of 2^24 distinct colours.</summary>
    private static Style Shade(int i) => Style.Default.Foreground(Color.FromRgb((byte)i, (byte)(i >> 8), (byte)(i >> 16)));

    // ── What a cell sends ─────────────────────────────────────────────────────

    private static IEnumerable<Style> Styles()
    {
        yield return Style.Default;
        yield return Style.Default.Bold();
        yield return Style.Default.Foreground(Color.FromRgb(1, 2, 3));
        yield return Style.Default.Foreground(Color.FromRgb(1, 2, 3)).Background(Color.FromRgb(9, 8, 7)).Italic().Underline();
        yield return Style.Default.Foreground(Red).Link("https://example.com/");
    }

    [Fact]
    public void Write_EveryPrintableAscii_MatchesRenderChar()
    {
        string text = string.Concat(Enumerable.Range(0x20, 0x5F).Select(i => (char)i));
        foreach (var profile in Enum.GetValues<ColorProfile>())
        foreach (var style in Styles())
        {
            var ctx = Context(text.Length, profile);
            ctx.Write(0, 0, text, style);
            // A second pass finds the style in the table the first filled.
            ctx.Write(0, 0, text, style);
            for (int i = 0; i < text.Length; i++)
                Assert.Equal(style.RenderChar(text[i], profile), ctx.CellAt(i, 0));
        }
    }

    [Fact]
    public void Write_TabIsABlank_ControlsDrawNothing()
    {
        var style = Style.Default.Bold();
        var ctx = Context(4);
        ctx.Write(0, 0, "a\tb\u0001", style);
        Assert.Equal(style.RenderChar('a'), ctx.CellAt(0, 0));
        Assert.Equal(style.RenderChar(' '), ctx.CellAt(1, 0));
        Assert.Equal(style.RenderChar('b'), ctx.CellAt(2, 0));
        Assert.Null(ctx.CellAt(3, 0));
    }

    [Fact]
    public void Write_TwoStylesAlternating_KeepTheirOwnCells()
    {
        var red  = Style.Default.Foreground(Red);
        var blue = Style.Default.Foreground(Blue);
        var ctx = Context(12);
        for (int round = 0; round < 3; round++)
        {
            ctx.Write(0, 0, "abcdef", red);
            ctx.Write(6, 0, "abcdef", blue);
            ctx.Write(0, 0, "ghijkl", blue);
            ctx.Write(6, 0, "ghijkl", red);
        }
        for (int i = 0; i < 6; i++)
        {
            Assert.Equal(blue.RenderChar("ghijkl"[i]), ctx.CellAt(i, 0));
            Assert.Equal(red.RenderChar("ghijkl"[i]), ctx.CellAt(6 + i, 0));
        }
    }

    [Fact]
    public void Write_WarmBlankRun_AllocatesNothing()
    {
        var style = Style.Default.Background(Color.FromRgb(10, 20, 30));
        var ctx = Context(80);
        string blanks = new(' ', 80);
        long perCall = AllocatedPerCall(() => ctx.Write(0, 0, blanks, style));
        Assert.True(perCall <= 8, $"{perCall} bytes per Write");
    }

    [Theory]
    [InlineData("xé", 0, "x", "é")]           // a mark just past the right edge joins the last column's letter
    [InlineData("xéy", 0, "x", "é")]
    [InlineData("xy中", 0, "x", "y")]                 // what follows joins nothing: the letter stays as it is
    [InlineData("x1️⃣", 0, "x", "1")]           // two columns wide with its marks, and only one is left
    [InlineData("zxé", -1, "x", "é")]         // the same with a cut on the left
    [InlineData("éxy", -1, "x", "y")]               // the mark goes with the letter it is on
    [InlineData("1️⃣x", -1, " ", "x")]          // half a wide glyph shows as a blank
    [InlineData("́xy", 0, "x", "y")]                 // a mark on nothing draws nothing
    [InlineData("a\u0001é", 0, "a", "é")]
    [InlineData("中xy", -2, "x", "y")]
    public void Write_AMarkAfterAscii_JoinsItAlsoAtAClipEdge(string text, int col, string first, string second)
    {
        var ctx = Context(2);
        ctx.Write(col, 0, text, Style.Default);
        Assert.Equal((first, second), (ctx.CellAt(0, 0), ctx.CellAt(1, 0)));

        // The same through a clip inside a wider buffer, which must not leak into the next column.
        ctx = Context(6);
        ctx.CreateSub(new Region(2, 0, 2, 1)).Write(2 + col, 0, text, Style.Default);
        Assert.Equal((null, first, second, null), (ctx.CellAt(1, 0), ctx.CellAt(2, 0), ctx.CellAt(3, 0), ctx.CellAt(4, 0)));
    }

    // ── Equal look, equal number ──────────────────────────────────────────────

    [Fact]
    public void StylesThatSendTheSame_HaveTheSameId_HoweverTheyWereMade()
    {
        var styles = Table();
        ulong id = styles.High(Style.Default.Bold().Foreground(Color.FromRgb(1, 2, 3)));
        Assert.NotEqual(0ul, id);
        Assert.Equal(id, styles.High(Style.Default.Foreground(Color.FromRgb(1, 2, 3)).Bold()));
        Assert.Equal(id, styles.High(Style.Default.Foreground(Color.FromRgb(1, 2, 3)).Bold().Italic(false).Padding(3)));
        Assert.Equal(id, styles.High(Style.Default.Foreground(Color.Adaptive(Color.Red, Color.FromRgb(1, 2, 3))).Bold()));
        Assert.NotEqual(id, styles.High(Style.Default.Bold().Foreground(Color.FromRgb(1, 2, 4))));

        // Set, but nothing to send: the same cell as no style.
        Assert.Equal(0ul, styles.High(Style.Default));
        Assert.Equal(0ul, styles.High(Style.Default.Bold(false).Padding(1)));
        Assert.Equal(0ul, Table(ColorProfile.NoColor).High(Style.Default.Foreground(Red)));
        // Two shades a 16-colour terminal cannot tell apart.
        var ansi = Table(ColorProfile.Ansi);
        Assert.Equal(ansi.High(Style.Default.Foreground(Red)), ansi.High(Style.Default.Foreground(Color.FromRgb(254, 0, 0))));
    }

    [Fact]
    public void MoreStylesThanTheRecentOnes_KeepTheirIds()
    {
        var styles = Table();
        var ids = Enumerable.Range(1, 50).Select(i => styles.High(Shade(i))).ToArray();
        Assert.Equal(50, ids.Distinct().Count());
        for (int round = 0; round < 2; round++)
            for (int i = 0; i < 50; i++) Assert.Equal(ids[i], styles.High(Shade(i + 1)));
    }

    [Fact]
    public void Links_SplitTheId_ButShareTheOpening()
    {
        var styles = Table();
        var bold = Style.Default.Bold();
        ulong a = styles.High(bold.Link("https://a.example/")), b = styles.High(bold.Link("https://b.example/")), none = styles.High(bold);
        Assert.Equal(3, new[] { a, b, none }.Distinct().Count());
        Assert.Equal(styles.LookOf(none).OpenId, styles.LookOf(a).OpenId);
        Assert.Equal(styles.LookOf(none).OpenId, styles.LookOf(b).OpenId);
        // A link alone opens no style.
        Assert.Equal(0u, styles.LookOf(styles.High(Style.Default.Link("https://a.example/"))).OpenId);
    }

    [Fact]
    public void Clusters_AreNumberedByTheirText_AndNoCellIsASentinel()
    {
        var styles = Table();
        ulong family = styles.Cluster("👨‍👩‍👧"), accent = styles.Cluster("é");
        Assert.Equal(accent, styles.Cluster("xé".AsSpan(1)));
        Assert.NotEqual(family, accent);
        Assert.Equal("é", styles.ClusterOf(accent));
        Assert.Equal("👨‍👩‍👧", styles.ClusterOf(family));
        Assert.Equal('界', styles.Cluster("界"));
        Assert.Null(styles.ClusterOf('界'));

        ulong[] cells = [family, accent, 'x', styles.High(Style.Default.Bold()) | family, styles.High(Style.Default.Bold()) | ' '];
        Assert.DoesNotContain(cells, c => c is CellStyles.Empty or CellStyles.Wide or CellStyles.Raw);
        Assert.Equal(cells.Length, cells.Distinct().Count());
    }

    [Fact]
    public void Faint_KeepsTheGlyphTheLinkAndTheRest()
    {
        var styles = Table();
        var link = Style.Default.Link("https://a.example/");
        CellStyles.Look Dimmed(Style s) => styles.LookOf(styles.Faint(styles.High(s) | 'x'));

        Assert.Equal("\x1b[2;31m", Dimmed(Style.Default.Foreground(Color.Red)).Open);
        Assert.Equal(("\x1b[2m", "https://a.example/"), (Dimmed(link).Open, Dimmed(link).Link));
        Assert.Equal("\x1b[2;1m", Dimmed(link.Bold()).Open);
        // Plain text made faint is what a faint style draws.
        Assert.Equal(styles.High(Style.Default.Faint()) | 'x', styles.Faint('x'));
        Assert.Equal(styles.Faint(styles.High(Style.Default.Bold()) | 'x'), styles.Faint(styles.High(Style.Default.Bold()) | 'x'));

        ulong cluster = styles.High(Style.Default.Bold()) | styles.Cluster("é");
        Assert.Equal("é", styles.ClusterOf(styles.Faint(cluster)));

        Assert.Equal(' ', styles.Faint(' ')); // nothing to see on a blank
        Assert.NotEqual(styles.High(link) | ' ', styles.Faint(styles.High(link) | ' '));
    }

    [Fact]
    public void AChangeOfProfileOrBackground_ResolvesStylesAfresh_AndLeavesDrawnCells()
    {
        var style = Style.Default.Foreground(Color.Adaptive(light: Color.Red, dark: Color.Blue));
        var styles = Table(dark: true);
        ulong onDark = styles.High(style);
        Assert.Equal("\x1b[34m", styles.LookOf(onDark).Open);

        styles.Use(ColorProfile.TrueColor, false);
        Assert.Equal("\x1b[31m", styles.LookOf(styles.High(style)).Open);
        styles.Use(ColorProfile.NoColor, false);
        Assert.Equal(0ul, styles.High(style));

        Assert.Equal("\x1b[34m", styles.LookOf(onDark).Open);
        styles.Use(ColorProfile.TrueColor, null); // unknown draws as dark
        Assert.Equal(onDark, styles.High(style));
    }

    // ── Bounded, and right after trimming ─────────────────────────────────────

    [Fact]
    public void Trim_RenumbersTheScreen_WithoutChangingIt()
    {
        var link = Style.Default.Bold().Link("https://a.example/");
        var ctx = Context(80, height: 24);
        int shade = 0, trims = 0, held = 0;
        string?[]? before = null;

        void Draw(int movingRows)
        {
            Reset(ctx);
            if (ctx.Styles.Held < held) trims++;
            ctx.Write(0, 0, "plain, ", Style.Default);
            ctx.Write(7, 0, "red, ", Style.Default.Foreground(Red));
            ctx.Write(12, 0, "linked é 界 👨‍👩‍👧", link);
            ctx.Dim(new Region(10, 0, 8, 1), ctx.Region);
            for (int row = 1; row <= movingRows; row++)
                for (int col = 0; col < 80; col++) ctx.Write(col, row, "▀", Shade(++shade));
            held = ctx.Styles.Held;
        }
        string?[] Cells() => [.. Enumerable.Range(0, 80).Select(c => ctx.CellAt(c, 0))];

        for (int frame = 0; frame < 60; frame++)
        {
            Draw(movingRows: 20);
            before ??= Cells();
            Assert.Equal(before, Cells());
            // A frame draws 1,600 colours, each an entry as a style and one as a look. The limit is twice that and the 1,600
            // left on screen, and the frame under way goes past it.
            Assert.True(held <= 2 * (1_600 + 3_200) + 3_200 + 100, $"{held} entries after frame {frame}");
            string sent = ctx.ToAnsiFrame();
            // The row that stays is compared by number with the frame before, across a trim too.
            if (frame > 0) Assert.DoesNotContain("plain", sent);
        }
        Assert.True(trims >= 2, $"{trims} trims: the test did not reach what it is about");

        // An empty cell and a cell that went are still told apart from what the renumbered buffer holds.
        Draw(movingRows: 0);
        Assert.NotEqual("", ctx.ToAnsiFrame());
        Draw(movingRows: 0);
        Assert.Equal("", ctx.ToAnsiFrame());
    }

    [Fact]
    public void Tables_StayBounded_WhenThousandsOfColoursSendTheSame()
    {
        // Without colours every shade is the look of no style: the looks do not grow, but what was looked up does.
        var ctx = Context(100, ColorProfile.NoColor, height: 10);
        for (int i = 0; i < 100_000; i++)
        {
            if (i % 1000 == 0) Reset(ctx);
            ctx.Write(i % 100, i / 100 % 10, "x", Shade(i));
            if (i % 1000 == 999) ctx.ToAnsiFrame();
        }
        Assert.True(ctx.Styles.Held <= CellStyles.MinLimit + 3_000, $"{ctx.Styles.Held} entries");
        Assert.Equal("x", ctx.CellAt(5, 5) ?? "x");
    }

    [Fact]
    public void Tables_StayBounded_UnderEndlesslyChangingClusters()
    {
        var ctx = Context(100, height: 10);
        var chars = new char[2];
        for (int i = 0; i < 100_000; i++)
        {
            if (i % 1000 == 0) Reset(ctx);
            (chars[0], chars[1]) = ((char)('一' + i % 20_000), (char)('̀' + i / 20_000 % 100));
            ctx.Write(i % 50 * 2, i / 50 % 10, new string(chars), Style.Default);
            if (i % 1000 == 999) ctx.ToAnsiFrame();
        }
        Assert.True(ctx.Styles.Held <= CellStyles.MinLimit + 3_000, $"{ctx.Styles.Held} entries");
    }

    [Fact]
    public void AScreenOfMoreColoursThanTheLeastLimit_IsNotLookedUpAfreshEveryFrame()
    {
        // 40,000 cells, a colour each. Tables that were emptied at a fixed bound would never hold them all.
        const int Width = 400, Height = 100;
        var styles = Enumerable.Range(1, Width * Height).Select(Shade).ToArray();
        var ctx = Context(Width, height: Height);
        void Draw()
        {
            Reset(ctx);
            for (int i = 0; i < styles.Length; i++) ctx.Write(i % Width, i / Width, "▀", styles[i]);
        }
        for (int i = 0; i < 5; i++) { Draw(); ctx.ToAnsiFrame(); }

        int held = ctx.Styles.Held;
        int sent = 0;
        // Looking a colour up afresh allocates its table entries, so a frame that did would show here.
        Assert.Equal(0, AllocatedPerCall(() => { Draw(); sent += ctx.ToAnsiFrame().Length; }, warmup: 1, iterations: 2));
        Assert.Equal(0, sent);
        Assert.Equal(held, ctx.Styles.Held);
        Assert.True(held <= 2 * styles.Length + 10, $"{held} entries for {styles.Length} colours");
    }

    /// <summary>One frame of a picture that has never been seen before: a new colour in every cell.</summary>
    private static void DrawNoise(RenderContext ctx, ref int shade)
    {
        Reset(ctx);
        for (int row = 0; row < ctx.Region.Height; row++)
            for (int col = 0; col < ctx.Region.Width; col++) ctx.Write(col, row, "▀", Shade(++shade));
        ctx.ToAnsiFrame();
    }

    [Fact]
    public void Contexts_GiveBackWhatAPictureTook_OnceTheirScreensAreQuiet()
    {
        // Each session of a server has a context of its own. What a picture needed must not stay with every one of them.
        const int Width = 100, Height = 30;
        int shade = 0;
        var contexts = Enumerable.Range(0, 5).Select(_ => Context(Width, height: Height)).ToArray();
        string Quiet(RenderContext ctx, string word)
        {
            Reset(ctx);
            ctx.Write(0, 0, "quiet e\u0301 ", Style.Default.Foreground(Red));
            ctx.Write(9, 0, word, Style.Default.Bold());
            return ctx.ToAnsiFrame();
        }

        // The first time three quiet frames do: an app with nothing new to show may not draw more. Later it can take until
        // as many frames have passed since the last time.
        foreach (var (noisy, quiet) in ((int, int)[])[(10, 3), (1, CellStyles.ReviewFrames + 3), (5, CellStyles.ReviewFrames + 3), (40, 3)])
        {
            foreach (var ctx in contexts)
            {
                for (int i = 0; i < noisy; i++) DrawNoise(ctx, ref shade);
                Assert.True(ctx.Styles.Capacity > 2 * Width * Height, $"{ctx.Styles.Capacity}: the picture is not what this is about");
            }
            for (int frame = 0; frame < quiet; frame++)
                foreach (var ctx in contexts) Quiet(ctx, frame % 2 == 0 ? "tick" : "tock");
            foreach (var ctx in contexts)
            {
                Assert.True(ctx.Styles.Held <= 10, $"{ctx.Styles.Held} entries after {noisy} noisy frames");
                Assert.True(ctx.Styles.Capacity <= CellStyles.SpareCapacity, $"room for {ctx.Styles.Capacity} entries after {noisy} noisy frames");
                Assert.Equal("", Quiet(ctx, "tick")); // both counts of quiet frames are odd
            }
        }
    }

    [Fact]
    public void APictureThatStopsAndStarts_IsNotGivenNewTablesEachTime()
    {
        const int Width = 100, Height = 30;
        var ctx = Context(Width, height: Height);
        int shade = 0, given = 0;
        for (int i = 0; i < 200; i++)
        {
            int room = ctx.Styles.Capacity;
            if (i % 5 == 0) DrawNoise(ctx, ref shade);
            else
            {
                Reset(ctx);
                ctx.Write(0, 0, "quiet", Style.Default.Bold());
                ctx.ToAnsiFrame();
            }
            if (ctx.Styles.Capacity < room) given++;
        }
        Assert.InRange(given, 1, 200 / CellStyles.ReviewFrames + 1);
    }

    [Fact]
    public void AnAnimatedPicture_IsTrimmedNowAndThen_AndKeepsItsRoom()
    {
        const int Width = 100, Height = 30, Cells = Width * Height;
        var ctx = Context(Width, height: Height);
        int shade = 0, trims = 0;
        for (int i = 0; i < 20; i++) DrawNoise(ctx, ref shade);

        int room = ctx.Styles.Capacity, held = ctx.Styles.Held;
        for (int i = 0; i < 100; i++)
        {
            DrawNoise(ctx, ref shade);
            if (ctx.Styles.Held < held + 2 * Cells) trims++;
            held = ctx.Styles.Held;
            Assert.True(held <= 9 * Cells, $"{held} entries for {Cells} colours a frame");
            Assert.Equal(room, ctx.Styles.Capacity);
        }
        Assert.InRange(trims, 1, 50);
    }

    [Fact]
    public void AContextDrawnOnWithoutReset_StaysBounded_AndRight()
    {
        var ctx = Context(80, height: 24);
        ctx.Write(0, 23, "kept", Style.Default.Bold());
        ctx.ToAnsiFrame();
        ctx.Write(0, 23, "kept", Style.Default.Bold()); // in the other buffer, too
        ctx.ToAnsiFrame();
        for (int i = 1; i <= 200_000; i++)
        {
            ctx.Write(i % 80, i / 80 % 23, "x", Shade(i));
            if (i % 1840 != 0) continue;
            Assert.DoesNotContain("kept", ctx.ToAnsiFrame());
            Assert.True(ctx.Styles.Held <= 9 * 1_840, $"{ctx.Styles.Held} entries after {i} colours");
            Assert.Equal(Style.Default.Bold().RenderChar('k'), ctx.CellAt(0, 23));
        }
    }

    [Fact]
    public void Write_OfNoText_IsIgnoredOnARowOutOfView()
    {
        var ctx = Context(4);
        ctx.Write(0, 1, null!, Style.Default);
        ctx.CreateSub(new Region(0, 0, 4, 3)).Write(0, 2, null!, Style.Default);
        Assert.Throws<NullReferenceException>(() => ctx.Write(0, 0, null!, Style.Default)); // as ever
    }

    [Fact]
    public void Trim_WithNoPreviousFrame_ForgetsEverything()
    {
        var ctx = Context(10);
        for (int i = 1; i <= CellStyles.MinLimit; i++) ctx.Write(i % 10, 0, "x", Shade(i));
        // The size changes, so there is no frame to keep; the numbers of the old one must not be used again.
        ctx.Reset(new Region(0, 0, 5, 1), ctx.Theme, ctx.ColorProfile, ctx.Layout);
        Assert.Equal(1, ctx.Styles.Held);
        ctx.Write(0, 0, "ab", Shade(77));
        Assert.Equal(Shade(77).RenderChar('b'), ctx.CellAt(1, 0));
        Assert.Contains("\x1b[38;2;77;0;0mab\x1b[0m", ctx.ToAnsiFrame());
    }

    [Fact]
    public void AContextThatDrawsNothingStyled_MakesNoTables()
    {
        var layout = LayoutEngine.Resolve(new TextBlock(""), 1, 1);
        RenderContext New() => new(new Region(0, 0, 1, 1), Theme.Default, ColorProfile.TrueColor, layout);

        // Writing plain text to a new context costs nothing on top of the context itself.
        long made = AllocatedPerCall(() => New());
        Assert.Equal(made, AllocatedPerCall(() => New().Write(0, 0, "x", Style.Default)));
        Assert.True(made < 600, $"{made} bytes for a new context");
    }
}
