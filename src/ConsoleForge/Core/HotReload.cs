using System.Collections.Concurrent;
using System.Reflection.Metadata;

[assembly: MetadataUpdateHandler(typeof(ConsoleForge.Core.HotReload))]

namespace ConsoleForge.Core;

/// <summary>
/// Hot reload that keeps the model. Under <c>dotnet watch</c> the runtime applies an edit to a
/// method body in place and then calls this type's <c>UpdateApplication</c>; every running
/// <see cref="App"/> then redraws <c>View(model)</c> with the model it already has, so the
/// edit shows up without restarting the program or losing its state. Nothing happens when no
/// delta arrives, and no app code is involved.
/// </summary>
/// <remarks>
/// The runtime finds this type through the <c>MetadataUpdateHandler</c> attribute above, and
/// calls its static methods by reflection. That contract is why a registry of running apps
/// exists at all: the handler is static, so it has no other way to reach an instance. The
/// registry holds each app only between the start of <c>Run</c> and its teardown, so it
/// cannot keep one alive.
/// </remarks>
internal static class HotReload
{
    private static readonly ConcurrentDictionary<App, byte> s_running = new();

    internal static void Register(App app) => s_running[app] = 0;

    internal static void Unregister(App app) => s_running.TryRemove(app, out _);

    /// <summary>Called by the runtime before it applies a delta. Nothing to do: caches are dropped after.</summary>
    internal static void ClearCache(Type[]? updatedTypes) { }

    /// <summary>
    /// Called by the runtime after a delta is applied. Posts a redraw request to every running
    /// app's loop; the loop does the drawing, so this is safe from any thread.
    /// </summary>
    internal static void UpdateApplication(Type[]? updatedTypes)
    {
        foreach (var app in s_running.Keys) app.RequestHotReloadRedraw();
    }
}
