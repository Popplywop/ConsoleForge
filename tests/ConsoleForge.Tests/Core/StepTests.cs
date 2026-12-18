using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

public class StepTests
{
    private sealed record Counter(int Count = 0) : Model
    {
        public override Step Update(IMsg msg) => msg switch
        {
            KeyMsg { Key: ConsoleKey.UpArrow } => this with { Count = Count + 1 },
            KeyMsg { Key: ConsoleKey.Q }       => (this, Cmd.Quit()),
            KeyMsg { Key: ConsoleKey.R }       => (this with { Count = 0 }, null),
            _                                  => this,
        };

        public override IWidget View() => new TextBlock($"{Count}");
    }

    // Implements only the interface: tuples, as before Step.
    private sealed record Plain(int Count = 0) : IModel
    {
        public Step Update(IMsg msg) => msg switch
        {
            KeyMsg => (this with { Count = Count + 1 }, null),
            _      => (this, null),
        };

        public IWidget View() => new TextBlock($"{Count}");
    }

    [Fact]
    public void AModelRecord_ReturnsItself_AsAStepWithNoCommand()
    {
        var step = new Counter().Update(new KeyMsg(ConsoleKey.UpArrow, null));

        Assert.Equal(new Counter(1), step.Model);
        Assert.Null(step.Cmd);
    }

    [Fact]
    public void ATuple_CarriesItsCommand()
    {
        var step = new Counter(3).Update(new KeyMsg(ConsoleKey.Q, 'q'));

        Assert.Equal(new Counter(3), step.Model);
        Assert.NotNull(step.Cmd);
    }

    [Fact]
    public void ATupleWithNull_IsAStepWithNoCommand()
    {
        var step = new Counter(3).Update(new KeyMsg(ConsoleKey.R, 'r'));

        Assert.Equal(new Counter(0), step.Model);
        Assert.Null(step.Cmd);
    }

    [Fact]
    public void AnInterfaceOnlyModel_StillReturnsTuples()
    {
        Assert.Equal(new Plain(1), new Plain().Update(new KeyMsg(ConsoleKey.A, 'a')).Model);
    }

    [Fact]
    public void Deconstructs_LikeTheTupleItReplaced()
    {
        var (model, cmd) = new Counter().Update(new KeyMsg(ConsoleKey.Q, 'q'));

        Assert.Equal(new Counter(), model);
        Assert.NotNull(cmd);
    }

    [Fact]
    public void ConvertsToTheTuple_ForCallersThatStoreOne()
    {
        (IModel Model, ICmd? Cmd) tuple = new Counter().Update(new KeyMsg(ConsoleKey.UpArrow, null));

        Assert.Equal(new Counter(1), tuple.Model);
        Assert.Null(tuple.Cmd);
    }

    [Fact]
    public void Default_HasNoModel_AndSaysSo()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => default(Step).Model);
        Assert.Contains("default(Step)", ex.Message);
    }

    [Fact]
    public void ANullModel_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => new Step(null!));
    }

    [Fact]
    public void Equality_ComparesModelsByValue_AndCommandsByReference()
    {
        var send = Cmd.Msg(new QuitMsg());

        Assert.Equal(new Step(new Counter(1), send), new Step(new Counter(1), send));
        Assert.True(new Step(new Counter(1)) == new Step(new Counter(1)));
        Assert.NotEqual(new Step(new Counter(1), send), new Step(new Counter(1), Cmd.Msg(new QuitMsg())));
        Assert.NotEqual(new Step(new Counter(1)), new Step(new Counter(2)));
    }

    [Fact]
    public void AModelRecord_InitDefaultsToNoCommand()
    {
        Assert.Null(new Counter().Init());
    }
}
