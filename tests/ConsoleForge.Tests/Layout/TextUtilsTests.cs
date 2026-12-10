using System.Text;
using ConsoleForge.Layout;

namespace ConsoleForge.Tests.Layout;

/// <summary>Unit tests for <see cref="TextUtils"/>.</summary>
public class TextUtilsTests
{
    // ── VisualWidth ───────────────────────────────────────────────────────────

    [Fact]
    public void VisualWidth_EmptyString_IsZero()
    {
        Assert.Equal(0, TextUtils.VisualWidth(""));
    }

    [Fact]
    public void VisualWidth_AsciiString_EqualsByteLength()
    {
        Assert.Equal(5, TextUtils.VisualWidth("hello"));
        Assert.Equal(3, TextUtils.VisualWidth("ABC"));
    }

    [Fact]
    public void VisualWidth_CjkChar_CountsAsTwo()
    {
        // 日 is U+65E5, in the CJK Unified Ideographs block → width 2
        Assert.Equal(2, TextUtils.VisualWidth("日"));
    }

    [Fact]
    public void VisualWidth_ThreeCjkChars_SixColumns()
    {
        Assert.Equal(6, TextUtils.VisualWidth("日本語"));
    }

    [Fact]
    public void VisualWidth_MixedAsciiAndCjk()
    {
        // "A日B" = 1 + 2 + 1 = 4
        Assert.Equal(4, TextUtils.VisualWidth("A日B"));
    }

    [Fact]
    public void VisualWidth_Emoji_CountsAsTwo()
    {
        // 😀 U+1F600, in emoji block → width 2
        Assert.Equal(2, TextUtils.VisualWidth("😀"));
    }

    [Fact]
    public void VisualWidth_FullwidthLatin_CountsAsTwo()
    {
        // Ａ U+FF21 is fullwidth Latin Capital A → width 2
        Assert.Equal(2, TextUtils.VisualWidth("Ａ"));
    }

    [Fact]
    public void VisualWidth_SpanOverload_SameAsStringOverload()
    {
        var s = "A日B";
        Assert.Equal(TextUtils.VisualWidth(s), TextUtils.VisualWidth(s.AsSpan()));
    }

    // ── TruncateToWidth ───────────────────────────────────────────────────────

    [Fact]
    public void TruncateToWidth_ShortAscii_Unchanged()
    {
        Assert.Equal("hi", TextUtils.TruncateToWidth("hi", 10));
    }

    [Fact]
    public void TruncateToWidth_ExactAscii_Unchanged()
    {
        Assert.Equal("hello", TextUtils.TruncateToWidth("hello", 5));
    }

    [Fact]
    public void TruncateToWidth_LongAscii_Truncated()
    {
        Assert.Equal("hel", TextUtils.TruncateToWidth("hello", 3));
    }

    [Fact]
    public void TruncateToWidth_CjkExact_Unchanged()
    {
        // "日本" = 4 columns → fits in 4
        Assert.Equal("日本", TextUtils.TruncateToWidth("日本", 4));
    }

    [Fact]
    public void TruncateToWidth_CjkTruncatesMidChar()
    {
        // "日本語" = 6 cols, truncate to 5 → "日本" (4 cols) because "語" would push to 6
        var result = TextUtils.TruncateToWidth("日本語", 5);
        Assert.Equal("日本", result);
        Assert.Equal(4, TextUtils.VisualWidth(result));
    }

    [Fact]
    public void TruncateToWidth_ZeroWidth_ReturnsEmpty()
    {
        Assert.Equal("", TextUtils.TruncateToWidth("hello", 0));
    }

    [Fact]
    public void TruncateToWidth_NegativeWidth_ReturnsEmpty()
    {
        Assert.Equal("", TextUtils.TruncateToWidth("hello", -1));
    }

    [Fact]
    public void TruncateToWidth_MixedAsciiCjk_CorrectResult()
    {
        // "A日B" = 4 cols, truncate to 3 → "A日" = 3... wait: A=1, 日=2, total 3 fits
        Assert.Equal("A日", TextUtils.TruncateToWidth("A日B", 3));
    }

