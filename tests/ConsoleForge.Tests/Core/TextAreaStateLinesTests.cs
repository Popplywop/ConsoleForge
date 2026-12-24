using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using ConsoleForge.Core;
using FsCheck;
using FsCheck.Fluent;

namespace ConsoleForge.Tests.Core;

/// <summary>
/// The line list behind <see cref="TextAreaState"/>: it is checked once when a caller hands it over and shared
/// between states until an edit, so these pin that nothing gets in unchecked and that no state disturbs another.
/// </summary>
public class TextAreaStateLinesTests
{
    private static KeyMsg Key(ConsoleKey key, bool ctrl = false, bool shift = false) => new(key, null, Shift: shift, Ctrl: ctrl);
    private static KeyMsg Char(char c) => new(ConsoleKey.NoName, c);

    /// <summary>The same lines in each kind of list a caller may pass.</summary>
    private static IReadOnlyList<string> As(string kind, params string[] lines) => kind switch
    {
        "array" => lines,
        "list" => lines.ToList(),
        "immutable" => lines.ToImmutableArray(),
        _ => new ReadOnlyCollection<string>(lines),
    };

    // ── Null entries ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("array")]
    [InlineData("list")]
    [InlineData("immutable")]
    [InlineData("wrapped")]
    public void NullEntries_BecomeEmptyLines_ThroughEveryWayIn(string kind)
    {
        // The nulls are what a caller without nullable checks can pass, hence the operators.
        var lines = As(kind, "ab", null!, "cd", null!);
        string[] expected = ["ab", "", "cd", ""];

        Assert.Equal(expected, new TextAreaState(lines).Lines);
        Assert.Equal(expected, (new TextAreaState(["x"]) with { Lines = lines }).Lines);
        Assert.Equal(expected, new TextAreaState { Lines = lines, CursorRow = 1 }.Lines);
        Assert.Equal(expected, new TextAreaState { CursorRow = 1, Lines = lines }.Lines);
        Assert.Equal(["x", .. expected], new TextAreaState(["x", "y"]).ReplaceLines(1, 1, lines).Lines);

        // And every key works on what came of them.
        var s = new TextAreaState(lines);
        for (int i = 0; i < 3; i++) s = s.HandleKey(Key(ConsoleKey.DownArrow)).HandleKey(Char('x'));
        Assert.Equal(["ab", "x", "cxd", "x"], s.Lines);
    }

    // ── Sharing ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("array")]
    [InlineData("list")]
    public void ChangingTheListPassedIn_DoesNotReachAnEditedState_OrItsHistory(string kind)
    {
        var mine = (IList<string>)As(kind, "one", "two", "three");
        var s = new TextAreaState((IReadOnlyList<string>)mine, 1, 3).HandleKey(Key(ConsoleKey.LeftArrow)).HandleKey(Char('x'));

        mine[0] = "changed";
        mine[1] = "changed";
        Assert.Equal(["one", "twxo", "three"], s.Lines);
        Assert.Equal(["one", "two", "three"], s.Undo().Lines);
        Assert.Equal(["one", "twxo", "three"], s.Undo().Redo().Lines);
    }

    [Theory]
    [InlineData(ConsoleKey.LeftArrow)]
    [InlineData(ConsoleKey.RightArrow)]
    [InlineData(ConsoleKey.Home)]
    [InlineData(ConsoleKey.End)]
    public void AListRefilledFromTheState_AfterAMoveAlongTheLine_KeepsItsText(ConsoleKey key)
    {
        var mine = new List<string> { "abc", "def" };
        var s = new TextAreaState(mine, 0, 1).HandleKey(new KeyMsg(key, null));

        mine.Clear();
        mine.AddRange(s.Lines);

        Assert.Equal(["abc", "def"], mine);
        Assert.Equal("abc", s.CurrentLine);
    }

    [Fact]
    public void UndoAndRedo_LeaveTheRecordedStepAlone()
    {
        // The step's lines go back into a document whose ends are joined with what is around them; doing that
        // in the step itself would show the second time round.
        var s = new TextAreaState(["ab"], 0, 1).Insert("1\n2\n3");
        for (int i = 0; i < 3; i++)
        {
            s = s.Undo();
            Assert.Equal(["ab"], s.Lines);
            s = s.Redo();
            Assert.Equal(["a1", "2", "3b"], s.Lines);
        }
    }

    [Fact]
    public void MovingThereAndBack_IsEqualToTheStart()
    {
        // Equality compares the lines by reference, which holds now that moving along a line does not copy them:
        // only the first such move does, taking the text out of the app's own list.
        var s = new TextAreaState(["one", "two"], 0, 0).HandleKey(Key(ConsoleKey.RightArrow));
        Assert.Equal(s, s.HandleKey(Key(ConsoleKey.RightArrow)).HandleKey(Key(ConsoleKey.LeftArrow)));
        Assert.Equal(s, s.HandleKey(Key(ConsoleKey.DownArrow)).HandleKey(Key(ConsoleKey.UpArrow)));
    }

