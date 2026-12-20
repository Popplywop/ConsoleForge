namespace ConsoleForge.Core;

/// <summary>
/// A <see cref="KeyBinding"/> together with the command that doing it runs — the pair a
/// command palette needs, from <see cref="KeyMap.Actions"/>.
/// </summary>
/// <param name="Binding">The binding, with its help text and enabled state.</param>
/// <param name="Command">
/// What pressing the binding's key would have done: the bound command itself, or a command
/// delivering the message the bound factory returns.
/// </param>
public sealed record KeyAction(KeyBinding Binding, ICmd Command);