    // ── FitToWidth ────────────────────────────────────────────────────────────

    [Fact]
    public void FitToWidth_ShortAscii_PadsRight()
    {
        var result = TextUtils.FitToWidth("hi", 5);
        Assert.Equal("hi   ", result);
        Assert.Equal(5, result.Length);
    }

    [Fact]
    public void FitToWidth_ExactAscii_Unchanged()
    {
        var result = TextUtils.FitToWidth("hello", 5);
        Assert.Equal("hello", result);
    }

    [Fact]
    public void FitToWidth_LongAscii_Truncated()
    {
        var result = TextUtils.FitToWidth("hello world", 5);
        Assert.Equal("hello", result);
    }

    [Fact]
    public void FitToWidth_CjkPadsToExact()
    {
        // "日" = 2 cols, fit to 5 → "日   " (3 spaces to pad to 5)
        var result = TextUtils.FitToWidth("日", 5);
        Assert.Equal(5, TextUtils.VisualWidth(result));
    }

    [Fact]
    public void FitToWidth_CjkWouldOverflow_SubstitutesSpace()
    {
        // "日本" = 4 cols, fit to 3 → "日 " (wide char 日 takes 2, then 1 space, total 3)
        // Actually: 日 fits (2 cols), 本 would make 4 > 3, but 本 is 2 wide and we need 1 more col →
        // substitute a space for the partial wide char
        var result = TextUtils.FitToWidth("日本", 3);
        Assert.Equal(3, TextUtils.VisualWidth(result));
    }

    [Fact]
    public void FitToWidth_ZeroWidth_ReturnsEmpty()
    {
        Assert.Equal("", TextUtils.FitToWidth("hello", 0));
    }

    [Fact]
    public void FitToWidth_EmptyString_ReturnsPaddedSpaces()
    {
        var result = TextUtils.FitToWidth("", 4);
        Assert.Equal("    ", result);
    }

    // ── WrapToWidth ───────────────────────────────────────────────────────────

    [Fact]
    public void WrapToWidth_ShortLine_NoWrap()
    {
        var lines = TextUtils.WrapToWidth("hello", 10);
        Assert.Single(lines);
        Assert.Equal("hello", lines[0]);
    }

    [Fact]
    public void WrapToWidth_ExactWidth_NoWrap()
    {
        var lines = TextUtils.WrapToWidth("hello", 5);
        Assert.Single(lines);
        Assert.Equal("hello", lines[0]);
    }

    [Fact]
    public void WrapToWidth_LongAscii_WrapsAtWidth()
    {
        var lines = TextUtils.WrapToWidth("abcdefghij", 4);
        Assert.Equal(3, lines.Count);
        Assert.Equal("abcd", lines[0]);
        Assert.Equal("efgh", lines[1]);
        Assert.Equal("ij",   lines[2]);
    }

    [Fact]
    public void WrapToWidth_HardNewline_AlwaysBreaks()
    {
        var lines = TextUtils.WrapToWidth("a\nb\nc", 10);
        Assert.Equal(3, lines.Count);
        Assert.Equal("a", lines[0]);
        Assert.Equal("b", lines[1]);
        Assert.Equal("c", lines[2]);
    }

    [Fact]
    public void WrapToWidth_EmptyLine_PreservedAsEmpty()
    {
        var lines = TextUtils.WrapToWidth("a\n\nb", 10);
        Assert.Equal(3, lines.Count);
        Assert.Equal("", lines[1]);
    }

    [Fact]
    public void WrapToWidth_CjkWrapsByColumn()
    {
        // "日本語文字" = 10 cols, wrap to 4 → ["日本", "語文", "字"]
        var lines = TextUtils.WrapToWidth("日本語文字", 4);
        Assert.Equal(3, lines.Count);
        Assert.All(lines, l => Assert.True(TextUtils.VisualWidth(l) <= 4));
    }

    [Fact]
    public void WrapToWidth_ZeroWidth_ReturnsEmpty()
    {
        var lines = TextUtils.WrapToWidth("hello", 0);
        Assert.Empty(lines);
    }

