namespace ConsoleForge.Core;

/// <summary>The mode a <see cref="VimState"/> is in, which decides what the next key means.</summary>
public enum VimMode
{
    /// <summary>Keys are commands: motions, operators, <c>p</c>, <c>u</c> and the rest.</summary>
    Normal,
    /// <summary>Keys go to <see cref="TextAreaState.HandleKey"/>, as in a plain text area. Esc leaves.</summary>
    Insert,
    /// <summary>Characterwise selection (<c>v</c>): motions extend it, an operator acts on it.</summary>
    Visual,
    /// <summary>Linewise selection (<c>V</c>): whole lines from the anchor's to the cursor's.</summary>
    VisualLine,
    /// <summary>Typing an ex command after <c>:</c>; Enter runs it, Esc cancels.</summary>
    CommandLine,
    /// <summary>Typing a search pattern after <c>/</c> or <c>?</c>; Enter runs it, Esc cancels.</summary>
    Search,
}

/// <summary>
/// What a register holds: the text, and whether it was taken a line at a time. Lines are joined
/// with a line feed and there is no trailing one, so a linewise register of two lines is
/// <c>"a\nb"</c> and pastes as two whole lines.
/// </summary>
/// <param name="Text">The text, lines separated by a line feed.</param>
/// <param name="Linewise">True when it came from <c>dd</c>, <c>yy</c>, <c>V</c> and the like; <c>p</c> then puts whole lines below the cursor line.</param>
public sealed record VimRegister(string Text, bool Linewise = false)
{
    /// <summary>An empty register: <c>p</c> does nothing.</summary>
    public static VimRegister Empty { get; } = new("");

    /// <summary>
    /// The text as it belongs on the system clipboard: a linewise register ends in a line feed,
    /// as Vim's does, so a line pasted elsewhere starts on its own line.
    /// </summary>
    public string ClipboardText => Linewise ? Text + "\n" : Text;
}

/// <summary>The commands <see cref="VimState"/> recognises after <c>:</c>; anything else is <see cref="Unknown"/>.</summary>
public enum VimExKind
{
    /// <summary>Not one of the built-in names: the app defines what it means, from <see cref="VimExCommand.Name"/> and <see cref="VimExCommand.Args"/>.</summary>
    Unknown,
    /// <summary><c>:w</c>, <c>:write</c>: save. <see cref="VimExCommand.Args"/> is the file name, if one was given.</summary>
    Write,
    /// <summary><c>:q</c>, <c>:quit</c>: leave. <see cref="VimExCommand.Force"/> for <c>:q!</c>, which means discard changes.</summary>
    Quit,
    /// <summary><c>:wq</c>, <c>:x</c>, <c>:exit</c>, <c>:xit</c>: save, then leave.</summary>
    WriteQuit,
}

/// <summary>
/// An ex command the user ran with Enter on the <c>:</c> line. <see cref="VimState"/> only parses
/// it; saving and quitting are the app's, because it owns the file and the program. A line
/// number (<c>:42</c>, <c>:$</c>) is not reported: the state handles it by moving the cursor.
/// </summary>
/// <param name="Kind">Which built-in command it is, or <see cref="VimExKind.Unknown"/>.</param>
/// <param name="Name">The command word as typed, without a trailing <c>!</c>: <c>w</c>, <c>wq</c>, <c>set</c>.</param>
/// <param name="Args">Everything after the name, trimmed; empty when there is none.</param>
/// <param name="Force">True when the name ended in <c>!</c>.</param>
/// <param name="Text">The whole line as typed, without the colon, for an app that wants to parse it itself.</param>
public sealed record VimExCommand(VimExKind Kind, string Name, string Args, bool Force, string Text)
{
    /// <summary>Parse the text typed after the colon; null when it is blank.</summary>
    /// <param name="line">The command line, without the leading colon.</param>
    public static VimExCommand? Parse(string line)
    {
        var text = line.Trim();
        if (text.Length == 0) return null;

        int end = 0;
        while (end < text.Length && char.IsLetter(text[end])) end++;
        if (end == 0) end = 1; // a symbol command such as :! or :&

        string name = text[..end];
        bool force = end < text.Length && text[end] == '!';
        string args = text[(force ? end + 1 : end)..].Trim();

        var kind = name switch
        {
            "w" or "write" => VimExKind.Write,
            "q" or "quit" => VimExKind.Quit,
            "wq" or "x" or "xit" or "exit" => VimExKind.WriteQuit,
            _ => VimExKind.Unknown,
        };
        return new VimExCommand(kind, name, args, force, text);
    }
}

/// <summary>
/// What <see cref="VimState.HandleKey"/> hands back. The state is the only part every caller
/// needs; the other two are things the app has to <i>do</i>, which a reducer cannot.
/// </summary>
/// <param name="State">The next state. The same instance when the key changed nothing.</param>
/// <param name="Cmd">
/// A <see cref="ConsoleForge.Core.Cmd.SetClipboard"/> for text just yanked or deleted, when
/// <see cref="VimState.SyncClipboard"/> is on; otherwise null. Return it from <c>Update</c>.
/// </param>
/// <param name="Ex">The ex command to carry out when Enter ended a <c>:</c> line; null otherwise.</param>
public readonly record struct VimResult(VimState State, ICmd? Cmd = null, VimExCommand? Ex = null);
