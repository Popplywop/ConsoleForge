using ConsoleForge.Styling;

namespace ConsoleForge.Tests.Styling;

/// <summary>
/// <see cref="Style"/> packs its properties and shares and remembers parts of them. These run it beside a reference that
/// does nothing of the kind, a record with a field per property, through many random combinations: each must read, compare
/// and inherit as the reference does.
/// </summary>
public class StyleReferenceTests
{
    /// <summary>A style, one nullable field per property: null is unset.</summary>
    private sealed record Reference
    {
        public IColor? Fg { get; init; }
        public IColor? Bg { get; init; }
        public bool? Bold { get; init; }
        public bool? Italic { get; init; }
        public bool? Underlined { get; init; }
        public UnderlineStyle Underline { get; init; }
        public bool? Strike { get; init; }
        public bool? Faint { get; init; }
        public bool? Blink { get; init; }
        public bool? Reverse { get; init; }
        public string? Link { get; init; }
        public BorderSpec? Border { get; init; }
        public (bool Top, bool Right, bool Bottom, bool Left) Sides { get; init; }
        public IColor? BorderFg { get; init; }
        public IColor? BorderBg { get; init; }
        public (int, int, int, int)? Padding { get; init; }
        public (int, int, int, int)? Margin { get; init; }
        public int? Width { get; init; }
        public int? Height { get; init; }
        public HorizontalAlign? Align { get; init; }

        /// <summary>Everything unset here and set in the parent, but for padding, margin and size.</summary>
        public Reference Inherit(Reference parent) => this with
        {
            Fg = Fg ?? parent.Fg,
            Bg = Bg ?? parent.Bg,
            Bold = Bold ?? parent.Bold,
            Italic = Italic ?? parent.Italic,
            Underlined = Underlined ?? parent.Underlined,
            Underline = Underlined is null ? parent.Underline : Underline,
            Strike = Strike ?? parent.Strike,
            Faint = Faint ?? parent.Faint,
            Blink = Blink ?? parent.Blink,
            Reverse = Reverse ?? parent.Reverse,
            Link = Link ?? parent.Link,
            Border = Border ?? parent.Border,
            // An inherited border has all four sides, whichever the parent switched off.
            Sides = Border is null && parent.Border is not null ? (true, true, true, true) : Sides,
            BorderFg = BorderFg ?? parent.BorderFg,
            BorderBg = BorderBg ?? parent.BorderBg,
            Align = Align ?? parent.Align,
        };
    }

    private static readonly IColor[] Colors =
        [Color.Red, Color.Blue, Color.FromRgb(1, 2, 3), Color.Adaptive(Color.Red, Color.FromRgb(1, 2, 3))];
    private static readonly BorderSpec[] Specs = [Borders.Normal, Borders.Rounded];
    private static readonly string[] Links = ["https://a.example/", "https://b.example/"];

    // Built anew half of the time: equality is by value.
    private static IColor Pick(Random r) => r.Next(2) == 0 ? Colors[r.Next(Colors.Length)] : Color.FromRgb(1, 2, 3);

