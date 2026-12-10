using System.Collections.Concurrent;
using ConsoleForge.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>
/// Size reports (<see cref="AnsiTerminalOptions.SizeQueryInterval"/>) against libghostty-vt:
/// a window that changed without the host hearing of it still reaches the app.
/// </summary>
/// <remarks>
/// libghostty-vt answers mode 2048 but not <c>CSI 18 t</c> (checked on 1.0.2: no reply at
/// all), so this covers the pushed report; the polled answer is covered against a pipe in
/// <c>AnsiTerminalTests</c>.
/// </remarks>
public sealed class SizeQueryTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [GhosttyFact]
    public void A_resize_the_host_never_heard_of_is_reported_by_ghostty_under_mode_2048()
    {
        using var terminal = new GhosttyTerminal(40, 6,
            sizeQueryInterval: TimeSpan.FromMilliseconds(500), time: new FakeTimeProvider());
        var events = new BlockingCollection<InputEvent>();
        using var _ = terminal.Input.Subscribe(events.Add);
        terminal.EnterRawMode();
        Assert.True(terminal.Screen.GetMode(2048), "entering raw mode should set mode 2048");
        terminal.DeliverReplies();

        terminal.ResizeScreenOnly(60, 10);
        string replies = terminal.DeliverReplies();

        Assert.StartsWith("\x1b[48;10;60;", replies);
        ResizeInputEvent? resize = null;
        while (resize is null)
        {
            Assert.True(events.TryTake(out var ev, (int)Patience.TotalMilliseconds, TestContext.Current.CancellationToken),
                "no resize after ghostty reported its size");
            resize = ev as ResizeInputEvent;
        }
        Assert.Equal(new ResizeInputEvent(60, 10), resize);
        Assert.Equal((60, 10), (terminal.Width, terminal.Height));
    }
}