    // ── RuneDisplayWidth ─────────────────────────────────────────────────────

    [Fact]
    public void RuneDisplayWidth_AsciiLetter_IsOne()
    {
        Assert.Equal(1, TextUtils.RuneDisplayWidth(new Rune('A')));
    }

    [Fact]
    public void RuneDisplayWidth_Space_IsOne()
    {
        Assert.Equal(1, TextUtils.RuneDisplayWidth(new Rune(' ')));
    }

    [Fact]
    public void RuneDisplayWidth_CjkIdeograph_IsTwo()
    {
        // 中 U+4E2D in CJK Unified Ideographs
        Assert.Equal(2, TextUtils.RuneDisplayWidth(new Rune('中')));
    }

    [Fact]
    public void RuneDisplayWidth_HangulSyllable_IsTwo()
    {
        // 가 U+AC00
        Assert.Equal(2, TextUtils.RuneDisplayWidth(new Rune('가')));
    }

    [Fact]
    public void RuneDisplayWidth_FullwidthLatin_IsTwo()
    {
        // Ａ U+FF21
        Assert.Equal(2, TextUtils.RuneDisplayWidth(new Rune('Ａ')));
    }

    // ── Control characters ────────────────────────────────────────────────────
    // The renderer draws no column for a control character and one for a tab; the
    // ASCII fast paths counted one column for every char, so "ab\r" measured 3.

    [Theory]
    [InlineData("ab\r", 2)]
    [InlineData("a\tb", 3)]
    [InlineData("a\u001bb", 2)]
    [InlineData("\u007f", 0)]
    public void VisualWidth_ControlCharacters(string text, int expected)
    {
        Assert.Equal(expected, TextUtils.VisualWidth(text));
        Assert.Equal(expected, TextUtils.VisualWidth(text.AsSpan()));
    }

    [Fact]
    public void TruncateToWidth_DoesNotCountACarriageReturn()
    {
        Assert.Equal("ab\rc", TextUtils.TruncateToWidth("ab\rcd", 3));
    }

    [Fact]
    public void WrapToWidth_DoesNotCountACarriageReturn()
    {
        Assert.Equal(["ab\r", "cd"], TextUtils.WrapToWidth("ab\r\ncd", 2));
        Assert.Equal(1, TextUtils.MeasureWrapped("ab\r", 2, out int widest));
        Assert.Equal(2, widest);
    }

    // ── Grapheme clusters ─────────────────────────────────────────────────────
    // Expectations are ghostty's cursor column after printing the text alone with
    // mode 2027 (grapheme clustering) on: one cluster is one cell, at most 2 wide.

