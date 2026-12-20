using System.Reflection;
using System.Text;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Core;

/// <summary>
/// The developer overlay behind <c>CONSOLEFORGE_INSPECT=1</c>: a frame of widget regions
/// drawn over the app's own, and a log of the last messages that reached <c>Update</c>
/// with the model properties each one changed.
/// </summary>
/// <remarks>
/// Strictly read-only. It reads the model before and after <c>Update</c> and the layout the
/// renderer already resolved; it sends nothing to <c>Update</c> and keeps no reference the
/// app could observe. <see cref="App"/> creates one only when the environment asks for it,
/// so an app without it pays for none of this — no reflection, no per-frame allocation.
/// </remarks>
internal sealed class Inspector
{
    /// <summary>Messages kept in the log, and shown in the panel.</summary>
    internal const int LogSize = 10;

    private readonly object _gate = new();
    private readonly List<LogEntry> _log = [];
    private readonly Dictionary<Type, PropertyInfo[]> _properties = [];
    private bool _visible;
    private int _sequence;

    /// <summary>One message that reached <c>Update</c>.</summary>
    internal readonly record struct LogEntry(int Number, string Message, string[] Changed);

    /// <summary>Whether the overlay is drawn.</summary>
    public bool Visible { get { lock (_gate) return _visible; } }

    /// <summary>Turn the overlay on or off; returns the new state.</summary>
    public bool Toggle()
    {
        lock (_gate) return _visible = !_visible;
    }

    /// <summary>The log, oldest first. For tests.</summary>
    internal LogEntry[] Entries() { lock (_gate) return [.. _log]; }

    /// <summary>
    /// Note a message that reached <c>Update</c>, and which top-level public properties of
    /// the model differ between <paramref name="before"/> and <paramref name="after"/>.
    /// </summary>
    public void Record(IMsg msg, IModel before, IModel after)
    {
        lock (_gate)
        {
            var changed = ReferenceEquals(before, after) ? [] : Diff(before, after);
            _log.Add(new LogEntry(++_sequence, TypeName(msg.GetType()), changed));
            if (_log.Count > LogSize) _log.RemoveAt(0);
        }
    }

    private string[] Diff(IModel before, IModel after)
    {
        var type = before.GetType();
        if (type != after.GetType()) return ["(model type changed)"];

        if (!_properties.TryGetValue(type, out var props))
            _properties[type] = props = [.. type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)];

        List<string>? changed = null;
        foreach (var p in props)
        {
            object? a, b;
            try { a = p.GetValue(before); b = p.GetValue(after); }
            catch { continue; } // a throwing getter is the app's business, not the overlay's
            if (!Equals(a, b)) (changed ??= []).Add(p.Name);
        }
        return changed?.ToArray() ?? [];
    }

    /// <summary>
    /// Draw the overlay over the frame <paramref name="ctx"/> holds, when it is visible:
    /// a corner marker and a label for every widget region, then the message panel along the
    /// bottom edge.
    /// </summary>
    public void Draw(IRenderContext ctx, ResolvedLayout layout)
    {
        LogEntry[] log;
        lock (_gate)
        {
            if (!_visible) return;
            log = [.. _log];
        }

        // Nested widgets often share a top-left corner (a container and its only child), and
        // one label written over another leaves the longer one's tail showing. So each corner
        // gets one label: the innermost widget there, and how many enclose it at that corner.
        var corners = new Dictionary<(int Col, int Row), (Type Inner, Region Region, string? Key, int Outer)>();
        var order = new List<(int Col, int Row)>();
        foreach (var (widget, region) in layout.Allocations)
        {
            if (region.Width < 1 || region.Height < 1) continue;
            var at = (region.Col, region.Row);
            var key = widget is IFocusable { FocusKey: { Length: > 0 } k } ? k : null;
            if (corners.TryGetValue(at, out var seen))
            {
                corners[at] = (widget.GetType(), region, key ?? seen.Key, seen.Outer + 1);
            }
            else
            {
                corners[at] = (widget.GetType(), region, key, 0);
                order.Add(at);
            }
        }

        var label = Style.Default.Reverse();
        foreach (var at in order)
        {
            var (inner, region, key, outer) = corners[at];
            var sb = new StringBuilder("┌").Append(TypeName(inner))
                .Append(' ').Append(region.Width).Append('x').Append(region.Height);
            if (key is not null) sb.Append(" #").Append(key);
            if (outer > 0) sb.Append(" (+").Append(outer).Append(')');
            var text = sb.Length > region.Width ? sb.ToString(0, region.Width) : sb.ToString();
            ctx.Write(region.Col, region.Row, text, label);

            if (region.Width > 1 || region.Height > 1)
                ctx.Write(region.Col + region.Width - 1, region.Row + region.Height - 1, "┘", label);
        }

        var area = ctx.Region;
        var rows = Math.Min(log.Length + 1, area.Height);
        var top = area.Row + area.Height - rows;
        var panel = Style.Default.Reverse().Bold();
        ctx.Write(area.Col, top, Fit("inspector (F12 hides) - messages that reached Update", area.Width), panel);
        for (int i = 1; i < rows; i++)
        {
            // The newest entries win when the screen is too short for them all.
            var e = log[log.Length - (rows - 1) + (i - 1)];
            var line = $"#{e.Number} {e.Message}: " + (e.Changed.Length == 0 ? "(no change)" : string.Join(", ", e.Changed));
            ctx.Write(area.Col, top + i, Fit(line, area.Width), Style.Default.Reverse());
        }
    }

    private static string Fit(string s, int width)
        => s.Length >= width ? s[..width] : s.PadRight(width);

    private static string TypeName(Type t)
    {
        var n = t.Name;
        var tick = n.IndexOf('`');
        return tick < 0 ? n : n[..tick];
    }
}