    private static (Style, Reference) Step(Style s, Reference m, Random r)
    {
        bool on = r.Next(3) > 0;
        int a = r.Next(3), b = r.Next(3), c = r.Next(3), d = r.Next(3);
        var color = Pick(r);
        var spec = Specs[a % 2];
        // A side switched on makes a border, of no particular characters when it had none.
        Reference Side((bool, bool, bool, bool) sides) => m with { Sides = sides, Border = on ? m.Border ?? default(BorderSpec) : m.Border };
        return r.Next(26) switch
        {
            0 => (s.Foreground(color), m with { Fg = color }),
            1 => (s.Background(color), m with { Bg = color }),
            2 => (s.Bold(on), m with { Bold = on }),
            3 => (s.Italic(on), m with { Italic = on }),
            4 => (s.Underline(on), m with { Underlined = on, Underline = default }),
            5 => (s.Underline((UnderlineStyle)a), m with { Underlined = true, Underline = (UnderlineStyle)a }),
            6 => (s.Strikethrough(on), m with { Strike = on }),
            7 => (s.Faint(on), m with { Faint = on }),
            8 => (s.Blink(on), m with { Blink = on }),
            9 => (s.Reverse(on), m with { Reverse = on }),
            10 => (s.Link(Links[a % 2]), m with { Link = Links[a % 2] }),
            11 => (s.Border(spec), m with { Border = spec, Sides = (true, true, true, true) }),
            12 => (s.BorderTop(on), Side(m.Sides with { Top = on })),
            13 => (s.BorderRight(on), Side(m.Sides with { Right = on })),
            14 => (s.BorderBottom(on), Side(m.Sides with { Bottom = on })),
            15 => (s.BorderLeft(on), Side(m.Sides with { Left = on })),
            16 => (s.BorderForeground(color), m with { BorderFg = color }),
            17 => (s.BorderBackground(color), m with { BorderBg = color }),
            18 => (s.Padding(a, b, c, d), m with { Padding = (a, b, c, d) }),
            19 => (s.Margin(a, b, c, d), m with { Margin = (a, b, c, d) }),
            20 => (s.Width(a), m with { Width = a }),
            21 => (s.Height(a), m with { Height = a }),
            22 => (s.Align((HorizontalAlign)a), m with { Align = (HorizontalAlign)a }),
            23 => (s.UnsetBorder(), m with { Border = null, Sides = default, BorderFg = null, BorderBg = null }),
            24 => (s.UnsetForeground().UnsetBold().UnsetLink(), m with { Fg = null, Bold = null, Link = null }),
            _ => (s.UnsetBackground().UnsetItalic().UnsetUnderline(), m with { Bg = null, Italic = null, Underlined = null, Underline = default }),
        };
    }

    private static (Style Style, Reference Model) Make(Random r, int maxSteps)
    {
        var (s, m) = (Style.Default, new Reference());
        for (int i = r.Next(maxSteps + 1); i > 0; i--) (s, m) = Step(s, m, r);
        return (s, m);
    }

    /// <summary>What can be read of a style, against the reference.</summary>
    private static void AssertReads(Reference m, Style s)
    {
        Assert.Equal((m.Fg, m.Bg, m.BorderFg), (s.Fg, s.Bg, s.BorderColor));
        Assert.Equal(m.BorderBg, s.BorderBg);
        Assert.Equal((m.Bold ?? false, m.Italic ?? false, m.Underlined ?? false, m.Strike ?? false, m.Faint ?? false, m.Blink ?? false, m.Reverse ?? false),
            (s.IsBold, s.IsItalic, s.IsUnderline, s.IsStrikethrough, s.IsFaint, s.IsBlink, s.IsReverse));
        Assert.Equal(m.Underlined == true ? m.Underline : null, s.UnderlineKind);
        Assert.Equal(m.Link, s.LinkTarget);
        Assert.Equal((m.Border is not null, m.Border ?? default), (s.HasBorder, s.BorderChars));
        Assert.Equal(m.Sides, (s.HasBorderTop, s.HasBorderRight, s.HasBorderBottom, s.HasBorderLeft));
        Assert.Equal((m.Padding is not null, m.Padding ?? default), (s.HasPadding, (s.PaddingTop, s.PaddingRight, s.PaddingBottom, s.PaddingLeft)));
        Assert.Equal((m.Margin is not null, m.Margin ?? default), (s.HasMargin, (s.MarginTop, s.MarginRight, s.MarginBottom, s.MarginLeft)));
        Assert.Equal(m == new Reference(), s.IsEmpty);

        // The size and the alignment have no read-back but what they do to a text.
        string text = m.Padding is { } p
            ? new string('\n', p.Item1) + new string(' ', p.Item4) + "ab" + new string(' ', p.Item2) + new string('\n', p.Item3) : "ab";
        var lines = text.Split('\n').ToList();
        if (m.Width is { } w)
            lines = [.. lines.Select(l => l.Length > w ? l[..w] : (m.Align ?? HorizontalAlign.Left) switch
            {
                HorizontalAlign.Right => l.PadLeft(w),
                HorizontalAlign.Center => l.PadLeft(l.Length + (w - l.Length) / 2).PadRight(w),
                _ => l.PadRight(w),
            })];
        if (m.Height is { } h) lines = [.. lines.Concat(Enumerable.Repeat("", Math.Max(0, h - lines.Count))).Take(h)];
        Assert.Equal(string.Join('\n', lines), TestHelpers.StripAnsi(s.UnsetLink().Render("ab")));
    }