    [Theory]
    [InlineData(ConsoleKey.LeftArrow, ConsoleKey.RightArrow)]
    [InlineData(ConsoleKey.UpArrow, ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.Home, ConsoleKey.End)]
    public void MovingAwayAndBack_EndsATypingRun(ConsoleKey away, ConsoleKey back)
    {
        var s = new TextAreaState(["b", ""], 1, 0).HandleKey(Char('a'));
        var returned = s.HandleKey(Key(away)).HandleKey(Key(back));
        Assert.Equal((s.CursorRow, s.CursorCol), (returned.CursorRow, returned.CursorCol));

        Assert.Equal(1, s.HandleKey(Char('c')).UndoDepth);
        var typed = returned.HandleKey(Char('c'));
        Assert.Equal(2, typed.UndoDepth);
        Assert.Equal("a", typed.Undo().Lines[1]);
    }

    [Fact]
    public void AMoveThatEndsWhereItBegan_ReturnsTheSameInstance()
    {
        // A space with a combining accent is one cluster. The word jump lands between the two and is put back
        // to where it started, so nothing happened and the state says so.
        var s = new TextAreaState([" ́a"], 0, 0);
        Assert.Same(s, s.HandleKey(Key(ConsoleKey.RightArrow, ctrl: true)));
    }

