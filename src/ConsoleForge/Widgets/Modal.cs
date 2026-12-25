using ConsoleForge.Core;
using ConsoleForge.Layout;
using ConsoleForge.Styling;

namespace ConsoleForge.Widgets;

/// <summary>
/// A centered dialog overlay widget. Renders a bordered box on top of whatever
/// is already in the cell buffer (paint-over, no viewport capture).
/// <para>
/// Compose with <see cref="ZStack"/> to show a modal on top of existing content:
/// <code>
/// new ZStack([
///     mainLayout,
///     isOpen ? new Modal("Confirm", body: confirmBody) : new TextBlock(""),
/// ])
/// </code>
/// </para>
/// </summary>
/// <remarks>
/// <b>Focus</b> — <see cref="FocusManager"/> traverses into <see cref="Body"/>
/// automatically (Modal implements <see cref="ISingleBodyWidget"/>). The model is responsible
/// for routing keyboard input to the modal when it is open.
/// <para>
/// <b>Backdrop</b> — off by default, and the modal then draws only its dialog box. Cells
/// outside the box are left untouched, so lower <see cref="ZStack"/> layers show through
/// exactly as they were. Nothing dims them: there is no middle setting.
/// </para>
/// <para>
/// <see cref="ShowBackdrop"/> fills the modal's <em>entire</em> region with spaces in
/// <see cref="BackdropStyle"/> before the dialog is drawn, which <em>erases</em> what is
/// underneath rather than tinting it — a paint-over, not a translucent overlay. Since
/// <see cref="Width"/> and <see cref="Height"/> default to flex and <see cref="ZStack"/>
/// hands every layer the full region, that region is normally the whole terminal, so a
/// backdrop over a ZStack blanks the application behind the dialog. That is the intended
/// behaviour of the flag, not a bug; leave it off to keep context visible.
/// </para>
/// <para>
/// <see cref="Backdrop"/> is the middle setting: <see cref="ModalBackdrop.Dim"/> keeps
/// what is behind the dialog and makes it faint. It restyles the cells the layers below
/// already drew, so it needs the framework's own render context; under any other
/// <see cref="IRenderContext"/> it draws nothing extra. Like the plain modal it does not
/// block clicks outside the dialog from reaching the layers below — only
/// <see cref="ShowBackdrop"/> does that.
/// </para>
/// </remarks>
public sealed record Modal : IWidget, ISingleBodyWidget, IPointerOpaque
{
    // ── IWidget ─────────────────────────────────────────────────────────────
    /// <summary>
    /// Width constraint of the <em>outer</em> region (not the dialog box).
    /// Defaults to <see cref="SizeConstraint.Flex"/> so the widget fills the terminal.
    /// </summary>
    public SizeConstraint Width  { get; init; } = SizeConstraint.Flex(1);
    /// <summary>
    /// Height constraint of the <em>outer</em> region (not the dialog box).
    /// Defaults to <see cref="SizeConstraint.Flex"/> so the widget fills the terminal.
    /// </summary>
    public SizeConstraint Height { get; init; } = SizeConstraint.Flex(1);

    // ── Modal-specific ───────────────────────────────────────────────────────
    /// <summary>Visual style for the dialog border and title. Inherits theme border style when unset.</summary>
    public Style Style { get; init; } = DefaultStyle;
    // One for all: a style with a border holds an object, and a view builds its dialog anew on every update.
    private static readonly Style DefaultStyle = Style.Default.Border(Borders.Rounded);

    /// <summary>Title text rendered in the dialog's top border edge.</summary>
    public string Title { get; init; } = "";

    /// <summary>Content widget rendered inside the dialog box.</summary>
    public IWidget? Body { get; init; }

    /// <summary>
    /// Width of the dialog box in columns. Clamped to the available terminal width.
    /// Default 60.
    /// </summary>
    public int DialogWidth { get; init; } = 60;

    /// <summary>
    /// Height of the dialog box in rows. Clamped to the available terminal height.
    /// Default 16.
    /// </summary>
    public int DialogHeight { get; init; } = 16;

    /// <summary>
    /// When true, fills the entire region with <see cref="BackdropStyle"/> spaces before
    /// rendering the dialog box, erasing whatever was drawn underneath. Default false,
    /// which leaves background content visible and undimmed.
    /// <para>
    /// The fill covers the modal's outer region, not the dialog box, and that region is
    /// flex by default — the whole terminal under a <see cref="ZStack"/>.
    /// </para>
    /// </summary>
    public bool ShowBackdrop { get; init; } = false;

    /// <summary>
    /// Style used for the backdrop fill when <see cref="ShowBackdrop"/> is true.
    /// <para>
    /// The fill writes spaces, so only the background colour is visible; foreground
    /// attributes on this style have no ink to act on. The default carries <c>Faint</c>
    /// for that reason inertly, and its near-black background is what produces the
    /// darkened look — set a light background and the backdrop is light.
    /// </para>
    /// </summary>
    public Style BackdropStyle { get; init; } =
        Style.Default.Background(Color.FromRgb(20, 20, 20)).Faint(true);

    /// <summary>
    /// What to do to the cells outside the dialog that the layers below already drew.
    /// <see cref="ModalBackdrop.None"/> by default: they stay as they were. Independent of
    /// <see cref="ShowBackdrop"/>, which erases them; when both are set the erase wins,
    /// as it paints over the dimmed cells.
    /// </summary>
    public ModalBackdrop Backdrop { get; init; } = ModalBackdrop.None;

