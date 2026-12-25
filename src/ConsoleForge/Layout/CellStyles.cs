using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ConsoleForge.Styling;

namespace ConsoleForge.Layout;

/// <summary>
/// What the numbers in a <see cref="RenderContext"/>'s cell buffer stand for. A cell is one <see cref="ulong"/>: the glyph in
/// the low half (a UTF-16 unit, or the index of a longer cluster) and the style's id in the high half. Two cells show the same
/// thing exactly when their numbers are equal, so comparing, copying and filling cells are plain memory operations, with no
/// object the garbage collector has to be told about.
/// </summary>
/// <remarks>
/// Belongs to one context and is used by one thread, like the buffer itself. A context that draws nothing styled allocates
/// no table at all.
/// </remarks>
internal sealed class CellStyles
{
    /// <summary>A cell nothing was written to.</summary>
    internal const ulong Empty = 0;
    // No style has an id with the top bit set, so these are no cell's number.
    /// <summary>The right half of a two-column glyph.</summary>
    internal const ulong Wide = 1UL << 63 | 1;
    /// <summary>A cell covered by a pixel image.</summary>
    internal const ulong Raw = 1UL << 63 | 2;

    private const uint ClusterFlag = 1u << 31;

    /// <summary>
    /// Entries the tables may always hold together. Ordinary screens use a few hundred, so what a blinking or fading colour
    /// leaves behind is cleared away once in a great many frames.
    /// </summary>
    internal const int MinLimit = 1_024;

    /// <summary>
    /// Room for this many entries is never given back: it is what the tables together grow to under <see cref="MinLimit"/>, also
    /// behind a dimming dialog, so a small animation, which fills them to there time and again, keeps its room.
    /// </summary>
    internal const int SpareCapacity = 5 * MinLimit;

    /// <summary>Frames that pass at least between two looks at what is on screen, so between two times that room is given back.</summary>
    internal const int ReviewFrames = 32;

    /// <summary>
    /// What a style sends: its opening SGR and its link, either of them empty. Looks with the same opening have the same
    /// <paramref name="OpenId"/>, whatever they link to; it is 0 for no opening.
    /// </summary>
    internal readonly record struct Look(string Open, string Link, uint OpenId);

    private readonly record struct Key(uint Props, IColor? Fg, IColor? Bg, string? Link);

    // An id and the frame that last asked for it, which is how Trim knows what frames use.
    private struct Used { public uint Id; public int Frame; }

    // Id 0 is no style at all. Shared, so it is never written to: a table grows into an array of its own.
    private static readonly Look[] _unstyled = [new("", "", 0)];
    private Look[] _looks = _unstyled;
    private int _lookCount = 1;
    private Dictionary<(string Open, string Link), uint>? _byLook;
    private Dictionary<Key, Used>? _byStyle;
    private List<string>? _clusters;
    private Dictionary<string, Used>? _clusterIds;
    // The id of each look's faint spelling, by the look's id; 0 for one not made yet.
    private uint[] _faint = [];

    private int _limit = MinLimit;
    private int _heldBefore;
    private int _frame = 1;     // counted from 1, so that no entry starts out as used
    private int _used;          // styles and clusters this frame asked for
    private int _usedBefore;    // the same for the frame before
    private int _sinceReview = ReviewFrames;

    private ColorProfile _profile;
    private bool? _dark;

    // The styles used last, found by the identity of their colours: a frame alternates between a handful, and hashing two
    // colours for every write costs more than a short write.
    private struct Recent { public uint Props; public IColor? Fg, Bg; public string? Link; public ulong High; }
    private const int RecentCount = 8;
    private Recent[]? _recent;
    private int _last, _next;

    /// <summary>Entries in all tables together, which <see cref="Trim"/> keeps bounded.</summary>
    internal int Held => _lookCount + (_byStyle?.Count ?? 0) + (_clusters?.Count ?? 0);

    /// <summary>Entries the tables have room for, filled or not: what they cost in memory.</summary>
    internal int Capacity => (ReferenceEquals(_looks, _unstyled) ? 0 : _looks.Length) + _faint.Length + (_clusters?.Capacity ?? 0)
        + (_byLook?.Capacity ?? 0) + (_byStyle?.Capacity ?? 0) + (_clusterIds?.Capacity ?? 0);

    /// <summary>The profile and background every later style is resolved for.</summary>
    internal void Use(ColorProfile profile, bool? dark)
    {
        if (profile == _profile && dark == _dark) return;
        (_profile, _dark) = (profile, dark);
        // The looks stay: what a cell already drawn sends does not change with the profile.
        ForgetStyles();
    }

    private void ForgetStyles()
    {
        _byStyle?.Clear();
        if (_recent is not null) Array.Clear(_recent);
    }

    /// <summary>The high half of every cell drawn in <paramref name="style"/>.</summary>
    internal ulong High(in Style style)
    {
        if (style.IsEmpty) return 0;
        var (props, fg, bg, link) = style.CellKey;
        if (_recent is { } recent)
        {
            // An unused entry has no props, and a style with none did not get this far.
            ref var last = ref recent[_last];
            if (last.Props == props && ReferenceEquals(last.Fg, fg) && ReferenceEquals(last.Bg, bg) && ReferenceEquals(last.Link, link))
                return last.High;
        }
        return Find(in style, new Key(props, fg, bg, link));
    }

