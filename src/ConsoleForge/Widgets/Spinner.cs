using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// An animated spinner widget. Cycles through a sequence of frames on each render.
/// Models advance <see cref="Frame"/> on the ticks <see cref="Ticks"/> subscribes to.
/// </summary>
/// <remarks>
/// The spinner does not self-animate — it renders the frame at index
/// <c>Frame % Frames.Length</c>. Advance <see cref="Frame"/> in your model's
/// Update handler to produce motion.
/// </remarks>
public sealed record Spinner : IWidget, IMeasurable
{
    /// <summary>Default braille dot spinner frames.</summary>
    public static readonly IReadOnlyList<string> BrailleFrames =
        ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];

    /// <summary>Classic ASCII spinner frames.</summary>
    public static readonly IReadOnlyList<string> AsciiFrames =
        ["-", "\\", "|", "/"];

    /// <summary>Arc spinner frames.</summary>
    public static readonly IReadOnlyList<string> ArcFrames =
        ["◜", "◠", "◝", "◞", "◡", "◟"];

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <summary>Horizontal size constraint. Defaults to <see cref="SizeConstraint.Auto"/> (sized to content).</summary>
    public SizeConstraint Width  { get; init; } = SizeConstraint.Auto;
    /// <summary>Vertical size constraint. Defaults to <see cref="SizeConstraint.Auto"/> (single row).</summary>
    public SizeConstraint Height { get; init; } = SizeConstraint.Auto;
    /// <summary>Base style applied to the spinner text. Inherits from the active theme when unset.</summary>
    public Style Style { get; init; } = Style.Default;

    // ── Spinner-specific ─────────────────────────────────────────────────────
    /// <summary>The animation frames to cycle through. Defaults to <see cref="BrailleFrames"/>.</summary>
    public IReadOnlyList<string> Frames { get; init; } = BrailleFrames;

    /// <summary>
    /// Current animation frame index. The spinner renders <c>Frames[Frame % Frames.Length]</c>.
    /// Increment this in your model to advance the animation.
    /// </summary>
    public int Frame { get; init; }

    /// <summary>
    /// Optional label displayed after the spinner frame (e.g. "Loading…").
    /// A single space is inserted between the frame and the label.
    /// </summary>
    public string? Label { get; init; }

    /// <summary>Object-initializer constructor.</summary>
    public Spinner() { }

    /// <summary>Positional constructor for inline usage.</summary>
    public Spinner(int frame, string? label = null, IReadOnlyList<string>? frames = null, Style? style = null)
    {
        Frame = frame;
        Label = label;
        if (frames is not null) Frames = frames;
        if (style is not null) Style = style.Value;
    }

    /// <summary>The interval <see cref="Ticks"/> uses when none is given: 80 ms.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMilliseconds(80);

    /// <summary>
    /// The subscription that animates a spinner: a <see cref="SpinnerTickMsg"/> carrying
    /// <paramref name="key"/> every <paramref name="interval"/> while
    /// <paramref name="running"/>, and nothing otherwise, so the timer stops when the work
    /// does. Return it from <see cref="IHasSubscriptions.Subscriptions"/>, or pass it to
    /// <see cref="Sub.Batch"/> beside others.
    /// </summary>
    /// <remarks>
    /// The model keeps the frame and advances it on the tick:
    /// <code>
    /// public IReadOnlyList&lt;(string Key, ISub Sub)&gt; Subscriptions() =&gt; Spinner.Ticks("spin", Items.IsLoading);
    ///
    /// SpinnerTickMsg { Key: "spin" } =&gt; this with { Frame = Frame + 1 },
    /// </code>
    /// </remarks>
    /// <param name="key">The subscription key, also carried by each tick.</param>
    /// <param name="running">Whether the spinner is showing.</param>
    /// <param name="interval">Time between frames; <see cref="DefaultInterval"/> when null.</param>
    public static IReadOnlyList<(string Key, ISub Sub)> Ticks(string key, bool running, TimeSpan? interval = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        return running ? [(key, Sub.Interval(interval ?? DefaultInterval, TickFor(key)))] : [];
    }

    internal static Func<DateTimeOffset, IMsg> TickFor(string key) => at => new SpinnerTickMsg(key, at);

    /// <inheritdoc/>
    /// <remarks>One row, as wide as the current frame plus the label and its separating space.</remarks>
    public Size Measure(int availableWidth, int availableHeight)
    {
        if (Frames.Count == 0) return new Size(0, 0);

        var frameText = Frames[((Frame % Frames.Count) + Frames.Count) % Frames.Count];
        int width = TextUtils.VisualWidth(frameText);
        if (Label is not null) width += 1 + TextUtils.VisualWidth(Label);

        return new Size(Math.Min(availableWidth, width), Math.Min(availableHeight, 1));
    }

    // ── Render ───────────────────────────────────────────────────────────────
    /// <summary>
    /// Renders the current animation frame (and optional label) into <paramref name="ctx"/>'s
    /// allocated region. Content is truncated to fit the available width.
    /// </summary>
    /// <param name="ctx">The render context providing the target region, theme, and write methods.</param>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0 || Frames.Count == 0) return;

        var effectiveStyle = Style.Inherit(ctx.Theme.BaseStyle);
        var frameText = Frames[((Frame % Frames.Count) + Frames.Count) % Frames.Count];
        var text = Label is null ? frameText : $"{frameText} {Label}";

        text = TextUtils.TruncateToWidth(text, region.Width); // columns, not chars: a label may be wide
        ctx.Write(region.Col, region.Row, text, effectiveStyle);
    }
}

/// <summary>
/// Time to show a spinner's next frame, from <see cref="Spinner.Ticks"/>.
/// </summary>
/// <param name="Key">The key <see cref="Spinner.Ticks"/> was given, so a model with several spinners can tell them apart.</param>
/// <param name="At">When the tick fired.</param>
public sealed record SpinnerTickMsg(string Key, DateTimeOffset At) : IMsg;