    [Theory]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467", 2)] // ZWJ family
    [InlineData("\U0001F44D\U0001F3FD", 2)]                        // skin tone
    [InlineData("\U0001F1EF\U0001F1F5", 2)]                        // flag
    [InlineData("\U0001F1EF", 2)]                                   // lone regional indicator
    [InlineData("\U0001F1EF\U0001F1F5\U0001F1FA", 4)]              // flag + lone indicator
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F", 2)] // tag flag
    [InlineData("1\uFE0F\u20E3", 2)]                               // keycap with VS16
    [InlineData("1\u20E3", 1)]                                      // keycap without VS16
    [InlineData("\u2764\uFE0F", 2)]                                 // heart VS16
    [InlineData("\u2764\uFE0E", 1)]                                 // heart VS15
    [InlineData("\U0001F469\u200D\U0001F4BB", 2)]                  // woman technologist
    [InlineData("\U0001F3F3\uFE0F\u200D\U0001F308", 2)]           // rainbow flag
    [InlineData("a\u200Db", 2)]
    [InlineData("\u0915\u093F", 2)]                                 // devanagari ki
    [InlineData("\u0E01\u0E33", 2)]                                 // thai
    [InlineData("\u1100\u1161\u11A8", 2)]                          // hangul jamo L V T
    [InlineData("\uAC01", 2)]                                       // hangul syllable
    [InlineData("e\u0301", 1)]
    [InlineData("\u65E5", 2)]                                       // CJK
    [InlineData("\U0001F3FD", 2)]                                   // emoji modifier alone
    [InlineData("\u0BA8\u0BBF", 2)]                                 // tamil ni
    [InlineData("\u0644\u0627", 2)]                                 // arabic lam alef
    // A cluster is one cell, and a cell is at most 2 columns however many spacing
    // marks or ZWJ-joined pictographs it holds.
    [InlineData("\u0E01\u0E33\u0E33", 2)]
    [InlineData("\u0915\u093F\u093E", 2)]
    [InlineData("\u2764\u200D\U0001F525", 2)]                      // heart on fire, no VS16
    [InlineData("\u2764\uFE0F\u200D\U0001F525", 2)]
    // Variation selectors act only straight after a code point that takes them
    // (emoji-variation-sequences.txt): VS15 narrows a default-emoji one, and a
    // selector after anything else is ignored.
    [InlineData("\u231A\uFE0E", 1)]                                 // watch, text style
    [InlineData("a\uFE0F", 1)]
    [InlineData("x\u00E9\uFE0F", 2)]                                // é is not a base
    [InlineData("\u2764\uFE0E\uFE0F", 1)]                          // VS16 follows VS15, not the heart
    [InlineData("\u2764\uFE0F\uFE0E", 2)]
    [InlineData("\U0001F600\uFE0E", 2)]                             // grin takes no selectors
    // An emoji modifier asks for emoji presentation of a narrow base.
    [InlineData("\u261D\U0001F3FD", 2)]
    // A modifier joins only an Emoji_Modifier_Base; anywhere else it is a 2-column swatch
    // of its own (uucode's UTS #51 tailoring, where .NET's StringInfo joins any base).
    [InlineData("a\U0001F3FD", 3)]
    [InlineData("\U0001F1EF\U0001F3FD", 4)]                      // lone indicator, then swatch
    [InlineData("\U0001F600\U0001F3FD", 4)]                      // grin is no modifier base
    [InlineData("\U0001F44D\U0001F3FD\U0001F3FB", 4)]           // the second modifier is stray
    [InlineData("\U0001F44D\u0300\U0001F3FD", 4)]               // a mark in between breaks it
    [InlineData("\U0001F3FD\U0001F3FB", 4)]
    [InlineData("\U0001F469\U0001F3FD\u200D\U0001F4BB", 2)]    // toned ZWJ sequence stays one
    // GB9c as Unicode 18 has it: Linker InCB=Extend* x Consonant. .NET breaks after the virama.
    [InlineData("\u0915\u094D\u0937\u093F", 2)]                 // kssi: one cluster
    [InlineData("\u0915\u094D\u0937\u094D\u092E", 2)]          // a chain of conjuncts
    [InlineData("a\u094D\u0915", 2)]                              // no consonant needed before
    [InlineData("\u0915\u094D\u200D\u0937", 2)]                 // ZWJ is InCB=Extend
    [InlineData("\u0915\u094D\u0300\u0937", 2)]                 // so is a combining mark
    [InlineData("\u0915\u094D\u200C\u0937", 2)]                 // ZWNJ is not: two clusters, 1 + 1
    [InlineData("\u0915\u094D\U0001F3FB\u0937", 4)]             // nor a modifier: 1 + 2 + 1
    [InlineData("\u0915\u094Da", 2)]                              // only a consonant joins
    [InlineData("\u0995\u09CD\u09B7", 2)]                        // bengali
    [InlineData("\u1000\u1039\u1000", 2)]                        // myanmar
    [InlineData("a\u1CF5\u0915", 3)]                              // a Linker that is GCB=Other
    // Mixed with ASCII on either side, including an ASCII base a mark attaches to.
    [InlineData("ab\U0001F44D\U0001F3FDcd", 6)]
    [InlineData("#\uFE0F\u20E3!", 3)]
    public void VisualWidth_MeasuresGraphemeClusters(string text, int expected)
    {
        Assert.Equal(expected, TextUtils.VisualWidth(text));
        Assert.Equal(expected, TextUtils.VisualWidth(text.AsSpan()));
    }

