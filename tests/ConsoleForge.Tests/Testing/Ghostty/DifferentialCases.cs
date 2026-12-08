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
            // wide-at-edge puts a wide glyph in the last two of ten columns.
            int width = name == "wide-at-edge" ? 10 : 30;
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