    /// <summary>Object-initializer constructor; all properties default.</summary>
    public Modal() { }

    /// <summary>Positional constructor for inline usage.</summary>
    /// <param name="title">Dialog title in the top border.</param>
    /// <param name="body">Content widget inside the dialog.</param>
    /// <param name="dialogWidth">Dialog box width (columns). Default 60.</param>
    /// <param name="dialogHeight">Dialog box height (rows). Default 16.</param>
    /// <param name="showBackdrop">Erase the region with <see cref="BackdropStyle"/> before drawing; see <see cref="ShowBackdrop"/>.</param>
    /// <param name="style">Optional border/title style override.</param>
    public Modal(
        string title = "",
        IWidget? body = null,
        int dialogWidth = 60,
        int dialogHeight = 16,
        bool showBackdrop = false,
        Style? style = null)
    {
        Title        = title;
        Body         = body;
        DialogWidth  = dialogWidth;
        DialogHeight = dialogHeight;
        ShowBackdrop = showBackdrop;
        if (style is not null) Style = style.Value;
    }

    // ── ISingleBodyWidget ─────────────────────────────────────────────────────

    /// <summary>
    /// Returns the region allocated to <see cref="Body"/> within the centered dialog box.
    /// </summary>
    public Region ComputeBodyRegion(Region outer)
    {
        var (dc, dr, dw, dh) = DialogRegion(outer);
        var s  = Style;
        int t  = 1 + (s.HasPadding ? s.PaddingTop    : 0);
        int r  = 1 + (s.HasPadding ? s.PaddingRight  : 0);
        int b  = 1 + (s.HasPadding ? s.PaddingBottom : 0);
        int l  = 1 + (s.HasPadding ? s.PaddingLeft   : 0);
        return new Region(dc + l, dr + t,
            Math.Max(0, dw - l - r), Math.Max(0, dh - t - b));
    }

    /// <summary>The centered dialog box, border included, inside <paramref name="outer"/>.</summary>
    private Region DialogRegion(Region outer)
    {
        // At least 2x2 for the border, but never more than the region: Math.Clamp throws when
        // its minimum exceeds its maximum, which a region under 2 cells would make it.
        return Center.Place(outer, DialogWidth, DialogHeight, minimum: 2);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The dialog box always; with <see cref="ShowBackdrop"/>, everything — the backdrop
    /// hides what is under it, so a click there must not focus it.
    /// </remarks>
    bool IPointerOpaque.BlocksPointerAt(Region region, ResolvedLayout layout, int col, int row)
    {
        var r = ShowBackdrop ? region : DialogRegion(region);
        return col >= r.Col && col < r.Col + r.Width && row >= r.Row && row < r.Row + r.Height;
    }

    // ── Render ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Optionally erases the region with a backdrop fill, then renders a centered bordered
    /// dialog box containing <see cref="Body"/>.
    /// </summary>
    public void Render(IRenderContext ctx)
    {
        var region = ctx.Region;
        if (region.Width <= 0 || region.Height <= 0) return;

        // ── Backdrop ─────────────────────────────────────────────────────────
        // Dim first: the erase below paints over it, so the two never fight.
        if (Backdrop == ModalBackdrop.Dim)
        {
            switch (ctx)
            {
                case RenderContext root: root.Dim(region, root.Region); break;
                case SubRenderContext sub: sub.Dim(region); break;
            }
        }

        if (ShowBackdrop)
        {
            var bdStyle = BackdropStyle.Inherit(ctx.Theme.BaseStyle);
            var fill = TextUtils.Spaces(region.Width);
            for (var r = 0; r < region.Height; r++)
                ctx.Write(region.Col, region.Row + r, fill, bdStyle);
        }

        // ── Center the dialog box ─────────────────────────────────────────────
        var dialogRegion = DialogRegion(region);
        var dialogCtx    = new SubRenderContext(ctx, dialogRegion);

        // The dialog is opaque even without a backdrop: whatever its body leaves blank
        // must not show the screen beneath it through the box.
        var fillStyle = Style.Inherit(ctx.Theme.BaseStyle);
        var blank     = TextUtils.Spaces(dialogRegion.Width);
        for (var r = 0; r < dialogRegion.Height; r++)
            dialogCtx.Write(dialogRegion.Col, dialogRegion.Row + r, blank, fillStyle);

        // ── Dialog box ────────────────────────────────────────────────────────
        if (!BorderBox.DrawFrame(dialogCtx, Style, out var borderStyle)) return;
        BorderBox.DrawPlainTitle(dialogCtx, Title, borderStyle);
        BorderBox.RenderBody(dialogCtx, Body);
    }
}

/// <summary>What a <see cref="Modal"/> does to the content behind its dialog box.</summary>
public enum ModalBackdrop
{
    /// <summary>Leave it as the layers below drew it.</summary>
    None,
    /// <summary>Make it faint: the same cells and colours, at reduced intensity.</summary>
    Dim,
}

/// <summary>
/// Dispatched by convention when the user dismisses a modal (e.g. presses Escape).
/// The model should set its open-flag to false and remove the modal from the view tree.
/// </summary>
public sealed record ModalDismissedMsg : IMsg;