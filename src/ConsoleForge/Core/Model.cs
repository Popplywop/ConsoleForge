using ConsoleForge.Layout;

namespace ConsoleForge.Core;

/// <summary>
/// An optional base for a model written as a record, so <c>Update</c> can return
/// <c>this</c> or <c>this with { … }</c> as its <see cref="Step"/>, without a tuple.
/// </summary>
/// <remarks>
/// <para>
/// C# allows no implicit conversion from an interface, so a model that only implements
/// <see cref="IModel"/> returns <c>(this, null)</c>. Deriving from this record is what lets
/// a model convert itself:
/// </para>
/// <code>
/// sealed record Counter(int Count = 0) : Model
/// {
///     public override Step Update(IMsg msg) => msg switch
///     {
///         KeyMsg { Key: ConsoleKey.UpArrow } => this with { Count = Count + 1 },
///         KeyMsg { Key: ConsoleKey.Q }       => (this, Cmd.Quit()),
///         _                                  => this,
///     };
///
///     public override IWidget View() => new TextBlock($"Count: {Count}");
/// }
/// </code>
/// <para>
/// It holds no state and adds nothing to equality beyond what any record has. A model that
/// is a class, or already derives from something, implements <see cref="IModel"/> instead
/// and returns tuples; the two kinds compose freely.
/// </para>
/// </remarks>
public abstract record Model : IModel
{
    /// <inheritdoc/>
    public virtual ICmd? Init() => null;

    /// <inheritdoc/>
    public abstract Step Update(IMsg msg);

    /// <inheritdoc/>
    public abstract IWidget View();
}
