using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.TodoApp;

namespace ConsoleForge.Tests.Samples;

/// <summary>
/// The Todo sample, rewritten on the reducers: the same behaviour as before, with the
/// draft and selection held as state rather than as widgets.
/// </summary>
public class TodoAppTests
{
    private static TodoModel Send(TodoModel model, params IMsg[] msgs)
    {
        foreach (var msg in msgs) model = (TodoModel)model.Update(msg).Model;
        return model;
    }

    private static KeyMsg Key(ConsoleKey key, char? c = null) => new(key, c);
    private static KeyMsg Char(char c) => new(ConsoleKey.A + (char.ToUpperInvariant(c) - 'A'), c);

    [Fact]
    public void Adding_AppendsTheTrimmedText_AndSelectsIt()
    {
        var model = Send(TodoModel.Initial(), Char('a'), Key(ConsoleKey.Spacebar, ' '), Char('h'), Char('i'), Key(ConsoleKey.Enter, '\r'));

        Assert.Equal(new TodoItem("hi", false), model.Items[^1]);
        Assert.Equal(3, model.Rows.SelectedIndex);
        Assert.Equal(AppMode.Browse, model.Mode);
        Assert.True(model.Draft.IsEmpty);
    }

    [Fact]
    public void TypingInAddMode_GoesToTheDraft_NotToTheBrowseKeys()
    {
        // 'q' quits and 'd' deletes in browse mode; in add mode they are text.
        var model = Send(TodoModel.Initial(), Char('a'), Char('q'), Char('d'));

        Assert.Equal("qd", model.Draft.Value);
        Assert.Equal(3, model.Items.Count);
    }

    [Fact]
    public void Escape_CancelsAndClearsTheDraft()
    {
        var model = Send(TodoModel.Initial(), Char('a'), Char('x'), Key(ConsoleKey.Escape));

        Assert.Equal(AppMode.Browse, model.Mode);
        Assert.True(model.Draft.IsEmpty);
        Assert.Equal(3, model.Items.Count);
    }

    [Fact]
    public void AnEmptyDraft_AddsNothing()
    {
        var model = Send(TodoModel.Initial(), Char('a'), Key(ConsoleKey.Enter, '\r'));

        Assert.Equal(3, model.Items.Count);
        Assert.Equal(AppMode.Browse, model.Mode);
    }

    [Fact]
    public void Space_TogglesTheSelectedItem()
    {
        var model = Send(TodoModel.Initial(), Key(ConsoleKey.DownArrow), Key(ConsoleKey.Spacebar, ' '));

        Assert.False(model.Items[1].Done);
        Assert.False(model.Items[0].Done);
    }

    [Fact]
    public void DeletingTheLast_SelectsTheNewLast()
    {
        var model = Send(TodoModel.Initial(), Key(ConsoleKey.End), Char('d'));

        Assert.Equal(2, model.Items.Count);
        Assert.Equal(1, model.Rows.SelectedIndex);
    }

    [Fact]
    public void Q_Quits()
    {
        var (_, cmd) = TodoModel.Initial().Update(Char('q'));

        Assert.NotNull(cmd);
    }

    [Fact]
    public void Paste_InAddMode_GoesToTheDraft()
    {
        var model = Send(TodoModel.Initial(), Char('a'), new PasteMsg("milk\n"));

        Assert.Equal("milk\n", model.Draft.Value.Replace("\r", ""));
    }

    [Fact]
    public void TheHelpBar_ListsOnlyTheKeysTheModeHandles()
    {
        var browse = TodoModel.Initial().Keys.Bindings;
        var adding = Send(TodoModel.Initial(), Char('a')).Keys.Bindings;

        Assert.Contains(TodoKeys.Quit, browse);
        Assert.DoesNotContain(TodoKeys.Quit, adding);
        Assert.Contains(TodoKeys.Cancel, adding);
    }

    [Fact]
    public void WithNoItems_ToggleAndDeleteAreNotOffered()
    {
        var empty = Send(TodoModel.Initial(), Char('d'), Char('d'), Char('d'));

        Assert.Empty(empty.Items);
        Assert.DoesNotContain(empty.Keys.Bindings, b => b.HelpKey == "d");
        Assert.Same(empty.Items, Send(empty, Char('d'), Key(ConsoleKey.Spacebar, ' ')).Items);
    }

    [Fact]
    public void TheListViewport_ComesFromLayout()
    {
        var model = Send(TodoModel.Initial(), new RegionChangedMsg("items", new Region(1, 1, 40, 7)));

        Assert.Equal(7, model.Rows.ViewportHeight);
    }
}