    [Fact]
    public void ANegativeMaxLines_IsUnlimitedAfterAKey()
    {
        var s = new TextAreaState(["a"]) with { MaxLines = -1 };
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.RightArrow)).MaxLines);
        Assert.Equal(0, s.HandleKey(Key(ConsoleKey.Enter)).MaxLines);
    }

    // ── Against a reference model ─────────────────────────────────────────────

    /// <summary>
    /// The same editor written the obvious way: one string with line feeds in it, and positions that are
    /// indexes into it. Slow and short, and sharing no code with the reducer.
    /// </summary>
    private sealed record Flat(string Text, int Cursor, int? Anchor)
    {
        private int LineStart => Cursor == 0 ? 0 : Text.LastIndexOf('\n', Cursor - 1) + 1;
        private int LineEnd => Text.IndexOf('\n', Cursor) is var i && i < 0 ? Text.Length : i;

        /// <summary>Every place a cursor may be: the starts of the grapheme clusters, and the end.</summary>
        private static IEnumerable<int> Stops(string text) => StringInfo.ParseCombiningCharacters(text).Append(text.Length);

        private static Flat At(string text, int cursor, int? anchor = null)
        {
            cursor = Stops(text).Last(i => i <= cursor);
            return new Flat(text, cursor, anchor == cursor ? null : anchor);
        }

        private Flat Cut(int from, int to) => from == to ? this : At(Text[..from] + Text[to..], from);

        /// <summary>
        /// Type over the selection: the text goes exactly where that was, and the cursor after it. An accent
        /// that stood after the selection joins what was typed, and then the cursor goes past the accent too.
        /// </summary>
        private Flat Replace(string with)
        {
            int from = Math.Min(Cursor, Anchor ?? Cursor), to = Math.Max(Cursor, Anchor ?? Cursor);
            string text = Text[..from] + with + Text[to..];
            return new Flat(text, Stops(text).First(i => i >= from + with.Length), null);
        }

        private int WordLeft()
        {
            int p = Cursor;
            while (p > LineStart && char.IsWhiteSpace(Text[p - 1])) p--;
            while (p > LineStart && !char.IsWhiteSpace(Text[p - 1])) p--;
            return p;
        }

        private int WordRight()
        {
            int p = Cursor;
            while (p < LineEnd && !char.IsWhiteSpace(Text[p])) p++;
            while (p < LineEnd && char.IsWhiteSpace(Text[p])) p++;
            return p;
        }

        private int Left => Stops(Text).LastOrDefault(i => i < Cursor);
        private int Right => Stops(Text).FirstOrDefault(i => i > Cursor, Text.Length);

        private int Vertical(int rows)
        {
            var lines = Text.Split('\n');
            int row = Text[..Cursor].Count(c => c == '\n'), to = row + rows;
            if (to < 0 || to >= lines.Length) return Cursor;
            return lines.Take(to).Sum(l => l.Length + 1) + Math.Min(Cursor - LineStart, lines[to].Length);
        }

        internal Flat Press(KeyMsg key, int maxLines)
        {
            int? target = (key.Key, key.Ctrl) switch
            {
                (ConsoleKey.LeftArrow, true) => WordLeft(),
                (ConsoleKey.RightArrow, true) => WordRight(),
                (ConsoleKey.LeftArrow, _) => Left,
                (ConsoleKey.RightArrow, _) => Right,
                (ConsoleKey.UpArrow, _) => Vertical(-1),
                (ConsoleKey.DownArrow, _) => Vertical(1),
                (ConsoleKey.Home, _) or (ConsoleKey.A, true) => LineStart,
                (ConsoleKey.End, _) or (ConsoleKey.E, true) => LineEnd,
                _ => null,
            };
            if (target is int t) return At(Text, t, key.Shift ? Anchor ?? Cursor : null);

            int from = Math.Min(Cursor, Anchor ?? Cursor), to = Math.Max(Cursor, Anchor ?? Cursor);
            if (key.Key == ConsoleKey.Enter)
            {
                int left = (Text[..from] + Text[to..]).Count(c => c == '\n') + 1;
                return maxLines > 0 && left >= maxLines ? this : Replace("\n");
            }
            if (key.Character is char c) return Replace(c.ToString());

            bool selected = Anchor is not null;
            return (key.Key, key.Ctrl) switch
            {
                (ConsoleKey.U, true) => Cut(LineStart, Cursor),
                (ConsoleKey.K, true) => Cut(Cursor, LineEnd),
                (ConsoleKey.Backspace or ConsoleKey.Delete or ConsoleKey.W, _) when selected => Cut(from, to),
                (ConsoleKey.W, true) => Cut(WordLeft(), Cursor),
                (ConsoleKey.Backspace, true) when Cursor > LineStart => Cut(WordLeft(), Cursor),
                (ConsoleKey.Delete, true) when Cursor < LineEnd => Cut(Cursor, WordRight()),
                (ConsoleKey.Backspace, _) => Cut(Left, Cursor),
                (ConsoleKey.Delete, _) => Cut(Cursor, Right),
                _ => this,
            };
        }

        internal static Flat Of(TextAreaState s)
        {
            int Index((int Row, int Col) p) => s.Lines.Take(p.Row).Sum(l => l.Length + 1) + p.Col;
            return new Flat(s.Text(), Index((s.CursorRow, s.CursorCol)), s.SelectionAnchor is { } a ? Index(a) : null);
        }
    }

    private static readonly KeyMsg[] Keys =
    [
        .. from key in new[]
           {
               ConsoleKey.LeftArrow, ConsoleKey.RightArrow, ConsoleKey.UpArrow, ConsoleKey.DownArrow, ConsoleKey.Home, ConsoleKey.End,
           }
           from shift in new[] { false, true }
           select Key(key, shift: shift),
        Key(ConsoleKey.LeftArrow, ctrl: true), Key(ConsoleKey.RightArrow, ctrl: true, shift: true),
        Key(ConsoleKey.A, ctrl: true), Key(ConsoleKey.E, ctrl: true, shift: true),
        Key(ConsoleKey.Backspace), Key(ConsoleKey.Delete), Key(ConsoleKey.Enter), Key(ConsoleKey.Enter),
        Key(ConsoleKey.Backspace, ctrl: true), Key(ConsoleKey.Delete, ctrl: true),
        Key(ConsoleKey.W, ctrl: true), Key(ConsoleKey.U, ctrl: true), Key(ConsoleKey.K, ctrl: true), Key(ConsoleKey.F1),
        // The last one joins the character before it into one cluster.
        Char('a'), Char('b'), Char(' '), Char('́'),
    ];

    private static Gen<(string Kind, string[] Lines, int MaxLines, int[] Steps)> Program() =>
        from kind in Gen.Elements("array", "list", "immutable", "wrapped")
        from lines in Gen.Elements("", "ab", "ab  cd", "x\U0001F468‍\U0001F469y", "é é", " ").ListOf()
        from maxLines in Gen.Elements(0, 0, 4)
        from steps in Gen.Choose(0, Keys.Length - 1).ListOf()
        select (kind, lines.ToArray(), maxLines, steps.ToArray());

    [Fact]
    public void RandomKeys_DoWhatThePlainStringModelDoes_AndDisturbNoEarlierState()
    {
        Prop.ForAll(Arb.From(Program()), p =>
        {
            var s = new TextAreaState(As(p.Kind, p.Lines), maxLines: p.MaxLines);
            var expected = Flat.Of(s);
            var earlier = new List<(TextAreaState State, string Text)>();
            foreach (int step in p.Steps)
            {
                earlier.Add((s, s.Text()));
                var next = s.HandleKey(Keys[step]);
                expected = expected.Press(Keys[step], p.MaxLines);
                Assert.Equal(expected, Flat.Of(next));

                // A key that changed no text hands on the same list, and one that changed nothing the same state.
                // Typing "a" over a selected "a" is an edit all the same.
                bool replaces = s.HasSelection && (Keys[step].Character is not null || Keys[step].Key == ConsoleKey.Enter);
                // The list the document came in is the exception: the first move along a line copies it.
                if (!replaces && next.Text() == s.Text() && s.Lines is OwnLines) Assert.Same(s.Lines, next.Lines);
                if (Flat.Of(next) == Flat.Of(s)) Assert.Same(s, next);
                s = next;
            }
            Assert.All(earlier, e => Assert.Equal(e.Text, e.State.Text()));
        }).Check(Config.QuickThrowOnFailure.WithMaxTest(500));
    }
}
