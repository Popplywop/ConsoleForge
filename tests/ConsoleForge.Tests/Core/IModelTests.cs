using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Widgets;

namespace ConsoleForge.Tests.Core;

public class IModelTests
{
    // Declares no Init: the interface's default must cover it.
    private sealed record NoInit : IModel
    {
        public Step Update(IMsg msg) => (this, null);
        public IWidget View() => new TextBlock("");
    }

    [Fact]
    public void Init_DefaultsToNoCommand()
    {
        IModel model = new NoInit();

        Assert.Null(model.Init());
    }
}
