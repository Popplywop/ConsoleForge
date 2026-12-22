using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// Test scaffolding for <see cref="VimState"/>: a document and cursor written as one string
/// (<c>|</c> marks the cursor), and keys written as one string (<c>&lt;Esc&gt;</c>, <c>&lt;CR&gt;</c>,
/// <c>&lt;C-r&gt;</c>, <c>&lt;BS&gt;</c> and the arrows for the special ones).
/// </summary>
internal static class VimKit
{
    /// <summary>The document in <paramref name="marked"/>, with the cursor where the <c>|</c> is (the start when there is none).</summary>
    internal static VimState From(string marked, VimMode mode = VimMode.Normal)
    {
        var lines = marked.Split('\n');
        int row = 0, col = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int at = lines[i].IndexOf('|');
            if (at < 0) continue;
            (row, col) = (i, at);
            lines[i] = lines[i].Remove(at, 1);
            break;
        }
        return new VimState(new TextAreaState(lines, row, col)) { Mode = mode };
    }

    /// <summary>The document with a <c>|</c> in front of the cursor: what <see cref="From"/> reads back.</summary>
    internal static string Show(VimState s)
    {
        var lines = s.Text.Lines.ToArray();
        lines[s.Text.CursorRow] = lines[s.Text.CursorRow].Insert(s.Text.CursorCol, "|");
        return string.Join("\n", lines);
    }

    internal static IEnumerable<KeyMsg> Keys(string script)
    {
        for (int i = 0; i < script.Length; i++)
        {
            if (script[i] != '<' || script.IndexOf('>', i) is var end && end < 0) { yield return Char(script[i]); continue; }

            string name = script[(i + 1)..end];
            KeyMsg? special = name switch
            {
                "Esc" => new(ConsoleKey.Escape, null),
                "CR" => new(ConsoleKey.Enter, '\r'),
                "BS" => new(ConsoleKey.Backspace, null),
                "Left" => new(ConsoleKey.LeftArrow, null),
                "Right" => new(ConsoleKey.RightArrow, null),
                "Up" => new(ConsoleKey.UpArrow, null),
                "Down" => new(ConsoleKey.DownArrow, null),
                "Home" => new(ConsoleKey.Home, null),
                "End" => new(ConsoleKey.End, null),
                "Del" => new(ConsoleKey.Delete, null),
                "C-r" => new(ConsoleKey.R, null, Ctrl: true),
                "C-z" => new(ConsoleKey.Z, null, Ctrl: true),
                "Tab" => new(ConsoleKey.Tab, '\t'),
                "C-d" => new(ConsoleKey.D, null, Ctrl: true),
                "C-u" => new(ConsoleKey.U, null, Ctrl: true),
                "C-f" => new(ConsoleKey.F, null, Ctrl: true),
                "C-b" => new(ConsoleKey.B, null, Ctrl: true),
                "C-e" => new(ConsoleKey.E, null, Ctrl: true),
                "C-y" => new(ConsoleKey.Y, null, Ctrl: true),
                _ => null,
            };
            if (special is null) { yield return Char('<'); continue; }
            yield return special;
            i = end;
        }
    }

    internal static KeyMsg Char(char c) => new(ConsoleKey.NoName, c);

    /// <summary>Feed <paramref name="script"/> to <paramref name="s"/>, key by key.</summary>
    internal static VimState Run(this VimState s, string script) => s.RunAll(script).State;

    /// <summary>As <see cref="Run"/>, keeping the last clipboard command and ex command any key produced.</summary>
    internal static (VimState State, List<ICmd> Cmds, List<VimExCommand> Ex) RunAll(this VimState s, string script)
    {
        var cmds = new List<ICmd>();
        var ex = new List<VimExCommand>();
        foreach (var key in Keys(script))
        {
            var r = s.HandleKey(key);
            s = r.State;
            if (r.Cmd is not null) cmds.Add(r.Cmd);
            if (r.Ex is not null) ex.Add(r.Ex);
        }
        return (s, cmds, ex);
    }

    /// <summary>Start from <paramref name="before"/>, press <paramref name="keys"/>, and expect <paramref name="after"/>, both with the cursor marked.</summary>
    internal static void Check(string before, string keys, string after, VimMode mode = VimMode.Normal)
    {
        var s = From(before).Run(keys);
        Assert.Equal(after, Show(s));
        Assert.Equal(mode, s.Mode);
    }
}
