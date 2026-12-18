namespace ConsoleForge.Core;

/// <summary>Where a <see cref="Loadable{T}"/> is: never asked, waiting, done, or failed.</summary>
public enum LoadStatus
{
    /// <summary>Nothing has been requested yet.</summary>
    Idle,

    /// <summary>A request is out and its reply has not arrived.</summary>
    Loading,

    /// <summary>The latest request succeeded; <see cref="Loadable{T}.Value"/> holds its result.</summary>
    Loaded,

    /// <summary>The latest request failed; <see cref="Loadable{T}.Error"/> says why.</summary>
    Failed,
}

/// <summary>
/// The reply to one request of a <see cref="Loadable{T}"/>: its value, or the exception
/// that stopped it. <see cref="Loadable{T}.Handle"/> takes it.
/// </summary>
/// <param name="Key">The <see cref="Loadable{T}.Key"/> of the loadable that asked.</param>
/// <param name="Request">Which of its requests this answers.</param>
/// <param name="Value">The result, when <paramref name="Error"/> is null.</param>
/// <param name="Error">What went wrong, or null on success.</param>
public sealed record LoadResult<T>(string Key, int Request, T? Value, Exception? Error) : IMsg;

/// <summary>
/// Data fetched asynchronously, as a pure value: whether it is loading, the last value,
/// the last error, and which request is the latest — so a slow reply to an older request
/// cannot overwrite a newer one.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Load"/> returns the next state and the command that fetches; the reply
/// comes back as a <see cref="LoadResult{T}"/>, which <see cref="Handle"/> applies only if
/// it answers the latest request. An exception from the fetch becomes a failed result
/// rather than a <see cref="CmdErrorMsg"/> that cannot say which load it came from.
/// </para>
/// <code>
/// sealed record Feed(Loadable&lt;string[]&gt; Posts) : Model
/// {
///     static Task&lt;string[]&gt; FetchPosts(CancellationToken ct) => …;
///
///     public static Feed Initial() => new(new Loadable&lt;string[]&gt;("posts").Loading());
///     public override ICmd? Init() => Posts.Fetch(FetchPosts);
///
///     public override Step Update(IMsg msg)
///     {
///         if (Posts.Handles(msg)) return this with { Posts = Posts.Handle(msg) };
///         if (msg is KeyMsg { Key: ConsoleKey.R })
///         {
///             var (posts, cmd) = Posts.Load(FetchPosts);
///             return (this with { Posts = posts }, cmd);
///         }
///         return this;
///     }
/// }
/// </code>
/// <para>
/// To load at start, build the first model with <see cref="Loading"/> and fetch that
/// request from <c>Init</c> with <see cref="Fetch"/>: <c>Init</c> returns only a command,
/// so the state and the command are written in two places, and these two calls agree on
/// the request. <see cref="Value"/> is kept while a reload is out, and after one fails,
/// so a view can show what it had.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of the data.</typeparam>
public sealed record Loadable<T>
{
    /// <summary>A loadable that has asked for nothing yet.</summary>
    /// <param name="key">
    /// Names it in its <see cref="LoadResult{T}"/>s, so two loadables of the same type in one
    /// model take only their own replies.
    /// </param>
    public Loadable(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        Key = key;
    }

    /// <summary>The name its results carry.</summary>
    public string Key { get; }

    /// <summary>Where it is.</summary>
    public LoadStatus Status { get; private init; }

    /// <summary>The latest request, counted from 1; 0 before the first.</summary>
    public int Request { get; private init; }

    /// <summary>The last value loaded, kept through later loads and failures; default before one.</summary>
    public T? Value { get; private init; }

    /// <summary>Why the latest request failed, or null when it did not.</summary>
    public Exception? Error { get; private init; }

    /// <summary>Whether a request is out.</summary>
    public bool IsLoading => Status == LoadStatus.Loading;

    /// <summary>
    /// Start a new request: the next state, loading, and the command that fetches. A reply to
    /// any earlier request is ignored from now on.
    /// </summary>
    /// <param name="fetch">Fetches the data. An exception it throws becomes a failed result.</param>
    public (Loadable<T> State, ICmd Cmd) Load(Func<CancellationToken, Task<T>> fetch)
    {
        var next = Loading();
        return (next, next.Fetch(fetch));
    }

    /// <summary>
    /// The state of a new request, without its command: for a first model, whose
    /// <c>Init</c> then sends <see cref="Fetch"/>.
    /// </summary>
    public Loadable<T> Loading() =>
        this with { Status = LoadStatus.Loading, Request = Request + 1, Error = null };

    /// <summary>
    /// The command that fetches for the current <see cref="Request"/>, changing nothing: what
    /// <c>Init</c> sends for a first model built with <see cref="Loading"/>.
    /// </summary>
    /// <param name="fetch">Fetches the data. An exception it throws becomes a failed result.</param>
    public ICmd Fetch(Func<CancellationToken, Task<T>> fetch)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        var key = Key;
        var request = Request;
        return Cmd.Run(async ct =>
        {
            try
            {
                return new LoadResult<T>(key, request, await fetch(ct).ConfigureAwait(false), null);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // Shutdown cancels quietly, as any command's would; every other failure,
                // a timeout included, is this request's result.
                return new LoadResult<T>(key, request, default, e);
            }
        });
    }

    /// <summary>Whether <paramref name="msg"/> is a result for this loadable's <see cref="Key"/>.</summary>
    public bool Handles(IMsg msg) => msg is LoadResult<T> r && string.Equals(r.Key, Key, StringComparison.Ordinal);

    /// <summary>
    /// Apply a result. One that answers an earlier request than <see cref="Request"/>, or
    /// that is not this loadable's, changes nothing and returns this same instance.
    /// </summary>
    public Loadable<T> Handle(IMsg msg)
    {
        if (msg is not LoadResult<T> r || !Handles(r) || r.Request != Request || !IsLoading)
            return this;

        return r.Error is null
            ? this with { Status = LoadStatus.Loaded, Value = r.Value, Error = null }
            : this with { Status = LoadStatus.Failed, Error = r.Error };
    }
}
