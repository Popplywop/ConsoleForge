using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Widgets;
using static ConsoleForge.Tests.Performance.Allocations;

namespace ConsoleForge.Tests.Performance;

/// <summary>
/// Ceilings on what a frame is allowed to allocate and emit.
/// </summary>
/// <remarks>
/// <para>
/// Tier 1 of the performance policy in <c>AGENTS.md</c>. Every performance defect found in
/// 0.4.0 had an exact signature that a benchmark spent ten minutes approximating: the widget
/// cache serving one widget per frame, the diff re-emitting untouched cells, a measure pass
/// allocating lines that Render immediately rebuilt. These assert those signatures directly,
/// in milliseconds, in CI.
/// </para>
/// <para>
/// Budgets are ceilings with headroom, not the measured value — they exist to catch a
/// regression of the kind that has actually happened here (5x to 20x), not to fail on a
/// hundred bytes of drift. Tighten them only alongside a real improvement.
/// </para>
/// </remarks>
// Renders through the style caches every thread shares; another test filling them past their bound
// would empty them mid-measurement and bill the refill to this one. See StyleCacheCollection.
[Collection(Styling.StyleCacheCollection.Name)]
public class AllocationBudgetTests
{
    private static void AssertUnder(long budget, long actual, string what)
        => Assert.True(actual <= budget,
            $"{what}: {actual} bytes per frame, budget {budget}. " +
            "If this is a deliberate trade, raise the budget in the same commit and say why.");

    private static RenderContext Primed(IWidget root, int width = 80, int height = 24)
    {
        var layout = LayoutEngine.Resolve(root, width, height);
        var region = layout.GetRegion(root) ?? new Region(0, 0, width, height);
        var ctx    = new RenderContext(region, Theme.Dark, ColorProfile.TrueColor, layout);
        root.Render(ctx);
        ctx.ToAnsiFrame();
        return ctx;
    }

    private static IWidget TwentyTextBlocks() =>
        new Container(Axis.Vertical, [.. Enumerable.Range(0, 20)
            .Select(i => (IWidget)new TextBlock($"Item {i:D2}"))]);

    private static IWidget TwelveBorderedRows() =>
        new Container(Axis.Vertical, [.. Enumerable.Range(0, 12)
            .Select(i => (IWidget)new BorderBox($"Row {i:D2}", new TextBlock($"stable {i}")))]);

    // ── Steady-state frames ───────────────────────────────────────────────────

