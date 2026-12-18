using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

public class FocusStateTests
{
    private static readonly KeyMsg Tab      = new(ConsoleKey.Tab, '\t');
    private static readonly KeyMsg ShiftTab = new(ConsoleKey.Tab, '\t', Shift: true);

    private static FocusState Ordered(string? focused, params string[] keys) =>
        new FocusState(focused).WithOrder(keys);

    [Fact]
    public void TheFirstOrder_FocusesTheFirstKey_WhenNothingIs()
    {
        var state = new FocusState().Handle(new FocusOrderMsg(["a", "b"]));

        Assert.Equal("a", state.Focused);
        Assert.Equal(["a", "b"], state.Order);
    }

    [Fact]
    public void TheFirstOrder_KeepsAKeyFocusedFromTheStart()
    {
        Assert.Equal("b", Ordered("b", "a", "b", "c").Focused);
    }

    [Fact]
    public void Tab_MovesForward_AndWraps()
    {
        var state = Ordered("b", "a", "b", "c");

        state = state.Handle(Tab);
        Assert.Equal("c", state.Focused);
        Assert.Equal("a", state.Handle(Tab).Focused);
    }

    [Fact]
    public void ShiftTab_MovesBack_AndWraps()
    {
        var state = Ordered("a", "a", "b", "c");

        Assert.Equal("c", state.Handle(ShiftTab).Focused);
    }

    [Fact]
    public void Tab_BeforeAnyOrder_DoesNothing()
    {
        var state = new FocusState("a");

        Assert.Same(state, state.Handle(Tab));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CtrlOrAltTab_IsLeftToTheModel(bool ctrl, bool alt)
    {
        var state = Ordered("a", "a", "b");
        var key   = new KeyMsg(ConsoleKey.Tab, '\t', Ctrl: ctrl, Alt: alt);

        Assert.False(state.Handles(key));
        Assert.Same(state, state.Handle(key));
    }

    [Fact]
    public void Handles_TheFocusMessages_AndNothingElse()
    {
        var state = new FocusState();

        Assert.True(state.Handles(Tab));
        Assert.True(state.Handles(ShiftTab));
        Assert.True(state.Handles(new FocusRequestedMsg("a")));
        Assert.True(state.Handles(new FocusOrderMsg([])));
        Assert.False(state.Handles(new KeyMsg(ConsoleKey.A, 'a')));
        Assert.False(state.Handles(new KeyMsg(ConsoleKey.Enter, '\r')));
    }

    [Fact]
    public void AClick_FocusesTheClickedKey()
    {
        Assert.Equal("c", Ordered("a", "a", "b", "c").Handle(new FocusRequestedMsg("c")).Focused);
    }

    [Fact]
    public void TheFocusedKeyLeaving_FocusesTheKeyNowInItsPlace()
    {
        var state = Ordered("b", "a", "b", "c");

        Assert.Equal("c", state.WithOrder(["a", "c"]).Focused);
    }

    [Fact]
    public void TheLastKeyLeaving_FocusesTheNewLast()
    {
        var state = Ordered("c", "a", "b", "c");

        Assert.Equal("b", state.WithOrder(["a", "b"]).Focused);
    }

    [Fact]
    public void EveryKeyLeaving_FocusesNothing_UntilKeysReturn()
    {
        var state = Ordered("a", "a", "b").WithOrder([]);

        Assert.Null(state.Focused);
        Assert.Equal("a", state.WithOrder(["a", "b"]).Focused);
    }

    [Fact]
    public void AKeyTheViewHasNotDrawn_StaysFocused()
    {
        // A model may focus a widget the next frame will draw.
        var state = Ordered("a", "a", "b").Focus("later");

        Assert.Equal("later", state.WithOrder(["a", "b"]).Focused);
        Assert.Equal("later", state.WithOrder(["a", "b", "later"]).Focused);
    }

    [Fact]
    public void ChangingNothing_ReturnsTheSameInstance()
    {
        var state = Ordered("a", "a", "b");

        Assert.Same(state, state.WithOrder(["a", "b"]));
        Assert.Same(state, state.Focus("a"));
        Assert.Same(state, state.Focus(null));
        Assert.Same(state, state.Handle(new KeyMsg(ConsoleKey.A, 'a')));
    }

    [Fact]
    public void Equality_IsByValue()
    {
        Assert.Equal(Ordered("a", "a", "b"), Ordered("a", "a", "b"));
        Assert.Equal(Ordered("a", "a", "b").GetHashCode(), Ordered("a", "a", "b").GetHashCode());
        Assert.NotEqual(Ordered("a", "a", "b"), Ordered("b", "a", "b"));
        Assert.NotEqual(Ordered("a", "a", "b"), Ordered("a", "a", "c"));
    }

    [Fact]
    public void IsFocused_ComparesOrdinally()
    {
        var state = Ordered("Name", "Name");

        Assert.True(state.IsFocused("Name"));
        Assert.False(state.IsFocused("name"));
    }
}
