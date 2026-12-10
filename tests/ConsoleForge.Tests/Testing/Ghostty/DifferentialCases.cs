using ConsoleForge.Core;
using ConsoleForge.Gallery;
using ConsoleForge.Layout;
using ConsoleForge.Styling;
using ConsoleForge.Terminal;
using ConsoleForge.Widgets;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// One scenario driven identically into <see cref="VirtualTerminal"/> and
/// <see cref="GhosttyTerminal"/>. <see cref="Id"/> names it in test output and in
/// <see cref="DifferentialExpectations"/>.
/// </summary>
internal sealed record DifferentialCase(string Id, int Width, int Height, Action<ITerminal> Drive);

/// <summary>The scenarios: every Gallery page, a width corpus, and terminal lifecycle calls.</summary>
internal static class DifferentialCases
{
    /// <summary>Text whose column count is where terminals and width tables disagree.</summary>
    public static readonly IReadOnlyList<(string Name, string Text)> WidthCorpus =
    [
        ("ascii", "plain ascii text"),
        ("cjk", "日本語テキスト end"),
        ("fullwidth", "ＡＢＣ fullwidth"),
        ("emoji", "😀 grin 🎬 film"),
        ("vs16", "❤️ heart ☀️ sun"),
        ("vs15", "☀︎ text sun"),
        ("zwj", "👨‍👩‍👧 family"),
        ("skin-tone", "👍🏽 thumbs"),
        ("flag", "🇯🇵 flag"),
        ("lone-indicator", "\U0001F1EF lone"),
        ("three-indicators", "\U0001F1EF\U0001F1F5\U0001F1FA three"),
        ("tag-flag", "\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F scotland"),
        ("keycap-vs16", "1\uFE0F\u20E3 keycap"),
        ("keycap-no-vs", "1\u20E3 keycap"),
        ("technologist", "\U0001F469\u200D\U0001F4BB tech"),
        ("rainbow-flag", "\U0001F3F3\uFE0F\u200D\U0001F308 rainbow"),
        ("zwj-letters", "a\u200Db letters"),
        ("devanagari", "\u0915\u093F devanagari"),
        ("devanagari-conjunct", "\u0915\u094D\u0937\u093F conjunct"),
        ("thai", "\u0E01\u0E33 thai"),
        ("thai-two-marks", "\u0E01\u0E33\u0E33 thai"),
        ("hangul-jamo", "\u1100\u1161\u11A8 jamo"),
        ("hangul-syllable", "\uAC01 syllable"),
        ("lone-modifier", "\U0001F3FD modifier"),
        ("tamil", "\u0BA8\u0BBF tamil"),
        ("arabic", "\u0644\u0627 arabic"),
        ("modifier-on-narrow", "\u261D\U0001F3FD point"),
        ("heart-on-fire", "\u2764\u200D\U0001F525 fire"),
        ("watch-vs15", "\u231A\uFE0E text watch"),
        ("letter-vs16", "a\uFE0F letter"),
        ("accent-vs16", "\u00E9\uFE0F accent"),
        ("heart-vs15-vs16", "\u2764\uFE0E\uFE0F heart"),
        ("heart-on-fire-vs16", "\u2764\uFE0F\u200D\U0001F525 fire"),
        ("devanagari-two-marks", "\u0915\u093F\u093E marks"),
        // GB9c, Unicode 18: Linker InCB=Extend* x Consonant, which .NET's StringInfo lacks.
        ("devanagari-conjunct-chain", "\u0915\u094D\u0937\u094D\u092E chain"),
        ("lone-virama-consonant", "\u094D\u0915 virama"),
        ("letter-virama-consonant", "a\u094D\u0915 letter"),
        ("virama-zwj-consonant", "\u0915\u094D\u200D\u0937 zwj"),
        ("virama-zwnj-consonant", "\u0915\u094D\u200C\u0937 zwnj"),
        ("virama-mark-consonant", "\u0915\u094D\u0300\u0937 mark"),
        ("virama-modifier-consonant", "\u0915\u094D\U0001F3FB\u0937 tone"),
        ("virama-then-letter", "\u0915\u094Da letter"),
        ("bengali-conjunct", "\u0995\u09CD\u09B7 bengali"),
        ("myanmar-conjunct", "\u1000\u1039\u1000 myanmar"),
        ("vedic-linker", "a\u1CF5\u0915 vedic"),
        ("emoji-virama-consonant", "\U0001F44D\U0001F3FB\u094D\u0915 mix"),
        // Emoji modifiers join only an Emoji_Modifier_Base (uucode's UTS #51 tailoring).
        ("modifier-on-letter", "a\U0001F3FD letter"),
        ("modifier-on-indicator", "\U0001F1EF\U0001F3FD flag"),
        ("modifier-on-pictograph", "\U0001F600\U0001F3FD grin"),
        ("modifier-after-mark", "\U0001F44D\u0300\U0001F3FD mark"),
        ("two-modifiers", "\U0001F44D\U0001F3FD\U0001F3FB two"),
        ("modifier-pair", "\U0001F3FD\U0001F3FB pair"),
        ("modifier-zwj-family", "\U0001F469\U0001F3FD\u200D\U0001F4BB tech"),
        ("cluster-at-edge", "1234567\U0001F44D\U0001F3FD"),
        ("combining", "é accent"),
        ("precomposed", "é accent"),
        ("box-drawing", "┌─┬─┐│╭╮╰╯═║"),
        ("nerd-font-pua", "   nerd"),
        ("ambiguous", "─ · × § ± ° ½ ①"),
        ("wide-at-edge", "12345678界"),
    ];