    [Fact]
    public void SteadyStateFrame_OfTextBlocks_StaysWithinBudget()
    {
        // Every TextBlock here is Auto on both axes, so this is the measure pass at its
        // worst. Measuring by building the wrapped lines cost 6,400 bytes a frame on this
        // exact tree; TextUtils.MeasureWrapped exists because of it.
        var root = TwentyTextBlocks();
        var ctx  = Primed(root);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            root.Render(ctx);
            ctx.ToAnsiFrame();
        });

        AssertUnder(16_000, perFrame, "20 Auto TextBlocks, nothing changed");
    }

    [Fact]
    public void TabsFrame_WithKeyedBody_StaysWithinBudget()
    {
        // Tabs sizes its body through ComputeBodyRegion, shared with layout; that must not
        // cost a frame anything over drawing the bar and the body. Measured 896 bytes before the
        // body joined layout and 64 after: Tabs is now a composite the widget cache can reuse.
        var root = new Container(Axis.Vertical,
        [
            new TextBlock("header") { Height = SizeConstraint.Fixed(1) },
            new Tabs(["One", "Two", "Three"], 1, new List(["a", "b", "c"]) { FocusKey = "items" }) { FocusKey = "tabs" },
        ]);
        var ctx = Primed(root);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            root.Render(ctx);
            ctx.ToAnsiFrame();
        });

        AssertUnder(512, perFrame, "Tabs with a List body, nothing changed");
    }

    [Fact]
    public void EmittingAFrame_ReusesItsBuilder()
    {
        // The builder a frame's ANSI is assembled in was a new one every frame, sized for
        // the whole screen whatever changed: 3,912 bytes on an unchanged 80x24 frame, half
        // of what the frame path allocated. Kept on the context, an unchanged frame emits
        // for nothing.
        var root = TwentyTextBlocks();
        var ctx  = Primed(root);
        root.Render(ctx);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            ctx.ToAnsiFrame();
        });

        Assert.Equal(0, perFrame);
    }

    // A line in the runs a syntax highlighter makes: six spans, a cluster and a wide glyph.
    private static StyledText HighlightedLine(string word) => StyledText.Of(
        new StyledSpan("select ", Style.Default.Foreground(Color.Cyan)), "name, ", new StyledSpan(word, Style.Default.Bold()),
        " from ", new StyledSpan("e\u0301 界 ", Style.Default.Foreground(Color.FromHex("#CE9178"))), new StyledSpan("-- note", Style.Default.Italic()));

    [Fact]
    public void WritingStyledRuns_CutsNoSubstrings()
    {
        // Each run used to be cut out of its line before it was written: a string per run, per
        // row, per frame. A row of highlighted text now allocates nothing at all.
        var line = HighlightedLine("total");
        var ctx = Primed(new TextBlock(""), 60, 24);
        var clip = ctx.CreateSub(new Region(2, 0, 50, 24));
        var selection = Style.Default.Background(Color.Blue);

        long perFrame = AllocatedPerCall(() =>
        {
            for (int row = 0; row < 24; row++)
            {
                StyledWriter.WriteLine(ctx, 0, row, line, 0, line.PlainText.Length, 60, Theme.Dark.BaseStyle, out _);
                StyledWriter.WriteLine(clip, -3, row, line, 0, line.PlainText.Length, 60, Theme.Dark.BaseStyle, selection, out _);
            }
        });

        Assert.Equal(0, perFrame);
    }

    [Fact]
    public void AnUnchangedFrameOfStyledRuns_SendsAndAllocatesNothing()
    {
        var line = HighlightedLine("total");
        var ctx = Primed(new TextBlock(""), 60, 24);
        string sent = "";
        void Frame()
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            for (int row = 0; row < 24; row++)
                StyledWriter.WriteLine(ctx, 0, row, line, 0, line.PlainText.Length, 60, Theme.Dark.BaseStyle, out _);
            sent = ctx.ToAnsiFrame();
        }

        Assert.Equal(0, AllocatedPerCall(Frame));
        Assert.Equal("", sent);
    }

    [Fact]
    public void AChangingFrame_AllocatesOnlyTheTextItSends()
    {
        // Cells hold no text of their own: what changes is appended from the style's opening and
        // the glyph, straight into a builder that is kept.
        StyledText[] lines = [HighlightedLine("total"), HighlightedLine("other")];
        var ctx = Primed(new TextBlock(""), 60, 24);
        int frame = 0, sent = 0;

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            var line = lines[frame++ % 2];
            for (int row = 0; row < 24; row++)
                StyledWriter.WriteLine(ctx, 0, row, line, 0, line.PlainText.Length, 60, Theme.Dark.BaseStyle, out _);
            sent = ctx.ToAnsiFrame().Length;
        });

        Assert.True(sent > 24, $"{sent} characters: nothing changed");
        // A string is two bytes a character and at most 32 bytes around them.
        AssertUnder(2 * sent + 32, perFrame, "24 rows of highlighted text, a word of each changing");
    }

    [Fact]
    public void WideTable_SizedToContentAndScrolled_AllocatesNoMoreThanFixedWidths()
    {
        // Measuring auto columns, finding the first column and drawing the cursor cell are
        // arithmetic over spans: they must add nothing to what writing the cells costs.
        // 1,000 rows of 40 columns of 6 characters; the 20 rows in view are what is measured.
        var rows = Enumerable.Range(0, 1000)
            .Select(r => (IReadOnlyList<string>)[.. Enumerable.Range(0, 40).Select(c => $"{r:D3}.{c:D2}")])
            .ToArray();
        // "000.00" plus one padding column each side: 8, so both tables lay out the same.
        var fixedWidths = new Table([.. Enumerable.Range(0, 40).Select(c => new TableColumn($"h{c}", 8))], rows, selectedIndex: 3);
        var auto = new Table([.. Enumerable.Range(0, 40).Select(c => TableColumn.Auto($"h{c}"))], rows, selectedIndex: 3)
        {
            SelectedColumn = 7,
            ColumnOffset = 5,
        };

        long Frame(IWidget table)
        {
            var ctx = Primed(table, 80, 22);
            return AllocatedPerCall(() =>
            {
                ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
                table.Render(ctx);
            });
        }

        long baseline = Frame(fixedWidths);
        long measured = Frame(auto);

        // Slack for the cursor cell's own strings; a per-cell or per-row allocation in the
        // measuring pass would be 20 x 40 cells and show as kilobytes.
        AssertUnder(baseline + 512, measured, $"auto-width scrolled table (fixed-width baseline {baseline})");
    }

    private static long TableFrame(Table table)
    {
        var ctx = Primed(table, 80, 22);
        return AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            table.Render(ctx);
        });
    }

    private static Table KeylessTable()
    {
        var rows = Enumerable.Range(0, 200)
            .Select(r => (IReadOnlyList<string>)[.. Enumerable.Range(0, 6).Select(c => $"{r:D3}.{c}")])
            .ToArray();
        return new Table([.. Enumerable.Range(0, 6).Select(c => new TableColumn($"h{c}", 10))], rows, selectedIndex: 3)
        {
            SelectedColumn = 2,
        };
    }

    [Fact]
    public void KeylessTable_FrameAllocatesNoMoreThanBeforeTableWasFocusable()
    {
        // Table gained IFocusable, opt-in through FocusKey. A table that never sets one must
        // cost what it did: the focus check in Render is two field reads, no allocation.
        // The frame measured 5,280 bytes on the commit before Table became focusable. Like every
        // budget here it is a ceiling with headroom: CI has measured 5,311 on unchanged code, and
        // the regressions this class exists for are multiples, not tens of bytes.
        AssertUnder(5800, TableFrame(KeylessTable()), "keyless table");
    }

    [Fact]
    public void FocusedTable_FrameAllocatesNoMoreThanAKeylessOne()
    {
        long keyless = TableFrame(KeylessTable());
        long focused = TableFrame(KeylessTable() with { FocusKey = "grid", HasFocus = true });

        AssertUnder(keyless, focused, "focused table");
    }

    [Fact]
    public void OneLineTextBlock_RendersWithoutAllocating()
    {
        // A label that fits is written as it stands. Wrapping it built a list holding a
        // copy of its text, every frame, for every TextBlock on screen.
        var block = new TextBlock("Item 01");
        var ctx   = Primed(block, height: 1);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            block.Render(ctx);
        });

        Assert.Equal(0, perFrame);
    }

    [Fact]
    public void TextArea_WithoutStyledLines_RendersAsItDidBefore()
    {
        // StyledLines is a null check on the plain path: it must cost the checks and no
        // bytes. The ceiling is the measured plain frame, so a styled-path cost leaking into
        // plain lines shows up as bytes here.
        var area = new TextArea(["select * from t", "where x = 1", ""], 1, 3) { HasFocus = true };
        var ctx = Primed(area, 40, 3);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            area.Render(ctx);
        });

        Assert.Equal(0, perFrame);
    }

    [Fact]
    public void TextArea_WithoutGutter_CostsWhatItDidBeforeTheGutter()
    {
        // The gutter is opt-in: with LineNumbers off and no markers the frame must cost what it
        // did before it existed. A scrolled, selected frame is the dearest plain path (the
        // clip and the selection state): 248 bytes a frame. It was 424 while each of the three
        // runs cut its text out of the line; the commit before the gutter measured 400, before
        // undo gave TextAreaState two more fields. A gutter leaking into the plain path shows
        // as bytes over that.
        var area = new TextArea(["select * from t where x = 1 and y = 2 and z = 3", "where x = 1", ""], 0, 40)
        {
            HasFocus = true, SelectionAnchor = (0, 2),
        };
        var ctx = Primed(area, 20, 3);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            area.Render(ctx);
        });

        Assert.True(perFrame <= 248, $"{perFrame} bytes a frame");
    }

    [Fact]
    public void TextArea_CursorLine_RendersWithoutAllocating()
    {
        // HighlightCursorLine is a style merge per frame and a fill with the merged style: the
        // tint is a struct, so a tinted frame costs what a plain one does.
        var area = new TextArea(["select * from t", "where x = 1", ""], 1, 3) { HasFocus = true, HighlightCursorLine = true };
        var ctx = Primed(area, 40, 3);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            area.Render(ctx);
        });

        Assert.Equal(0, perFrame);
    }

    [Fact]
    public void TextArea_Highlights_AllocateOnlyTheClipTheyDrawThrough()
    {
        // Matches are found by binary search and walked in place: no list, no per-line array.
        // The runs are written from the line itself, so 3,000 matches off screen must cost the
        // same as none, and so must the visible ones but for the one clip. Measured 64 bytes for
        // three rows; 496 when every run cut a string out of its line.
        var lines = Enumerable.Range(0, 3000).Select(i => $"select a, b from t{i} where x = {i}").ToArray();
        var matches = new List<TextHighlight>();
        for (int i = 0; i < lines.Length; i++) matches.Add(new TextHighlight(i, 7, 8));
        var plain = new TextArea(lines, 2000, 3) { HasFocus = true, ScrollRow = 2000 };
        var area = plain with { Highlights = matches, CurrentHighlight = 2001 };
        var offscreen = plain with { ScrollRow = 0, CursorRow = 0, Highlights = matches.Skip(2500).ToArray() };

        long Measure(TextArea a)
        {
            var ctx = Primed(a, 40, 3);
            return AllocatedPerCall(() =>
            {
                ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
                a.Render(ctx);
            });
        }

        long none = Measure(plain), drawn = Measure(area), skipped = Measure(offscreen with { Highlights = null });
        Assert.Equal(0, none);
        // Three visible rows, a match each: three runs of text (before, match, after), which
        // allocate nothing, through the one clip the overlays need.
        Assert.True(drawn <= 128, $"{drawn} bytes a frame with a match on every visible row");
        // Matches below the viewport are not walked: the clip the overlays need (64 bytes) and
        // nothing per match, however many follow.
        long below = Measure(offscreen);
        Assert.True(below <= 64, $"{below} bytes a frame with {offscreen.Highlights!.Count} matches below the viewport");
        Assert.Equal(0, skipped);
    }

    [Fact]
    public void TextArea_Marks_AreFoundByBinarySearch_AndAllocateOnlyTheClipTheyDrawThrough()
    {
        // Marks are looked up as matches are: a binary search to the first visible row, then a
        // walk of the visible ones. 100,000 marks with three rows on screen must read a
        // handful of entries, not all of them, and cost no string per run drawn.
        var lines = Enumerable.Range(0, 100_000).Select(i => $"select a, b from t{i} where x = {i}").ToArray();
        var style = Style.Default.Background(Color.FromHex("#3D2E00"));
        var marks = new CountingList<TextMark>(
            [.. Enumerable.Range(0, lines.Length).Select(i => i % 2 == 0 ? TextMark.Line(i, style) : new TextMark(i, 7, 8, style))]);
        var plain = new TextArea(lines, 60_000, 3) { HasFocus = true, ScrollRow = 60_000 };
        var area = plain with { Marks = marks };

        var ctx = Primed(area, 40, 3);
        marks.Reads = 0;
        ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
        area.Render(ctx);
        // log2(100,000) is 17 probes, then each of three rows reads its marks and the next:
        // 47 reads measured. A linear scan reads 60,000 before reaching the viewport.
        Assert.True(marks.Reads <= 64, $"{marks.Reads} reads of {marks.Count} marks for three visible rows");

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            area.Render(ctx);
        });
        // A mark per row, and the clip the overlays need: 64 bytes measured, 216 when each run
        // cut out a string. The edge fill is a cached blank and the resolved style a struct.
        Assert.True(perFrame <= 128, $"{perFrame} bytes a frame with a mark on every visible row");
    }

    /// <summary>A list that counts reads of its indexer, to prove what a lookup touches.</summary>
    private sealed class CountingList<T>(T[] items) : IReadOnlyList<T>
    {
        public int Reads;
        public T this[int index] { get { Reads++; return items[index]; } }
        public int Count => items.Length;
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => items.GetEnumerator();
    }

    [Fact]
    public void TextArea_SelectionOverStyledLines_StaysWithinBudget()
    {
        // The selection overlays a span's style instead of switching the base to reverse: one
        // style merge per run, a struct. The runs are written from the line, so a frame allocates
        // the clip and the selection state (248 bytes measured, 448 with a string per run).
        var styled = StyledText.Lines("select * from t where x = 1\nwhere y = 2", [(0, 6, Style.Default.Foreground(Color.Cyan))]);
        var area = new TextArea(["select * from t where x = 1", "where y = 2"], 1, 5)
        {
            HasFocus = true, SelectionAnchor = (0, 2), StyledLines = styled,
        };
        var ctx = Primed(area, 40, 3);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            area.Render(ctx);
        });

        Assert.True(perFrame <= 320, $"{perFrame} bytes a frame");
    }

    [Fact]
    public void TextInput_WithoutMask_RendersWithoutAllocating()
    {
        // MaskChar is a null check on the plain path: no mask string, no index mapping cost.
        var input = new TextInput("a plain value", cursorPosition: 5) { HasFocus = true };
        var ctx = Primed(input, 40, 1);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            input.Render(ctx);
        });

        Assert.Equal(0, perFrame);
    }

    [Fact]
    public void SteadyStateFrame_OfReusableComposites_StaysWithinBudget()
    {
        // Guards the widget render cache. When RegisterWidget consumed the previous frame's
        // map, only the first row was reusable and this tree cost ~131 KB a frame instead
        // of ~6 KB — with pixel-identical output, so nothing else noticed.
        var root = TwelveBorderedRows();
        var ctx  = Primed(root);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            root.Render(ctx);
            ctx.ToAnsiFrame();
        });

        AssertUnder(20_000, perFrame, "12 reusable BorderBox rows, nothing changed");
    }

    [Fact]
    public void TitledBorderBox_WithEdgeOptionsOff_AllocatesOnlyTheBodyContext()
    {
        // Edge text, title style and padding are opt-in. A box that uses none of them draws
        // its title in one write of the string it already has, as it did before they existed:
        // nothing is built, joined or padded per frame. Measured: 64 bytes, the SubRenderContext
        // the body renders through, the same as before the options existed.
        var box  = new BorderBox("A title", new TextBlock("body"), Style.Default.BorderForeground(Color.Cyan));
        var ctx  = Primed(box);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            box.Render(ctx);
        });

        AssertUnder(128, perFrame, "a titled BorderBox with no edge options");
    }

    [Fact]
    public void BorderBox_WithPlainEdgeText_AllocatesOnlyTheBodyContext()
    {
        // Plain strings, left and right, header and footer, padded: Spaces is cached and
        // TruncateToWidth hands back the string it was given when it fits.
        var box = new BorderBox("Left", new TextBlock("body")) { TitleRight = "Right", Footer = "foot",
            FooterRight = "Ln 3, Col 5", TitlePadding = 1, TitleStyle = Style.Default.Bold() };
        var ctx = Primed(box);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            box.Render(ctx);
        });

        AssertUnder(128, perFrame, "a BorderBox with plain titles and footers");
    }

    [Fact]
    public void SteadyStateFrame_OfNonAsciiText_StaysWithinBudget()
    {
        // A cell is a number, whatever it shows, so non-ASCII text must cost a frame no more
        // than ASCII. It was ~62 KB on this tree when each such cell built a rune string and a
        // styled concatenation and wrapping a string per rune, and is 1,280 bytes now, the
        // same as the ASCII tree above.
        var root = new Container(Axis.Vertical, [.. Enumerable.Range(0, 20)
            .Select(i => (IWidget)new TextBlock($"項目 {i:D2} — café ▀▀▀"))]);
        var ctx  = Primed(root);

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            root.Render(ctx);
            ctx.ToAnsiFrame();
        });

        AssertUnder(4_000, perFrame, "20 non-ASCII TextBlocks, nothing changed");
    }

    [Fact]
    public void MeasuringGraphemeClusters_DoesNotAllocate()
    {
        // VisualWidth runs in layout, every frame. Clustering goes through
        // StringInfo.GetNextTextElementLength on a span; the string overloads of
        // StringInfo allocate an enumerator or an index array per call.
        const string Text = "ab \U0001F468\u200D\U0001F469\u200D\U0001F467 \U0001F44D\U0001F3FD \U0001F1EF\U0001F1F5 e\u0301 \u0E01\u0E33 日本";

        long perCall = AllocatedPerCall(() =>
        {
            TextUtils.VisualWidth(Text);
            TextUtils.VisualWidth(Text.AsSpan());
            TextUtils.MeasureWrapped(Text, 7, out _);
        });

        Assert.Equal(0, perCall);
    }

    [Fact]
    public void SynchronizedFlush_AllocatesNoMoreThanAnUnsynchronizedOne()
    {
        // Wrapping a frame appends two constant sequences to the output buffer; it must not
        // cost a frame anything beyond their bytes.
        using var plain = new ConsoleForge.Terminal.AnsiTerminal(new ConsoleForge.Terminal.AnsiTerminalOptions
        {
            Output = Stream.Null, Input = Stream.Null, GetSize = () => new Size(80, 24),
        });
        using var synced = new ConsoleForge.Terminal.AnsiTerminal(new ConsoleForge.Terminal.AnsiTerminalOptions
        {
            Output = Stream.Null,
            Input = new MemoryStream("\x1b[?2026;2$y"u8.ToArray()),
            GetSize = () => new Size(80, 24),
        }) { KittyKeyboard = false };
        synced.EnterRawMode();
        synced.InputThread?.Join(TimeSpan.FromSeconds(10)); // reads the reply, then the stream ends
        Assert.True(synced.SynchronizedOutputSupported);

        var root = TwentyTextBlocks();
        var plainRenderer  = new Renderer();
        var syncedRenderer = new Renderer();
        long Frame(Renderer renderer, ConsoleForge.Terminal.AnsiTerminal terminal) => AllocatedPerCall(() =>
        {
            renderer.Render(root, 80, 24, Theme.Dark, ColorProfile.TrueColor);
            renderer.Flush(terminal);
        });

        // Interleaved rounds, keeping each side's least: JIT tiering finishing during one
        // side's measurement once made it look heavier than the other (1 run in 20).
        long unsynchronized = long.MaxValue, synchronized = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            unsynchronized = Math.Min(unsynchronized, Frame(plainRenderer, plain));
            synchronized   = Math.Min(synchronized, Frame(syncedRenderer, synced));
        }

        Assert.True(synchronized <= unsynchronized,
            $"a synchronized frame allocated {synchronized} bytes, an unsynchronized one {unsynchronized}");
    }

    [Fact]
    public void NewContext_RenderingOnlyALeaf_AllocatesNoWidgetCacheBookkeeping()
    {
        // A leaf never consults the widget cache, so a context that renders only leaves
        // must not pay for the cache's bookkeeping. ViewDescriptor builds a context every
        // frame. The pending-render stack was allocated eagerly, 152 B per context that
        // nothing read: 520 B here before, 368 B after.
        //
        // The budget was 400 while a cell held its text. Cells are numbers now, and the tables
        // that say what they stand for belong to the context: about 1,100 B, once per context,
        // from the first styled write (none before it), and 1,368 B in all. An app draws every
        // frame with one context, so it pays this once; per frame the numbers are what makes
        // filling, copying and comparing cells cheap.
        var leaf   = new TextBlock("x");
        var layout = LayoutEngine.Resolve(leaf, 1, 1);
        var region = new Region(0, 0, 1, 1);

        long perContext = AllocatedPerCall(() =>
        {
            var ctx = new RenderContext(region, Theme.Dark, ColorProfile.TrueColor, layout);
            leaf.Render(ctx);
        });

        AssertUnder(1_500, perContext, "new context + one leaf render");
    }

    [Fact]
    public void Layout_OfAutoChildren_DoesNotAllocatePerMeasure()
    {
        // Resolving a layout allocates its Dictionary; the measure pass on top of it must
        // not add per-child allocations.
        var root = TwentyTextBlocks();

        long withAuto = AllocatedPerCall(() => LayoutEngine.Resolve(root, 80, 24));

        var flexRoot = new Container(Axis.Vertical, [.. Enumerable.Range(0, 20)
            .Select(i => (IWidget)new TextBlock($"Item {i:D2}") { Height = SizeConstraint.Flex(1) })]);
        long withFlex = AllocatedPerCall(() => LayoutEngine.Resolve(flexRoot, 80, 24));

        Assert.True(withAuto <= withFlex + 512,
            $"measuring Auto children allocated {withAuto - withFlex} bytes more than " +
            $"resolving flex ones ({withAuto} vs {withFlex})");
    }

    // ── The diff actually diffs ───────────────────────────────────────────────

    [Fact]
    public void UnchangedFrame_EmitsFarLessThanAFullRepaint()
    {
        // The diff used to skip its comparison for cells holding null — most of the screen —
        // and re-emit them, so an "incremental" frame was within 0.2% of a full repaint.
        var root = TwentyTextBlocks();

        var layout = LayoutEngine.Resolve(root, 80, 24);
        var region = layout.GetRegion(root)!.Value;
        var ctx    = new RenderContext(region, Theme.Dark, ColorProfile.TrueColor, layout);

        root.Render(ctx);
        string fullRepaint = ctx.ToAnsiFrame();

        ctx.Reset(region, Theme.Dark, ColorProfile.TrueColor, layout);
        root.Render(ctx);
        string unchanged = ctx.ToAnsiFrame();

        Assert.True(unchanged.Length < fullRepaint.Length / 10,
            $"an unchanged frame emitted {unchanged.Length} characters against " +
            $"{fullRepaint.Length} for a full repaint — the diff is not diffing");
    }

    [Fact]
    public void ChangingOneRow_EmitsOnlyThatRow()
    {
        var rows = Enumerable.Range(0, 20)
            .Select(i => (IWidget)new TextBlock($"Item {i:D2}"))
            .ToArray();

        var layout = LayoutEngine.Resolve(new Container(Axis.Vertical, rows), 80, 24);
        var region = new Region(0, 0, 80, 24);
        var ctx    = new RenderContext(region, Theme.Dark, ColorProfile.TrueColor, layout);

        IWidget first = new Container(Axis.Vertical, rows);
        first.Render(ctx);
        string fullRepaint = ctx.ToAnsiFrame();

        rows[7] = new TextBlock("Item XX");
        IWidget second = new Container(Axis.Vertical, rows);
        var layout2 = LayoutEngine.Resolve(second, 80, 24);

        ctx.Reset(region, Theme.Dark, ColorProfile.TrueColor, layout2);
        second.Render(ctx);
        string oneRowChanged = ctx.ToAnsiFrame();

        // Only the cells that differ are emitted — "Item 07" and "Item XX" share a prefix,
        // so the diff writes two characters, not the row and certainly not the screen.
        Assert.Contains("X", oneRowChanged);
        Assert.DoesNotContain("Item 03", oneRowChanged);
        Assert.DoesNotContain("Item 19", oneRowChanged);
        Assert.True(oneRowChanged.Length < fullRepaint.Length / 5,
            $"changing one row of twenty emitted {oneRowChanged.Length} characters " +
            $"against {fullRepaint.Length} for a full repaint");
    }

    // ── Layout reuse ──────────────────────────────────────────────────────────

    [Fact]
    public void ResolveInto_AReusedLayout_DoesNotAllocate()
    {
        // Resolving allocated a fresh Dictionary every frame — 2,616 bytes on this tree,
        // 16% of a changed frame. Allocate() itself allocates nothing (AllocateContainer
        // rents its int arrays), so clearing and refilling costs nothing once the
        // dictionary has reached its steady-state capacity.
        var root = TwentyTextBlocks();
        var buf  = new ResolvedLayout();

        long perCall = AllocatedPerCall(() => LayoutEngine.ResolveInto(buf, root, 80, 24));

        AssertUnder(256, perCall, "resolving into a reused layout");
    }

    // ── Hyperlinks and adaptive colours ───────────────────────────────────────

    [Fact]
    public void Style_StaysWithinItsSize()
    {
        // Style is copied for every write that does not take it by reference, so growth here is
        // paid on every cell. It was 192 bytes with everything in line; the border, spacing,
        // size and alignment are behind one reference now, which leaves 40.
        int size = System.Runtime.CompilerServices.Unsafe.SizeOf<Style>();
        Assert.True(size <= 48, $"Style is {size} bytes; it was 40 when this was written.");
    }

    [Fact]
    public void ABoxBuiltInTheView_AllocatesItsOwnStyleAtMost()
    {
        // A view makes its widgets anew, often with a style made there too. Per frame a new box and its body cost 416 bytes
        // with a kept style and 616 with one made on the spot, where the border colour takes an object; both were 872 while
        // a Style held everything in line.
        var kept = Style.Default.BorderForeground(Color.Red);
        long Frame(Func<IWidget> view)
        {
            var renderer = new Renderer();
            return AllocatedPerCall(() => renderer.Render(view(), 60, 20, Theme.Dark, ColorProfile.TrueColor));
        }

        AssertUnder(500, Frame(() => new BorderBox("a", new TextBlock("x"), kept)), "a new BorderBox with a kept style");
        AssertUnder(700, Frame(() => new BorderBox("a", new TextBlock("x"), Style.Default.BorderForeground(Color.Red))), "a new BorderBox with a new style");
        AssertUnder(500, Frame(() => new BorderBox("a", new TextBlock("x"))), "a new BorderBox with the default style");
    }

    [Fact]
    public void InheritingAThemesBorder_AllocatesOnce()
    {
        // What is behind that reference is an object, and a widget's border takes the theme's
        // colour on every frame: 160 bytes a frame for every box on screen, if it were made anew.
        var widget = Style.Default.Border(Borders.Normal);
        var plain = Style.Default.Foreground(Color.Red);

        Assert.Equal(0, AllocatedPerCall(() => widget.Inherit(Theme.Dark.BorderStyle)));
        Assert.Equal(0, AllocatedPerCall(() => plain.Inherit(Theme.Dark.BorderStyle)));
        // Nor does a style that sets none of those parts make one.
        var bold = Style.Default.Bold();
        Assert.Equal(0, AllocatedPerCall(() => plain.Inherit(bold).Italic().Background(Color.Blue).BorderTop()));
    }

    [Fact]
    public void LinkedCells_AreBuiltOnce()
    {
        // A linked cell is the plain cell inside an open and a close; a frame that rebuilt
        // that string per cell per frame would allocate for every character of every link.
        var style = Style.Default.Foreground(Color.Red).Link("https://example.com/");
        style.RenderChar('x');

        Assert.Same(style.RenderChar('x'), style.RenderChar('x'));
        Assert.Same(style.RenderCell("界", ColorProfile.TrueColor), style.RenderCell("界", ColorProfile.TrueColor));
        Assert.Equal(0, AllocatedPerCall(() => style.RenderChar('x')));
    }

    [Fact]
    public void ChangingFrame_OfLinkedText_StaysWithinBudget()
    {
        var root = new TextBlock();
        var layout = LayoutEngine.Resolve(root, 80, 24);
        var ctx = new RenderContext(new Region(0, 0, 80, 24), Theme.Dark, ColorProfile.TrueColor, layout);
        var link = Style.Default.Link("https://example.com/a");
        int n = 0;

        long perFrame = AllocatedPerCall(() =>
        {
            ctx.Reset(ctx.Region, Theme.Dark, ColorProfile.TrueColor, ctx.Layout);
            n++;
            for (int row = 0; row < 24; row++)
                ctx.Write(0, row, (n % 2 == 0 ? "abcdefghij " : "jihgfedcba ") + row, link);
            ctx.ToAnsiFrame();
        });

        AssertUnder(30_000, perFrame, "24 rows of linked text, all changing");
    }

    [Fact]
    public void AFrameWithNoLinksAndNoAdaptiveColours_ResolvesNothing()
    {
        // The only cost the two features put on an ordinary write is a test of the style.
        var style = Style.Default.Foreground(Color.Red).Bold().Background(Color.FromHex("#102030"));
        Assert.False(style.HasAdaptiveColors);
        Assert.Null(style.LinkTarget);
        Assert.Equal(0, AllocatedPerCall(() => style.Resolve(false)));
    }

    // ── Inspector ─────────────────────────────────────────────────────────────

    [Fact]
    public void Frame_WithTheInspectorOff_AllocatesNothingForIt()
    {
        // The inspector hangs off the renderer as a null check. A frame without one must
        // allocate exactly what it did before the overlay existed — and a hidden one, which
        // an app that set CONSOLEFORGE_INSPECT=1 pays between F12 presses, no more.
        var root = TwentyTextBlocks();
        long Frame(Renderer renderer) => AllocatedPerCall(() =>
            renderer.Render(root, 80, 24, Theme.Dark, ColorProfile.TrueColor));

        var off = new Renderer();
        Assert.Null(off.Inspector);
        var hidden = new Renderer { Inspector = new Inspector() };

        long offBytes = Frame(off);
        long hiddenBytes = Frame(hidden);

        // Not Equal: the figure is an average over the iterations, so something allocated
        // once during them (JIT tiering, a cache warming) shows up as a few bytes a frame, and
        // CI saw 1,282 against 1,280. No object is smaller than 24 bytes, so anything the
        // hidden inspector allocated every frame would still fail this.
        Assert.True(hiddenBytes - offBytes < 24,
            $"A hidden inspector cost {hiddenBytes - offBytes} bytes a frame ({hiddenBytes} against {offBytes}).");
        AssertUnder(10_000, offBytes, "20 Auto TextBlocks through Renderer.Render, inspector off");
    }
}
