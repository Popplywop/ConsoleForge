namespace ConsoleForge.Core;

/// <summary>
/// What <see cref="IModel.Update"/> returns: the next model, and the command to run next,
/// if any.
/// </summary>
/// <remarks>
/// <para>
/// Most branches of an <c>Update</c> change the model and send nothing, so a
/// <see cref="Step"/> converts implicitly from what those branches already have. A model
/// built on <see cref="Model"/> returns itself; any model returns a tuple when it sends a
/// command:
/// </para>
/// <code>
/// public override Step Update(IMsg msg) => msg switch
/// {
///     KeyMsg { Key: ConsoleKey.UpArrow } => this with { Count = Count + 1 },
///     KeyMsg { Key: ConsoleKey.Q }       => (this, Cmd.Quit()),
///     _                                  => this,
/// };
/// </code>
/// <para>
/// It reads like the tuple it replaces: <see cref="Model"/> and <see cref="Cmd"/> by name,
/// <c>var (model, cmd) = step</c>, and an implicit conversion each way, so an <c>Update</c>
/// written to return <c>(IModel, ICmd?)</c> keeps its body and changes only its return type.
/// </para>
/// </remarks>
public readonly struct Step : IEquatable<Step>
{
    private readonly IModel? _model;

    /// <summary>Move to <paramref name="model"/> and run <paramref name="cmd"/>.</summary>
    /// <param name="model">The next model.</param>
    /// <param name="cmd">The command to run, or null for none.</param>
    public Step(IModel model, ICmd? cmd = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        _model = model;
        Cmd = cmd;
    }

    /// <summary>The next model.</summary>
    /// <exception cref="InvalidOperationException">The step is <c>default</c>, which has none.</exception>
    public IModel Model => _model ?? throw new InvalidOperationException(
        "default(Step) has no model. Return the model itself, or new Step(model, cmd).");

    /// <summary>The command to run, or null for none.</summary>
    public ICmd? Cmd { get; }

    /// <summary>Take the step apart, as <c>var (model, cmd) = step</c>.</summary>
    public void Deconstruct(out IModel model, out ICmd? cmd)
    {
        model = Model;
        cmd = Cmd;
    }

    /// <summary>A model and a command, as <c>(this, Cmd.Quit())</c> or <c>(this, null)</c>.</summary>
    public static implicit operator Step((IModel Model, ICmd? Cmd) step) => new(step.Model, step.Cmd);

    /// <summary>
    /// A model built on <see cref="ConsoleForge.Core.Model"/>, with no command. A conversion
    /// from <see cref="IModel"/> itself is not one C# allows, which is what the base record is for.
    /// </summary>
    public static implicit operator Step(Model model) => new(model);

    /// <summary>The step as the tuple <c>Update</c> returned before it.</summary>
    public static implicit operator (IModel Model, ICmd? Cmd)(Step step) => (step.Model, step.Cmd);

    /// <inheritdoc/>
    public bool Equals(Step other) => Equals(_model, other._model) && Equals(Cmd, other.Cmd);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Step other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_model, Cmd);

    /// <summary>Whether two steps hold equal models and the same command.</summary>
    public static bool operator ==(Step left, Step right) => left.Equals(right);

    /// <summary>Whether two steps differ in model or command.</summary>
    public static bool operator !=(Step left, Step right) => !left.Equals(right);
}