    public static IReadOnlyList<DifferentialCase> All { get; } = Build();

    public static DifferentialCase Get(string id) => All.Single(c => c.Id == id);

    private static List<DifferentialCase> Build()
    {
        var cases = new List<DifferentialCase>();
        foreach (var page in Enum.GetValues<Page>())
            cases.Add(new($"gallery/{page}", 100, 30, t => Render(t, Gallery(page))));

        foreach (var (name, text) in WidthCorpus)
        {
            // wide-at-edge puts a wide glyph in the last two of ten columns;
            // cluster-at-edge puts a wide cluster across the last column of eight.
            int width = name switch { "wide-at-edge" => 10, "cluster-at-edge" => 8, _ => 30 };
            cases.Add(new($"width/{name}", width, 3, t => Render(t, new TextBlock(text))));
        }

        cases.Add(new("lifecycle/alternate-screen", 40, 6, t =>
        {
            t.Write("shell prompt $ ");
            t.Flush();
            t.EnterAlternateScreen();
            Render(t, new BorderBox("App", new TextBlock("inside")));
            t.ExitAlternateScreen();
        }));
        cases.Add(new("lifecycle/title", 40, 3, t => t.SetTitle("ConsoleForge ✓")));
        cases.Add(new("lifecycle/cursor", 40, 6, t =>
        {
            t.SetCursorPosition(7, 3);
            t.SetCursorVisible(false);
        }));
        cases.Add(new("lifecycle/mouse-and-paste", 40, 3, t =>
        {
            t.EnableMouse();
            t.EnableBracketedPaste();
        }));
        cases.Add(new("lifecycle/mouse-all-motion-then-off", 40, 3, t =>
        {
            t.EnableMouse(MouseMode.AllMotion);
            t.DisableMouse();
        }));
        cases.Add(new("lifecycle/styles", 60, 4, t => Render(t, new Container(Axis.Vertical, [
            new TextBlock("bold italic", style: Style.Default.Bold().Italic()),
            new TextBlock("under strike faint", style: Style.Default.Underline().Strikethrough().Faint()),
            new TextBlock("reverse blink", style: Style.Default.Reverse().Blink()),
            new TextBlock("colors", style: Style.Default.Foreground(Color.Red).Background(Color.FromHex("#203040"))),
        ]))));
        return cases;
    }

    private static GalleryModel Gallery(Page page) => GalleryModel.Initial() with { ActivePage = page };

    private static void Render(ITerminal terminal, IModel model) =>
        new Renderer().RenderIfDirty(model, terminal.Width, terminal.Height, Theme.Dark, ColorProfile.TrueColor, terminal);

    private static void Render(ITerminal terminal, IWidget view)
    {
        var renderer = new Renderer();
        renderer.Render(view, terminal.Width, terminal.Height, Theme.Dark, ColorProfile.TrueColor);
        renderer.Flush(terminal);
    }
}
