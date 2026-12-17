using System.Text;

namespace ConsoleForge.Layout;

/// <summary>
/// A payload whose content the terminal keeps after its last placement is deleted, so the
/// framework can show it again with <see cref="IRawEscapePayload.Place"/> instead of
/// uploading it, and must free it explicitly. Internal: the limit on what is kept is the
/// framework's, not a protocol's.
/// </summary>
internal interface IRetainedPayload : IRawEscapePayload
{
    /// <summary>
    /// False where the framework cannot tell that the terminal dropped the content (no
    /// replies come back), so keeping it could show a blank; such a payload is uploaded
    /// again whenever it returns, as if it were not retained.
    /// </summary>
    bool CanBeKept { get; }

    /// <summary>About how much memory the terminal spends holding the content, in bytes.</summary>
    long HeldBytes { get; }

    /// <summary>The sequence that frees the content in the terminal, placements included.</summary>
    string Release();
}

/// <summary>
/// Payloads the terminal holds that are not on screen: preloaded and not yet shown, or
/// shown and since gone. A payload in the set is placed, not uploaded, when it appears.
/// </summary>
/// <remarks>
/// Retained payloads count against a byte limit, oldest out first; the one dropped is
/// freed in the terminal, so its memory stays bounded however many images an app shows
/// over its life. Other payloads (a preload with no way to free it) cost nothing here and
/// stay until they appear or the set is cleared, as preloads always did.
/// </remarks>
internal sealed class HeldPayloads
{
    /// <summary>
    /// Default limit: 64 MiB of image data. Kitty and Ghostty evict past 320 MB, so this
    /// leaves the terminal room for what is on screen, and holds about a hundred posters.
    /// </summary>
    internal const long DefaultLimitBytes = 64L * 1024 * 1024;

    private readonly record struct Entry(int Hash, IRetainedPayload? Payload, long Bytes);

    private readonly Dictionary<int, LinkedListNode<Entry>> _byHash = new();
    private readonly LinkedList<Entry> _oldestFirst = new();

    /// <summary>Bytes of retained content held.</summary>
    public long Bytes { get; private set; }

    /// <summary>Payloads held.</summary>
    public int Count => _byHash.Count;

    public bool Contains(int hash) => _byHash.ContainsKey(hash);

    /// <summary>
    /// Record that the terminal holds <paramref name="payload"/>'s content, as the newest
    /// entry: adding one already held moves it to the back of the line.
    /// </summary>
    public void Add(int hash, IRawEscapePayload payload)
    {
        Remove(hash);
        var retained = payload is IRetainedPayload { CanBeKept: true } r ? r : null;
        long bytes = retained?.HeldBytes ?? 0;
        _byHash[hash] = _oldestFirst.AddLast(new Entry(hash, retained, bytes));
        Bytes += bytes;
    }

    /// <summary>Forget <paramref name="hash"/>, freeing nothing: it is on screen, or gone already.</summary>
    public void Remove(int hash)
    {
        if (!_byHash.Remove(hash, out var node)) return;
        _oldestFirst.Remove(node);
        Bytes -= node.Value.Bytes;
    }

    /// <summary>
    /// Drop the oldest retained payloads until no more than <paramref name="limitBytes"/> is
    /// held, appending the sequence that frees each to <paramref name="sb"/>.
    /// </summary>
    public void TrimTo(long limitBytes, StringBuilder sb)
    {
        var node = _oldestFirst.First;
        while (Bytes > limitBytes && node is not null)
        {
            var next = node.Next;
            if (node.Value.Payload is { } payload)
            {
                sb.Append(payload.Release());
                _byHash.Remove(node.Value.Hash);
                _oldestFirst.Remove(node);
                Bytes -= node.Value.Bytes;
            }
            node = next;
        }
    }

    /// <summary>
    /// Free every retained payload and forget them all, appending the sequences to
    /// <paramref name="sb"/>: the app is giving the terminal back, or redrawing from nothing.
    /// </summary>
    public void ReleaseAll(StringBuilder sb)
    {
        foreach (var entry in _oldestFirst)
            if (entry.Payload is { } payload) sb.Append(payload.Release());
        _byHash.Clear();
        _oldestFirst.Clear();
        Bytes = 0;
    }
}
