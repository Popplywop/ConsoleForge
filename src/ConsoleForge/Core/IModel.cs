using System.Diagnostics.CodeAnalysis;
using ConsoleForge.Layout;

namespace ConsoleForge.Core;

/// <summary>
/// The root interface for all ConsoleForge application models.
/// Implement this to define your application's state and behavior.
/// </summary>
/// <remarks>
/// The attribute keeps the public properties of every model when an app is trimmed or compiled to
/// native code, where the inspector would otherwise find none to compare.
/// </remarks>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
public interface IModel
{
    /// <summary>
    /// Called once at program start. Return a command to execute on startup,
    /// or null for no initial side-effect.
    /// </summary>
    /// <remarks>
    /// Optional: a model that does nothing at start leaves it out, and the default returns
    /// null.
    /// </remarks>
    ICmd? Init() => null;

    /// <summary>
    /// Pure update function. Given the current message, return the new model
    /// state and an optional follow-up command.
    /// Convention: return a new record copy (C# 'with' expression).
    /// MUST NOT return a null IModel.
    /// </summary>
    /// <remarks>
    /// A <see cref="Step"/> converts from <c>(model, cmd)</c>, and from a model built on
    /// <see cref="Core.Model"/>, so most branches return <c>this with { … }</c> or
    /// <c>(this, cmd)</c>.
    /// </remarks>
    Step Update(IMsg msg);

    /// <summary>
    /// Produce the root widget for the current model state.
    /// The framework renders this widget using a persistent double-buffered context.
    /// Called after every Update. MUST be a pure, side-effect-free function.
    /// </summary>
    IWidget View();
}
