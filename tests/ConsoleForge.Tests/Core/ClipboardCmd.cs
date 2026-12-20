using ConsoleForge.Core;

namespace ConsoleForge.Tests.Core;

/// <summary>Reads what a <see cref="Cmd.SetClipboard"/> would write, without running an app.</summary>
internal static class ClipboardCmd
{
    /// <summary>The text of <paramref name="cmd"/>, failing when it is not a SetClipboard command.</summary>
    public static string TextOf(ICmd? cmd)
    {
        Assert.NotNull(cmd);
        var msg = cmd!().GetAwaiter().GetResult();
        return Assert.IsType<SetClipboardMsg>(msg).Text;
    }
}