    [Fact]
    public void TruncateToWidth_KeepsOrDropsAWholeCluster()
    {
        const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        Assert.Equal(Family, TextUtils.TruncateToWidth(Family + "xyz", 2));
        Assert.Equal(Family + "x", TextUtils.TruncateToWidth(Family + "xyz", 3));
        Assert.Equal("", TextUtils.TruncateToWidth("\U0001F44D\U0001F3FDx", 1));
        Assert.Equal("e\u0301", TextUtils.TruncateToWidth("e\u0301x", 1));
    }

    [Fact]
    public void FitToWidth_TreatsAClusterAsOneGlyph()
    {
        const string Flag = "\U0001F1EF\U0001F1F5";
        Assert.Equal(Flag + " ", TextUtils.FitToWidth(Flag, 3));
        Assert.Equal("a ", TextUtils.FitToWidth("a" + Flag, 2)); // overflows by one: a blank
        Assert.Equal("\U0001F44D\U0001F3FD ", TextUtils.FitToWidth("\U0001F44D\U0001F3FD", 3));
    }

    [Fact]
    public void A_conjunct_is_never_split_by_truncation_or_wrapping()
    {
        const string Kssi = "\u0915\u094D\u0937\u093F";
        Assert.Equal("", TextUtils.TruncateToWidth(Kssi + "x", 1));
        Assert.Equal(Kssi, TextUtils.TruncateToWidth(Kssi + "x", 2));
        Assert.Equal([Kssi, Kssi], TextUtils.WrapToWidth(Kssi + Kssi, 2));
    }

    [Fact]
    public void A_stray_modifier_is_a_glyph_of_its_own_to_truncation()
    {
        Assert.Equal("a", TextUtils.TruncateToWidth("a\U0001F3FD", 2));
        Assert.Equal("a\U0001F3FD", TextUtils.TruncateToWidth("a\U0001F3FD", 3));
    }

    [Fact]
    public void WrapToWidth_NeverSplitsACluster()
    {
        const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        Assert.Equal([Family, Family], TextUtils.WrapToWidth(Family + Family, 2));
        Assert.Equal(["\U0001F44D\U0001F3FD", "x"], TextUtils.WrapToWidth("\U0001F44D\U0001F3FDx", 2));
    }

    [Fact]
    public void SingleCharClusterShortcut_AgreesWithDotNetForEveryBmpChar()
    {
        // The shortcut skips StringInfo when the break is certain, which takes both sides:
        // an Other char followed by Extend, ZWJ or a SpacingMark is still one cluster with
        // it (GB9, GB9a). So every BMP char is checked after one of each
        // Grapheme_Cluster_Break class, and before one of each, astral ones included.
        string[] before = ["a", "\u65E5", "\u0301", "\u200D", "\u0903", "\u1100", "\u1161", "\u11A8",
                           "\uAC00", "\uAC01", "\u231A", "\u00A9", "\u0E01", "\u0915", "\u0600", "\u0D4E", "\r", "\u2500"];
        string[] after  = ["", "a", " ", "\u65E5", "\u2500", "\u00E9", "\u0301", "\u200D", "\u0903", "\uFE0F",
                           "\u0E33", "\u1100", "\u1161", "\u11A8", "\uAC00", "\n",
                           "\U0001F3FD", "\U0001F1EF", "\U0001F600", "\U000E0067", "\U000110BD"];
        var failures = new List<string>();

        for (int c = 0; c <= 0xFFFF; c++)
        {
            if (char.IsSurrogate((char)c)) continue;
            string ch = ((char)c).ToString();
            foreach (var b in before) Check(b + ch, failures);
            foreach (var a in after)  Check(ch + a, failures);
        }
        Assert.True(failures.Count == 0, string.Join(", ", failures.Take(20)));

        static void Check(string text, List<string> failures)
        {
            if (TextUtils.IsSingleCharCluster(text) && System.Globalization.StringInfo.GetNextTextElementLength(text) != 1)
                failures.Add(string.Join(" ", text.Select(x => $"U+{(int)x:X4}")));
        }
    }
}
