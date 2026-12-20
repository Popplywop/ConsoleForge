using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A focusable button that carries the message it sends. Renders as <c>[ Label ]</c>;
/// Enter or Space while it has focus returns <see cref="Message"/> as a command.
/// </summary>
/// <remarks>
/// <para>
/// A button has no state of its own, so a model does not store one: it builds it in
/// <c>View</c> and handles the press in <c>Update</c>. A click focuses it like any keyed
/// widget, through <see cref="FocusRequestedMsg"/>.
/// </para>
/// <code>
/// KeyMsg k when Focus.IsFocused("submit") &amp;&amp; Button.Presses(k) => Submit(),
/// …
/// Focus.Bind(new Button("Submit", new SubmitMsg()), "submit")
/// </code>
/// </remarks>
public sealed record Button : IFocusable, IMeasurable
{
    // ── IFocusable ───────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public bool HasFocus { get; init; }

    /// <inheritdoc/>
    public string? FocusKey { get; init; }

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <summary>Horizontal size constraint. Defaults to <see cref="SizeConstraint.Auto"/>: as wide as <c>[ Label ]</c>.</summary>
    public SizeConstraint Width { get; init; } = SizeConstraint.Auto;
    /// <summary>Vertical size constraint. Defaults to <see cref="SizeConstraint.Fixed"/> one row.</summary>
    public SizeConstraint Height { get; init; } = SizeConstraint.Fixed(1);
    /// <summary>Visual style for the button. Inherits the theme's base style, or its focused style when focused.</summary>
    public Style Style { get; init; } = Style.Default;

    // ── Button-specific ──────────────────────────────────────────────────────
    /// <summary>Text shown between the brackets.</summary>
    public string Label { get; init; } = "";

    /// <summary>
    /// The message a press sends, as a command from <see cref="Update"/>. Null makes a
    /// button that draws but sends nothing.
    /// </summary>
    public IMsg? Message { get; init; }

    /// <summary>Object-initializer constructor; all properties default.</summary>
    public Button() { }

    /// <summary>Positional constructor for inline usage.</summary>
    /// <param name="label">Text shown between the brackets.</param>
    /// <param name="message">The message a press sends.</param>
    /// <param name="style">Optional visual style override.</param>
    public Button(string label, IMsg? message, Style? style = null)
    {
        Label = label;
        Message = message;
        if (style is not null) Style = style.Value;
    }

    /// <summary>
    /// Whether <paramref name="key"/> presses a button: Enter or Space, without Ctrl or Alt.
    /// A model that handles the press itself checks this, so its keys match the widget's.
    /// </summary>
    /// <param name="key">The key to test.</param>
    public static bool Presses(KeyMsg key) =>
        key.Key is ConsoleKey.Enter or ConsoleKey.Spacebar && !key.Ctrl && !key.Alt;

    private string Text => $"[ {Label} ]";

    /// <inheritdoc/>
    /// <remarks>One row, as wide as <c>[ Label ]</c>.</remarks>
    public Size Measure(int availableWidth, int availableHeight) =>
        new(Math.Min(availableWidth, TextUtils.VisualWidth(Text)), Math.Min(availableHeight, 1));

    // ── Render ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Renders <c>[ Label ]</c> at the start of the region, in the theme's focused style
    /// when focused. The rest of the row takes the theme's base style, so a button wider
    /// than its text does not draw as a focused bar.
    /// </summary>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        var text = TextUtils.TruncateToWidth(Text, region.Width);
        var textWidth = TextUtils.VisualWidth(text);
        ctx.Write(region.Col, region.Row, text, Style.Inherit(HasFocus ? ctx.Theme.FocusedStyle : ctx.Theme.BaseStyle));

        if (textWidth < region.Width)
            ctx.Write(region.Col + textWidth, region.Row, TextUtils.Spaces(region.Width - textWidth), ctx.Theme.BaseStyle);
    }

    /// <inheritdoc/>
    public IFocusable WithFocus(string key, bool hasFocus) =>
        HasFocus == hasFocus && string.Equals(FocusKey, key, StringComparison.Ordinal)
            ? this
            : this with { FocusKey = key, HasFocus = hasFocus };

    /// <inheritdoc/>
    /// <remarks>
    /// A press (<see cref="Presses"/>) returns <see cref="Message"/> as a command and this
    /// same button; any other key, or a button with no message, returns no command.
    /// </remarks>
    public (IFocusable Next, ICmd? Cmd) Update(KeyMsg key) =>
        Presses(key) && Message is { } message ? (this, Cmd.Msg(message)) : (this, null);
}
