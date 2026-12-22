using ConsoleForge.Core;

namespace ConsoleForge.Gallery;

/// <summary>
/// The Gallery's key bindings with their help text. The keys each state handles and the
/// help bar it shows are both read from these, so the two cannot drift apart.
/// </summary>
static class GalleryKeys
{
    public static readonly KeyBinding Up     = new("↑", "up", KeyPattern.Of(ConsoleKey.UpArrow));
    public static readonly KeyBinding Down   = new("↓", "down", KeyPattern.Of(ConsoleKey.DownArrow));
    public static readonly KeyBinding Select = new("enter", "select", KeyPattern.Of(ConsoleKey.Enter));
    public static readonly KeyBinding Toggle = new("space/enter", "toggle", KeyPattern.Of(ConsoleKey.Spacebar), KeyPattern.Of(ConsoleKey.Enter));
    public static readonly KeyBinding Less   = new("←", "less", KeyPattern.Of(ConsoleKey.LeftArrow));
    public static readonly KeyBinding More   = new("→", "more", KeyPattern.Of(ConsoleKey.RightArrow));
    public static readonly KeyBinding PreviousTab = new("←", "previous tab", KeyPattern.Of(ConsoleKey.LeftArrow));
    public static readonly KeyBinding NextTab     = new("→", "next tab", KeyPattern.Of(ConsoleKey.RightArrow));
    public static readonly KeyBinding PreviousButton = new("←", "previous button", KeyPattern.Of(ConsoleKey.LeftArrow));
    public static readonly KeyBinding NextButton     = new("→", "next button", KeyPattern.Of(ConsoleKey.RightArrow));
    public static readonly KeyBinding PreviousJustify = new("←", "previous justify", KeyPattern.Of(ConsoleKey.LeftArrow));
    public static readonly KeyBinding NextJustify     = new("→", "next justify", KeyPattern.Of(ConsoleKey.RightArrow));

    public static readonly KeyBinding PreviousColumn = new("←", "column left", KeyPattern.Of(ConsoleKey.LeftArrow));
    public static readonly KeyBinding NextColumn     = new("→", "column right", KeyPattern.Of(ConsoleKey.RightArrow));
    public static readonly KeyBinding FirstColumn    = new("home", "first column", KeyPattern.Of(ConsoleKey.Home));
    public static readonly KeyBinding LastColumn     = new("end", "last column", KeyPattern.Of(ConsoleKey.End));

    public static readonly KeyBinding OpenModal  = new("enter", "open modal", KeyPattern.Of(ConsoleKey.Enter));
    public static readonly KeyBinding Confirm    = new("y", "yes", KeyPattern.Of(ConsoleKey.Y));
    public static readonly KeyBinding Cancel     = new("n", "no", KeyPattern.Of(ConsoleKey.N));
    public static readonly KeyBinding CloseModal = new("esc", "close", KeyPattern.Of(ConsoleKey.Escape));

    public static readonly KeyBinding FocusContent = new("tab", "focus content", KeyPattern.Of(ConsoleKey.Tab));
    public static readonly KeyBinding FocusSidebar = new("tab", "focus sidebar", KeyPattern.Of(ConsoleKey.Tab));
    public static readonly KeyBinding Palette = new("ctrl+p", "commands", KeyPattern.WithCtrl(ConsoleKey.P));
    public static readonly KeyBinding Theme = new("t", "theme", KeyPattern.Plain(ConsoleKey.T));
    public static readonly KeyBinding Quit  = new("q/esc", "quit", KeyPattern.Plain(ConsoleKey.Q), KeyPattern.Of(ConsoleKey.Escape));

    // Help only: things the help bar should mention that are not a key a KeyMap matches.
    public static readonly KeyBinding Wheel = new("wheel", "scroll");
    public static readonly KeyBinding Type  = new("keys", "type");
    public static readonly KeyBinding Vim   = new("f2", "vim keys");
    public static readonly KeyBinding TreeMove = new("↑/↓", "move");
    public static readonly KeyBinding TreeOpen = new("←/→", "close/open");
    public static readonly KeyBinding Press = new("enter/space", "press");
}