    private ulong Find(in Style style, in Key key)
    {
        var recent = _recent ??= new Recent[RecentCount];
        for (int i = 0; i < recent.Length; i++)
        {
            ref var e = ref recent[i];
            if (e.Props != key.Props || !ReferenceEquals(e.Fg, key.Fg) || !ReferenceEquals(e.Bg, key.Bg) || !ReferenceEquals(e.Link, key.Link)) continue;
            _last = i;
            return e.High;
        }

        _byStyle ??= [];
        uint id;
        ref var known = ref CollectionsMarshal.GetValueRefOrNullRef(_byStyle, key);
        if (!Unsafe.IsNullRef(ref known))
        {
            id = known.Id;
            CountUse(ref known);
        }
        else
        {
            var open = (style.HasAdaptiveColors ? style.Resolve(_dark) : style).OpeningSequence(_profile);
            id = IdOf(open, key.Link ?? "");
            _byStyle[key] = new Used { Id = id, Frame = _frame };
            _used++;
        }
        _last = _next;
        _next = (_next + 1) % RecentCount;
        recent[_last] = new Recent { Props = key.Props, Fg = key.Fg, Bg = key.Bg, Link = key.Link, High = (ulong)id << 32 };
        return (ulong)id << 32;
    }

    private void CountUse(ref Used entry)
    {
        if (entry.Frame == _frame) return;
        entry.Frame = _frame;
        _used++;
    }

    // Styles that send the same thing are the same style here, however they were made.
    private uint IdOf(string open, string link)
    {
        if (open.Length == 0 && link.Length == 0) return 0;
        _byLook ??= [];
        if (_byLook.TryGetValue((open, link), out uint id)) return id;

        // A linked look shares its opening with the look that has no link.
        uint openId = link.Length > 0 ? IdOf(open, "") : (uint)_lookCount;
        id = (uint)_lookCount;
        if (_lookCount == _looks.Length) Array.Resize(ref _looks, Math.Max(4, _looks.Length * 2));
        _looks[_lookCount++] = new Look(open, link, openId);
        _byLook[(open, link)] = id;
        return id;
    }

    /// <summary>The low half of a cell showing <paramref name="cluster"/>.</summary>
    internal ulong Cluster(ReadOnlySpan<char> cluster)
    {
        if (cluster.Length == 1) return cluster[0];
        _clusters ??= [];
        _clusterIds ??= [];
        ref var known = ref CollectionsMarshal.GetValueRefOrNullRef(_clusterIds.GetAlternateLookup<ReadOnlySpan<char>>(), cluster);
        if (!Unsafe.IsNullRef(ref known))
        {
            CountUse(ref known);
            return ClusterFlag | known.Id;
        }
        var text = cluster.ToString();
        uint id = (uint)_clusters.Count;
        _clusterIds[text] = new Used { Id = id, Frame = _frame };
        _clusters.Add(text);
        _used++;
        return ClusterFlag | id;
    }

    /// <summary>What the style of <paramref name="cell"/> sends. Valid until the next style is added.</summary>
    internal ref readonly Look LookOf(ulong cell) => ref _looks[(int)(cell >> 32)];

    /// <summary>The text of a cluster longer than one char, or null for a single char, which is the glyph itself.</summary>
    internal string? ClusterOf(ulong cell) => ((uint)cell & ClusterFlag) != 0 ? _clusters![(int)((uint)cell & ~ClusterFlag)] : null; // a flagged cell came from Cluster, which made the list

    /// <summary>The same cell, faint.</summary>
    internal ulong Faint(ulong cell)
    {
        if (cell == ' ') return cell; // faint changes nothing of an unstyled blank
        int id = (int)(cell >> 32);
        if (id >= _faint.Length) Array.Resize(ref _faint, Math.Max(_looks.Length, 16));
        if (_faint[id] == 0)
        {
            var look = _looks[id];
            // Faint goes in as the first code.
            _faint[id] = IdOf(look.Open.Length == 0 ? "\x1b[2m" : string.Concat("\x1b[2;", look.Open.AsSpan(2)), look.Link);
        }
        return (ulong)_faint[id] << 32 | (uint)cell;
    }