    [Fact]
    public void EveryCombination_Reads_AndInherits_AsTheReferenceDoes()
    {
        var r = new Random(20261224);
        for (int i = 0; i < 20_000; i++)
        {
            var child = Make(r, 6);
            var parent = Make(r, 6);
            var other = Make(r, 4);
            AssertReads(child.Model, child.Style);

            var inherited = child.Model.Inherit(parent.Model);
            AssertReads(inherited, child.Style.Inherit(parent.Style));
            Assert.Equal((inherited.Border, inherited.BorderFg, inherited.BorderBg), child.Style.InheritBorder(parent.Style));
            // From another parent, and from the first again: what the child remembers of one must not show in the other.
            AssertReads(child.Model.Inherit(other.Model), child.Style.Inherit(other.Style));
            var again = child.Style.Inherit(parent.Style);
            AssertReads(inherited, again);

            // The result is a style like any other: it can be changed, inherit more and be inherited from.
            var (changed, changedModel) = Step(again, inherited, r);
            AssertReads(changedModel.Inherit(other.Model), changed.Inherit(other.Style));
            AssertReads(other.Model.Inherit(changedModel), other.Style.Inherit(changed));
            // And none of that shows in the styles it was made from.
            AssertReads(child.Model, child.Style);
            AssertReads(parent.Model, parent.Style);
        }
    }

    [Fact]
    public void Styles_AreEqual_ExactlyWhenTheReferencesAre()
    {
        // Few steps, so that equal ones come up, by different routes.
        var r = new Random(7);
        int equal = 0;
        for (int i = 0; i < 100_000; i++)
        {
            var a = Make(r, 2);
            var b = Make(r, 2);
            if (r.Next(4) == 0)
            {
                var parent = Make(r, 1);
                a = (a.Style.Inherit(parent.Style), a.Model.Inherit(parent.Model));
            }
            bool same = a.Model == b.Model;
            Assert.Equal(same, a.Style == b.Style);
            Assert.Equal(same, a.Style.Equals((object)b.Style));
            Assert.Equal(!same, a.Style != b.Style);
            if (!same) continue;
            Assert.Equal(a.Style.GetHashCode(), b.Style.GetHashCode());
            if (!a.Style.IsEmpty) equal++;
        }
        Assert.True(equal > 200, $"only {equal} pairs were equal and not empty");
    }

    [Fact]
    public void Inherit_AfterAChangeOfTheInheritedPart_DoesNotSeeTheOldOne()
    {
        // The parent has been inherited from, and remembers what a child takes; the changed copy must not.
        var parent = Style.Default.Border(Borders.Normal).BorderForeground(Color.Red);
        Assert.Equal(Color.Red, Style.Default.Inherit(parent).BorderColor);
        Assert.Equal(Color.Blue, Style.Default.Inherit(parent.BorderForeground(Color.Blue)).BorderColor);

        var adaptive = Style.Default.BorderForeground(Color.Adaptive(light: Color.Red, dark: Color.Blue));
        Assert.IsType<AdaptiveColor>(Style.Default.Inherit(adaptive).BorderColor);
        Assert.Equal(Color.Red, Style.Default.Inherit(adaptive.Resolve(false)).BorderColor);
    }

    [Fact]
    public void Inherit_FromSeveralThreads_NeverMixesParents()
    {
        // One child, so its memory of the last parent is fought over.
        var child = Style.Default.Border(Borders.Normal).Padding(1);
        var parents = Enumerable.Range(1, 8)
            .Select(i => Style.Default.BorderForeground(Color.FromRgb((byte)i, 0, 0)).BorderBackground(Color.FromRgb((byte)i, 0, 0))).ToArray();
        Parallel.For(0, 200_000, i =>
        {
            var parent = parents[i % parents.Length];
            var result = child.Inherit(parent);
            if (!Equals(parent.BorderColor, result.BorderColor) || !Equals(parent.BorderColor, result.BorderBg) || result.PaddingTop != 1)
                Assert.Fail($"{result.BorderColor}/{result.BorderBg} for {parent.BorderColor}");
        });
    }
}
