using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Widgets;

/// <summary>
/// <see cref="IFocusable.WithFocus"/> on every built-in focusable: same type, both
/// properties set, everything else kept, and the same instance when nothing changes.
/// </summary>
public class WithFocusTests
{
    public static TheoryData<string> Widgets => ["TextInput", "TextArea", "List", "Table", "Checkbox", "Tabs", "Button"];

    private static IFocusable Make(string name) => name switch
    {
        "TextInput" => new TextInput("v"),
        "TextArea"  => new TextArea(["v"]),
        "List"      => new List(["a", "b"], 1),
        "Table"     => new Table([new TableColumn("A", 4)], [["x"]], 0) { SelectedColumn = 0 },
        "Checkbox"  => new Checkbox("v", true),
        "Tabs"      => new Tabs(["a", "b"], 1),
        "Button"    => new Button("v", new ConsoleForge.Core.QuitMsg()),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(Widgets))]
    public void SetsBoth_AndKeepsTheRest(string name)
    {
        var start = Make(name).WithFocus("k", false);
        var bound = start.WithFocus("k", true);

        Assert.IsType(start.GetType(), bound);
        Assert.Equal(("k", true), (bound.FocusKey, bound.HasFocus));
        Assert.Equal(start, bound.WithFocus("k", false));
    }

    [Theory]
    [MemberData(nameof(Widgets))]
    public void ReturnsTheSameInstance_WhenNothingChanges(string name)
    {
        var widget = Make(name).WithFocus("k", true);
        Assert.Same(widget, widget.WithFocus("k", true));
    }
}