    /// <summary>
    /// Ends a frame. Keeps the tables in proportion to what is drawn: past the limit, or when they turn out to be many times
    /// larger than recent frames needed, everything but what the cells in <paramref name="kept"/> and
    /// <paramref name="alsoKept"/> use is forgotten, and those cells are renumbered in place. A number from before the call
    /// that is in neither means nothing after it.
    /// </summary>
    /// <remarks>
    /// The two cases differ in what they are for. A picture of ever new colours reaches the limit every few frames, keeps its
    /// tables' memory and fills it again. A screen that has gone quiet gets new tables of the size it needs after two quiet
    /// frames, since an app with nothing to show may not draw many more. The first never looks like the second, whose
    /// tables are sixteen times what it uses; a picture that stops and starts could, so memory is given back once in
    /// <see cref="ReviewFrames"/> at most.
    /// </remarks>
    internal void Trim(Span<ulong> kept, Span<ulong> alsoKept = default)
    {
        int held = Held, added = Math.Max(0, held - _heldBefore);
        int used = Math.Max(_used, _usedBefore);
        (_usedBefore, _used) = (_used, 0);
        _frame++;
        // A style is counted when it is looked up, so each has to be, once a frame.
        if (_recent is not null) Array.Clear(_recent);

        // The tables are first compared with what was asked for, which is known; what is on screen has to be counted.
        bool full = held > _limit, review = ++_sinceReview > ReviewFrames && IsFarMoreThan(used);
        if (review) _sinceReview = 0;
        if (full || review)
        {
            var newIds = ArrayPool<int>.Shared.Rent(_lookCount + (_clusters?.Count ?? 0));
            var looks = newIds.AsSpan(0, _lookCount);
            var clusters = newIds.AsSpan(_lookCount, _clusters?.Count ?? 0);
            looks.Clear();
            clusters.Clear();
            int onScreen = Mark(kept, looks, clusters) + Mark(alsoKept, looks, clusters);

            bool shrink = review && IsFarMoreThan(used + onScreen);
            if (full || shrink)
            {
                Compact(looks, clusters, shrink);
                Renumber(kept, looks, clusters);
                Renumber(alsoKept, looks, clusters);
                // Room for what is on screen and for a frame like the last one, twice over. A screen that uses more entries
                // than the least limit would otherwise be forgotten and looked up afresh on every frame.
                _limit = Math.Max(MinLimit, 2 * (Held + added));
            }
            ArrayPool<int>.Shared.Return(newIds);
        }
        _heldBefore = Held;
    }

    private bool IsFarMoreThan(int entries) => Capacity > SpareCapacity + 16L * entries;

    /// <summary>Sets the entry of every look and cluster the cells use to 1, and returns how many it was the first to set.</summary>
    private int Mark(ReadOnlySpan<ulong> cells, Span<int> looks, Span<int> clusters)
    {
        int marked = 0;
        foreach (ulong cell in cells)
        {
            if (cell is Empty or Wide or Raw) continue;
            int look = (int)(cell >> 32);
            if (looks[look] == 0)
            {
                looks[look] = 1;
                marked++;
                looks[(int)_looks[look].OpenId] = 1; // its opening is named by this id
            }
            if (((uint)cell & ClusterFlag) == 0) continue;
            ref int cluster = ref clusters[(int)((uint)cell & ~ClusterFlag)];
            if (cluster == 0) marked++;
            cluster = 1;
        }
        return marked;
    }

    /// <summary>
    /// Drops every look and cluster not marked, and replaces the marks of the others by their new ids. They keep their
    /// order, so each moves down within its table. With <paramref name="shrink"/> the tables become new ones, no larger
    /// than what is left; without it they keep their room.
    /// </summary>
    private void Compact(Span<int> looks, Span<int> clusters, bool shrink)
    {
        if (shrink) (_byStyle, _byLook, _clusterIds, _faint) = (null, null, null, []);
        else
        {
            _byLook?.Clear();
            _clusterIds?.Clear();
            Array.Clear(_faint);
        }
        ForgetStyles();

        int count = 1;
        looks[0] = 0; // no style is always 0
        for (int old = 1; old < looks.Length; old++)
        {
            if (looks[old] == 0) continue;
            // An opening is made before the looks that share it, so its new id is known.
            var look = _looks[old];
            int openId = look.OpenId == old ? count : looks[(int)look.OpenId];
            _looks[count] = look with { OpenId = (uint)openId };
            (_byLook ??= [])[(look.Open, look.Link)] = (uint)count;
            looks[old] = count++;
        }
        if (count == 1) _looks = shrink ? _unstyled : _looks;
        else if (shrink) Array.Resize(ref _looks, count);
        if (_looks.Length > count) Array.Clear(_looks, count, _looks.Length - count);
        _lookCount = count;

        if (_clusters is null) return;
        int texts = 0;
        for (int old = 0; old < clusters.Length; old++)
        {
            if (clusters[old] == 0) continue;
            var text = _clusters[old];
            _clusters[texts] = text;
            (_clusterIds ??= [])[text] = new Used { Id = (uint)texts };
            clusters[old] = texts++;
        }
        _clusters.RemoveRange(texts, _clusters.Count - texts);
        if (shrink) _clusters = texts == 0 ? null : [.. _clusters];
    }

    private static void Renumber(Span<ulong> cells, ReadOnlySpan<int> looks, ReadOnlySpan<int> clusters)
    {
        foreach (ref ulong cell in cells)
        {
            if (cell is Empty or Wide or Raw) continue;
            uint glyph = (uint)cell;
            if ((glyph & ClusterFlag) != 0) glyph = ClusterFlag | (uint)clusters[(int)(glyph & ~ClusterFlag)];
            cell = (ulong)(uint)looks[(int)(cell >> 32)] << 32 | glyph;
        }
    }
}
