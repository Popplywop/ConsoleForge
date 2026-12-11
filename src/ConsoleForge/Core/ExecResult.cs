namespace ConsoleForge.Core;

/// <summary>
/// How a process run by <see cref="Cmd.Exec"/> ended: its exit code, or the reason it
/// never ran.
/// </summary>
/// <param name="ExitCode">The process's exit code; <c>null</c> when it did not start.</param>
/// <param name="Error">
/// Why the process did not start — the file was not found, say, or the terminal cannot
/// hand itself to a process — or <c>null</c> when it ran.
/// </param>
public sealed record ExecResult(int? ExitCode, Exception? Error)
{
    /// <summary>The process ran and exited with code 0.</summary>
    public bool Succeeded => Error is null && ExitCode == 0;
}
