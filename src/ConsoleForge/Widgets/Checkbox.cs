using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A single toggleable checkbox widget.
/// Renders as <c>[✓] Label</c> or <c>[ ] Label</c>.
/// Space or Enter toggles the value; <see cref="Update"/> returns the toggled checkbox
/// for the model to store.
/// </summary>
public sealed record Checkbox : IFocusable
{
    // ── IFocusable ───────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public bool HasFocus { get; init; }

    /// <inheritdoc/>
    public string? FocusKey { get; init; }

    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <inheritdoc/>
    public SizeConstraint Width { get; init; } = SizeConstraint.Flex(1);
    /// <inheritdoc/>
    public SizeConstraint Height { get; init; } = SizeConstraint.Fixed(1);

    // ── Checkbox-specific ────────────────────────────────────────────────────
    /// <summary>Visual style for the widget. Inherits theme base style when unset.</summary>
    public Style Style { get; init; } = Style.Default;

    /// <summary>Text label displayed after the checkbox indicator.</summary>
    public string Label { get; init; } = "";

    /// <summary>Whether the checkbox is currently checked.</summary>
    public bool IsChecked { get; init; }

    /// <summary>Character rendered inside the brackets when checked. Default <c>'✓'</c>.</summary>
    public char CheckedChar { get; init; } = '✓';

    /// <summary>Character rendered inside the brackets when unchecked. Default <c>' '</c>.</summary>
    public char UncheckedChar { get; init; } = ' ';

    /// <summary>Object-initializer constructor; all properties default.</summary>
    public Checkbox() { }

    /// <summary>Positional constructor for inline usage.</summary>
    /// <param name="label">Text displayed next to the checkbox.</param>
    /// <param name="isChecked">Initial checked state.</param>
    /// <param name="checkedChar">Indicator character when checked.</param>
    /// <param name="uncheckedChar">Indicator character when unchecked.</param>
    /// <param name="style">Optional visual style override.</param>
    public Checkbox(
        string label = "",
        bool isChecked = false,
        char checkedChar = '✓',
        char uncheckedChar = ' ',
        Style? style = null)
    {
        Label = label;
        IsChecked = isChecked;
        CheckedChar = checkedChar;
        UncheckedChar = uncheckedChar;
        if (style is not null) Style = style.Value;
    }

    // ── Render ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Renders the checkbox as <c>[✓] Label</c> or <c>[ ] Label</c>.
    /// The indicator brackets and label are styled together.
    /// When focused, the active theme's <see cref="Theme.FocusedStyle"/> is blended in.
    /// </summary>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        var baseStyle = Style.Inherit(HasFocus ? ctx.Theme.FocusedStyle : ctx.Theme.BaseStyle);

        var indicator = IsChecked ? CheckedChar : UncheckedChar;
        // Format: "[X] Label" — 4 chars for "[X] " then label
        var text = $"[{indicator}] {Label}";
        text = TextUtils.TruncateToWidth(text, region.Width);
        var textVisualWidth = TextUtils.VisualWidth(text);

        ctx.Write(region.Col, region.Row, text, baseStyle);

        // Pad remainder of row with spaces so background fills edge-to-edge
        if (textVisualWidth < region.Width)
        {
            var pad = TextUtils.Spaces(region.Width - textVisualWidth);
            ctx.Write(region.Col + textVisualWidth, region.Row, pad, baseStyle);
        }
    }

    /// <inheritdoc/>
    public IFocusable WithFocus(string key, bool hasFocus) =>
        HasFocus == hasFocus && string.Equals(FocusKey, key, StringComparison.Ordinal)
            ? this
            : this with { FocusKey = key, HasFocus = hasFocus };

    /// <inheritdoc/>
    public (IFocusable Next, ICmd? Cmd) Update(KeyMsg key)
    {
        if (key.Key is ConsoleKey.Spacebar or ConsoleKey.Enter)
        {
            return (this with { IsChecked = !IsChecked }, null);
        }

        return (this, null);
    }
}

/// <summary>
/// Was dispatched when a <see cref="Checkbox"/> was toggled, back when widgets emitted
/// messages through a callback. Nothing raises it now — <see cref="Checkbox.Update"/>
/// returns the toggled widget directly.
/// </summary>
[Obsolete("Unused since widgets stopped emitting messages. Checkbox.Update returns the next widget; store that instead.")]
public sealed record CheckboxToggledMsg(Checkbox Source, bool NewValue) : IMsg;