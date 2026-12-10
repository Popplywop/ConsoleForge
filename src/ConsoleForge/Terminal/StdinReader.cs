using System.Runtime.InteropServices;
using System.Text;

namespace ConsoleForge.Terminal;

/// <summary>
/// Reads what the terminal sends on stdin, as characters, with a timeout.
/// </summary>
/// <remarks>
/// This replaces <c>Console.ReadKey</c>. ReadKey hands back keys that .NET has already
/// decoded from the bytes, which leaves nothing to decode escape sequences, Kitty keyboard
/// reports or terminal replies from, and it cannot wait with a timeout, which is what tells
/// a lone Escape from the start of a sequence. Raw characters plus a timeout give
/// <see cref="InputDecoder"/> both.
/// </remarks>
internal abstract class StdinReader
{
    /// <summary><see cref="Read"/> result: stdin is closed or unusable; stop reading.</summary>
    internal const int Closed = -1;

    /// <summary>
    /// <see cref="Read"/> result: woke without characters (a signal, or console records that
    /// carry no text). Unlike a timeout, it says nothing about how long input was quiet.
    /// </summary>
    internal const int Nothing = -2;

    /// <summary>
    /// Wait up to <paramref name="timeoutMs"/> for input and read what is available into
    /// <paramref name="buffer"/>. Returns the number of characters read, 0 on timeout, or
    /// <see cref="Closed"/> / <see cref="Nothing"/>.
    /// </summary>
    internal abstract int Read(char[] buffer, int timeoutMs);

    /// <summary>Size a <see cref="Read"/> buffer must be at least.</summary>
    internal const int MinBufferSize = 4096 + 8;

    /// <summary>The reader for this platform's stdin, or null when stdin is not a terminal.</summary>
    internal static StdinReader? Open()
    {
        // Matches the old ReadKey loop, which stopped when stdin was redirected.
        if (Console.IsInputRedirected) return null;

        if (OperatingSystem.IsWindows())
            return WindowsConsole.OpenInput();
#if !WINDOWS
        return new UnixStdinReader();
#else
        return null;
#endif
    }
}

#if !WINDOWS
/// <summary>poll(2) + read(2) on file descriptor 0, decoded as UTF-8.</summary>
internal sealed class UnixStdinReader : StdinReader
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int   Fd;
        public short Events;
        public short Revents;
    }

    private const short POLLIN = 0x001;

    // EINTR is 4 everywhere; EAGAIN is 11 on Linux and 35 on macOS / the BSDs.
    private const int EINTR = 4;

    [DllImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static extern int poll(ref PollFd fds, nuint nfds, int timeout);

    [DllImport("libc", EntryPoint = "read", SetLastError = true)]
    private static extern nint read(int fd, [Out] byte[] buf, nuint count);

    private readonly byte[] _bytes = new byte[4096];

    // Stateful, so a multi-byte character split across two reads still decodes.
    private readonly Decoder _utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetDecoder();

    internal override int Read(char[] buffer, int timeoutMs)
    {
        var fd = new PollFd { Fd = 0, Events = POLLIN };
        int ready = poll(ref fd, 1, timeoutMs);
        if (ready < 0)
            // SIGWINCH interrupts poll on every resize; that is not the end of input.
            return Marshal.GetLastPInvokeError() == EINTR ? Nothing : Closed;
        if (ready == 0) return 0;

        // POLLHUP / POLLERR / POLLNVAL without POLLIN: the terminal went away.
        if ((fd.Revents & POLLIN) == 0) return Closed;

        nint n = read(0, _bytes, (nuint)_bytes.Length);
        if (n < 0)
        {
            int errno = Marshal.GetLastPInvokeError();
            return errno is EINTR or 11 or 35 ? Nothing : Closed;
        }
        if (n == 0) return Closed; // EOF

        int chars = _utf8.GetChars(_bytes, 0, (int)n, buffer, 0, flush: false);
        return chars == 0 ? Nothing : chars;
    }
}
#endif

/// <summary>
/// Reads a host-supplied <see cref="Stream"/>, decoded as UTF-8, for an
/// <see cref="AnsiTerminal"/> created with <see cref="AnsiTerminalOptions"/>.
/// </summary>
/// <remarks>
/// A stream offers no wait-with-timeout, and the input loop needs one (to tell a lone
/// Escape from the start of a sequence, and to notice it has been retired), so a read is
/// started asynchronously and waited on for the timeout. A read that times out stays
/// pending and is picked up by the next call, so no byte is lost. One reader serves every
/// raw-mode session of its terminal for the same reason, and the lock keeps a retiring
/// loop and its successor from both waiting on that read.
/// </remarks>
internal sealed class StreamInputReader(Stream stream) : StdinReader
{
    private readonly byte[] _bytes = new byte[4096];
    private readonly Decoder _utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetDecoder();
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private Task<int>? _pending;

    internal override int Read(char[] buffer, int timeoutMs)
    {
        lock (_gate)
        {
            if (_stop.IsCancellationRequested) return Closed;
            try
            {
                _pending ??= stream.ReadAsync(_bytes, 0, _bytes.Length, _stop.Token);
                if (!_pending.Wait(Math.Max(0, timeoutMs), _stop.Token)) return 0;
                int n = _pending.Result;
                _pending = null;
                if (n <= 0) return Closed; // end of stream

                int chars = _utf8.GetChars(_bytes, 0, n, buffer, 0, flush: false);
                return chars == 0 ? Nothing : chars;
            }
            catch (Exception ex) when (ex is OperationCanceledException or AggregateException
                                           or IOException or ObjectDisposedException or NotSupportedException)
            {
                // Stopped, or the stream failed or was closed by its owner: input is over.
                return Closed;
            }
        }
    }

    /// <summary>
    /// End reading: a <see cref="Read"/> waiting now returns <see cref="StdinReader.Closed"/> at once,
    /// and so does every later one. A read the stream ignores cancellation for stays
    /// blocked inside the stream until data, end of stream, or the owner closes it; its
    /// bytes are discarded.
    /// </summary>
    internal void Stop() => _stop.Cancel();
}

/// <summary>
/// A host's output stream as an <see cref="AnsiTerminal"/> writes to it. The first write
/// or flush that fails calls <c>onFailed</c> once and turns every later one into a no-op,
/// so a client that has gone cannot make a frame, or the teardown after it, throw.
/// </summary>
internal sealed class HostOutputStream(Stream inner, Action onFailed) : Stream
{
    private volatile bool _failed;

    /// <summary>Whether a write has failed and output is now being dropped.</summary>
    internal bool Failed => _failed;

    // Each write spelled out rather than through a shared helper taking a lambda: a frame
    // makes several writes, and a closure per write is an allocation on the frame path.
    public override void Write(byte[] buffer, int offset, int count)
    {
        if (_failed) return;
        try { inner.Write(buffer, offset, count); }
        catch (Exception ex) when (IsGone(ex)) { Fail(); }
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_failed) return;
        try { inner.Write(buffer); }
        catch (Exception ex) when (IsGone(ex)) { Fail(); }
    }

    public override void Flush()
    {
        if (_failed) return;
        try { inner.Flush(); }
        catch (Exception ex) when (IsGone(ex)) { Fail(); }
    }

    private void Fail()
    {
        if (_failed) return;
        _failed = true;
        onFailed();
    }

    // What a closed socket, pipe or channel throws. Anything else is a bug worth seeing.
    private static bool IsGone(Exception ex) =>
        ex is IOException or ObjectDisposedException or NotSupportedException;

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
