using System.Runtime.InteropServices;

namespace ConsoleForge.Terminal;

#if !WINDOWS
/// <summary>
/// Stops the process for the shell's job control, as Ctrl+Z would outside raw mode.
/// Only compiled on non-Windows platforms.
/// </summary>
internal static class JobControl
{
    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int kill(int pid, int sig);

    // SIGSTOP is 19 on Linux and 17 on macOS and the BSDs.
    private static int SigStop => OperatingSystem.IsLinux() ? 19 : 17;

    /// <summary>
    /// Stop every process in this process group and return once the shell continues it
    /// (<c>fg</c>). The whole group, not only this process, so a pipeline the app is part
    /// of stops with it — the same as the terminal's own Ctrl+Z. SIGSTOP rather than
    /// SIGTSTP because it cannot be caught or ignored, so the call cannot return early.
    /// </summary>
    /// <returns>False when the signal could not be sent.</returns>
    public static bool StopProcessGroup() => kill(0, SigStop) == 0;
}
#endif
