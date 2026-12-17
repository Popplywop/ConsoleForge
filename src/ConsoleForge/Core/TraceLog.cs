using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ConsoleForge.Core;

/// <summary>
/// Sends <see cref="Trace"/> output to a file. Standard output belongs to the renderer,
/// so a <c>Console.WriteLine</c> from a running app corrupts the frame; a log file read
/// with <c>tail -f</c> in another terminal does not.
/// </summary>
/// <example>
/// <code>
/// using var log = TraceLog.ToFile("app.log");
/// Trace.WriteLine("starting");
/// await App.Run(model);
/// </code>
/// </example>
public static class TraceLog
{
    /// <summary>
    /// Adds a listener to <see cref="Trace.Listeners"/> that appends every trace line to
    /// <paramref name="path"/>, and returns the handle that removes it and closes the file.
    /// </summary>
    /// <param name="path">
    /// The file to append to. It is created if missing, but its directory is not. Other
    /// programs may read it while it is open; another writer may not open it.
    /// </param>
    /// <param name="timeProvider">
    /// Supplies the local time written at the start of each line. Defaults to
    /// <see cref="TimeProvider.System"/>.
    /// </param>
    /// <returns>A handle whose <see cref="IDisposable.Dispose"/> stops logging. Disposing twice is harmless.</returns>
    /// <remarks>
    /// Each line is <c>yyyy-MM-dd HH:mm:ss.fff</c>, then the level for
    /// <see cref="Trace.TraceInformation(string)"/>, <see cref="Trace.TraceWarning(string)"/>
    /// and <see cref="Trace.TraceError(string)"/>, then the text, in UTF-8 without a byte
    /// order mark. Text from <see cref="Trace.Write(string)"/> waits for the
    /// <see cref="Trace.WriteLine(string)"/> that ends the line, so a line has one prefix;
    /// text with line breaks keeps them and also has one. Each line is written and flushed
    /// whole, so a crash loses nothing and threads cannot tear each other's lines. A write
    /// that fails after the file is open is dropped: logging must not end the app.
    /// <see cref="Trace.Indent"/> is not applied.
    /// </remarks>
    /// <exception cref="IOException">The file cannot be opened, for instance because its directory is missing.</exception>
    public static IDisposable ToFile(string path, TimeProvider? timeProvider = null)
    {
        // FileMode.Append creates the file but not its directory. FileShare.Read lets
        // `tail -f` in and keeps a second writer out, whose appends would overwrite ours
        // on Windows. TextWriterTraceListener(path) would do the opposite on a clash: it
        // quietly logs to a different, GUID-named file.
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read, bufferSize: 1);
        var listener = new FileListener(stream, timeProvider ?? TimeProvider.System);
        Trace.Listeners.Add(listener);
        return listener;
    }

    // Built on TraceListener, not TextWriterTraceListener: that class writes no timestamp,
    // writes a TraceEvent as a header and a message in separate calls (so the two can be
    // separated by another thread's text when Trace.UseGlobalLock is false), and lets a
    // failed write throw into the caller.
    private sealed class FileListener : TraceListener
    {
        private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

        private readonly object _gate = new();
        private readonly TimeProvider _time;
        private FileStream? _stream;

        // Text of a line that Write has started and WriteLine has not finished. Per thread,
        // so concurrent writers each build a whole line rather than mixing fragments.
        private readonly ThreadLocal<StringBuilder> _pending = new(() => new StringBuilder());

        public FileListener(FileStream stream, TimeProvider time)
        {
            _stream = stream;
            _time = time;
        }

        // Every write takes _gate, so the listener needs no help from Trace's global lock.
        public override bool IsThreadSafe => true;

        public override void Write(string? message) => _pending.Value!.Append(message);

        public override void WriteLine(string? message)
        {
            var pending = _pending.Value!;
            pending.Append(message);
            var text = pending.ToString();
            pending.Clear();
            Emit(level: null, text);
        }

        public override void TraceEvent(
            TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
        {
            if (Filter is not null && !Filter.ShouldTrace(eventCache, source, eventType, id, message, null, null, null))
                return;
            Emit(eventType.ToString(), message ?? string.Empty);
        }

        public override void TraceEvent(
            TraceEventCache? eventCache, string source, TraceEventType eventType, int id,
            string? format, params object?[]? args)
        {
            if (Filter is not null && !Filter.ShouldTrace(eventCache, source, eventType, id, format, args, null, null))
                return;
            string message;
            try
            {
                message = args is null || args.Length == 0
                    ? format ?? string.Empty
                    : string.Format(CultureInfo.InvariantCulture, format!, args);
            }
            catch (FormatException)
            {
                message = format ?? string.Empty;
            }
            Emit(eventType.ToString(), message);
        }

        private void Emit(string? level, string text)
        {
            var line = new StringBuilder(32 + text.Length);
            line.Append(_time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                .Append(' ');
            if (level is not null)
                line.Append(level).Append(": ");
            line.Append(text).Append(Environment.NewLine);

            // One Write of the whole line, so it reaches the file in one piece even if
            // another process appends after we do; bufferSize 1 means no buffer to flush.
            var bytes = Utf8.GetBytes(line.ToString());
            lock (_gate)
            {
                if (_stream is null) return;
                try
                {
                    _stream.Write(bytes);
                    _stream.Flush();
                }
                catch (Exception)
                {
                    // Disk full, file deleted or locked: the app outranks its log.
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Trace.Listeners.Remove(this);
                lock (_gate)
                {
                    _stream?.Dispose();
                    _stream = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
