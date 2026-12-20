using System.Reflection;
using System.Runtime.InteropServices;

namespace ConsoleForge.Testing.Ghostty;

/// <summary>Result codes from libghostty-vt (<c>ghostty/vt/types.h</c>). Every error is negative.</summary>
internal enum GhosttyResult
{
    Success = 0,
    OutOfMemory = -1,
    InvalidValue = -2,
    OutOfSpace = -3,
    NoValue = -4,
    IoError = -5,
    LimitExceeded = -6,
    Rejected = -7,
    Unsupported = -8,
}

/// <summary><c>GhosttyTerminalOption</c> keys for <c>ghostty_terminal_set</c> (only those bound here).</summary>
internal enum GhosttyTerminalOption
{
    Userdata = 1,
    WritePty = 2,
    KittyImageStorageLimit = 16,
    ModeDefault = 34,
}

/// <summary><c>GhosttyTerminalData</c> keys for <c>ghostty_terminal_get</c> (only those bound here).</summary>
internal enum GhosttyTerminalData
{
    Cols = 1,
    Rows = 2,
    CursorX = 3,
    CursorY = 4,
    CursorPendingWrap = 5,
    ActiveScreen = 6,
    CursorVisible = 7,
    Title = 12,
    KittyGraphics = 30,
    Mode = 37,
}

/// <summary><c>GhosttyKittyGraphicsData</c> keys for <c>ghostty_kitty_graphics_get</c>.</summary>
internal enum GhosttyKittyGraphicsData
{
    PlacementIterator = 1,
}

/// <summary><c>GhosttyKittyGraphicsPlacementData</c> keys (only those bound here).</summary>
internal enum GhosttyKittyPlacementData
{
    ImageId = 1,
    PlacementId = 2,
    IsVirtual = 3,
}

/// <summary><c>GhosttyKittyGraphicsImageData</c> keys (only those bound here).</summary>
internal enum GhosttyKittyImageData
{
    Id = 1,
    Width = 3,
    Height = 4,
}

/// <summary><c>GhosttyTerminalScreen</c>.</summary>
internal enum GhosttyTerminalScreen
{
    Primary = 0,
    Alternate = 1,
}

/// <summary><c>GhosttyFormatterOption</c> keys for <c>ghostty_formatter_set</c>.</summary>
internal enum GhosttyFormatterOption
{
    Emit = 1,
    Unwrap = 2,
    Trim = 3,
}

/// <summary><c>GhosttyFormatterFormat</c>.</summary>
internal enum GhosttyFormatterFormat
{
    Plain = 0,
    Vt = 1,
    Html = 2,
}

/// <summary><c>GhosttyRenderStateData</c> keys (only those bound here).</summary>
internal enum GhosttyRenderStateData
{
    Cols = 1,
    Rows = 2,
    RowIterator = 4,
    CursorVisualStyle = 10,
}

/// <summary><c>GhosttyRenderStateRowData</c> keys (only those bound here).</summary>
internal enum GhosttyRenderStateRowData
{
    Cells = 3,
}

/// <summary><c>GhosttyRenderStateRowCellsData</c> keys (only those bound here).</summary>
internal enum GhosttyRenderStateRowCellsData
{
    Raw = 1,
    Style = 2,
    GraphemesUtf8 = 9,
}

/// <summary><c>GhosttyCellData</c> keys for <c>ghostty_cell_get</c> (only those bound here).</summary>
internal enum GhosttyCellData
{
    ContentTag = 2,
    Wide = 3,
    HasHyperlink = 7,
    ColorPalette = 10,
    ColorRgb = 11,
}

/// <summary><c>GhosttyCellContentTag</c>: what a cell holds.</summary>
internal enum GhosttyCellContentTag
{
    Codepoint = 0,
    CodepointGrapheme = 1,
    /// <summary>No text; a background color from an erase, without a style.</summary>
    BgColorPalette = 2,
    BgColorRgb = 3,
}

/// <summary><c>GhosttyCursorStyle</c>.</summary>
internal enum GhosttyCursorStyle
{
    Bar = 0,
    Block = 1,
    Underline = 2,
    BlockHollow = 3,
}

/// <summary><c>GhosttyStyleColor</c>: 4 bytes, a one-byte tag then a 3-byte palette index or RGB.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GhosttyStyleColor
{
    public byte Tag; // 0 none, 1 palette (V0), 2 rgb (V0, V1, V2)
    public byte V0;
    public byte V1;
    public byte V2;
}

/// <summary><c>GhosttyColorRgb</c>: 3 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GhosttyColorRgb
{
    public byte R;
    public byte G;
    public byte B;
}

/// <summary><c>GhosttyStyle</c>: fixed 16 bytes, no size field.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GhosttyStyle
{
    public GhosttyStyleColor Fg;
    public GhosttyStyleColor Bg;
    public GhosttyStyleColor Underline;
    /// <summary>Bits 0-7 GHOSTTY_STYLE_FLAG_*, bits 8-10 the underline style.</summary>
    public ushort Flags;
    public ushort Reserved;
}

/// <summary><c>GhosttyCellWide</c>: how a cell takes part in a wide character.</summary>
internal enum GhosttyCellWide
{
    Narrow = 0,
    Wide = 1,
    /// <summary>The right half of a wide character; holds no text of its own.</summary>
    SpacerTail = 2,
    /// <summary>Padding at the end of a row whose wide character wrapped to the next row.</summary>
    SpacerHead = 3,
}

/// <summary><c>GhosttyBuffer</c>: a caller-owned output buffer.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GhosttyBuffer
{
    public byte* Ptr;
    public nuint Cap;
    public nuint Len;
}

/// <summary><c>GhosttyString</c>: a borrowed byte string.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GhosttyString
{
    public byte* Ptr;
    public nuint Len;
}

/// <summary>
/// <c>GhosttyTerminalModeConfig</c>: 4 bytes, <c>uint16_t mode</c> at 0 and a C <c>bool</c> at 2.
/// The bool is a byte here so the struct stays blittable.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GhosttyTerminalModeConfig
{
    public ushort Mode;
    public byte Value;
}

/// <summary>A libghostty-vt call returned an error code.</summary>
internal sealed class GhosttyException(string function, GhosttyResult result)
    : Exception($"{function} failed: {result} ({(int)result})")
{
    public GhosttyResult Result { get; } = result;
}

/// <summary>Owns a <c>GhosttyTerminal</c>; frees it with <c>ghostty_terminal_free</c>.</summary>
internal sealed class GhosttyTerminalHandle : SafeHandle
{
    public GhosttyTerminalHandle() : base(IntPtr.Zero, ownsHandle: true) { }

    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        GhosttyNative.ghostty_terminal_free(handle);
        return true;
    }
}

/// <summary>
/// Owns a <c>GhosttyFormatter</c>. A formatter borrows its terminal, so this handle holds a
/// reference on the terminal handle and releases it only after the formatter is freed.
/// </summary>
internal sealed class GhosttyFormatterHandle : SafeHandle
{
    private GhosttyTerminalHandle? _terminal;

    public GhosttyFormatterHandle() : base(IntPtr.Zero, ownsHandle: true) { }

    public override bool IsInvalid => handle == IntPtr.Zero;

    internal void PinTerminal(GhosttyTerminalHandle terminal)
    {
        var added = false;
        terminal.DangerousAddRef(ref added);
        if (added) _terminal = terminal;
    }

    protected override bool ReleaseHandle()
    {
        GhosttyNative.ghostty_formatter_free(handle);
        _terminal?.DangerousRelease();
        return true;
    }
}

/// <summary>Owns a <c>GhosttyRenderState</c>; frees it with <c>ghostty_render_state_free</c>.</summary>
internal sealed class GhosttyRenderStateHandle : SafeHandle
{
    public GhosttyRenderStateHandle() : base(IntPtr.Zero, ownsHandle: true) { }

    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        GhosttyNative.ghostty_render_state_free(handle);
        return true;
    }
}

/// <summary>Owns a <c>GhosttyRenderStateRowIterator</c>.</summary>
internal sealed class GhosttyRowIteratorHandle : SafeHandle
{
    public GhosttyRowIteratorHandle() : base(IntPtr.Zero, ownsHandle: true) { }

    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        GhosttyNative.ghostty_render_state_row_iterator_free(handle);
        return true;
    }
}

/// <summary>Owns a <c>GhosttyKittyGraphicsPlacementIterator</c>.</summary>
internal sealed class GhosttyKittyPlacementIteratorHandle : SafeHandle
{
    public GhosttyKittyPlacementIteratorHandle() : base(IntPtr.Zero, ownsHandle: true) { }

    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        GhosttyNative.ghostty_kitty_graphics_placement_iterator_free(handle);
        return true;
    }
}

/// <summary>Owns a <c>GhosttyRenderStateRowCells</c>.</summary>
internal sealed class GhosttyRowCellsHandle : SafeHandle
{
    public GhosttyRowCellsHandle() : base(IntPtr.Zero, ownsHandle: true) { }

    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        GhosttyNative.ghostty_render_state_row_cells_free(handle);
        return true;
    }
}

/// <summary>
/// Source-generated P/Invoke bindings for the parts of libghostty-vt 1.0.2 the tests use.
/// Layouts and values come from the installed headers; see tools/ghostty/fetch.sh.
/// </summary>
internal static unsafe partial class GhosttyNative
{
    private const string Lib = "ghostty-vt";

    /// <summary>Set to 1 in CI: a missing library fails ghostty tests instead of skipping them.</summary>
    public const string RequireEnvVar = "CONSOLEFORGE_REQUIRE_GHOSTTY";

    private static readonly Lazy<string?> s_loadError = new(Probe);

    // An explicit static constructor (no beforefieldinit) runs before the first P/Invoke
    // stub in this class, so the resolver is in place before the runtime resolves "ghostty-vt".
    static GhosttyNative()
    {
        NativeLibrary.SetDllImportResolver(typeof(GhosttyNative).Assembly, Resolve);
    }

    /// <summary>True when the library loads and exports what the bindings need.</summary>
    public static bool IsAvailable => s_loadError.Value is null;

    /// <summary>Why the library could not be loaded, or null when it loaded.</summary>
    public static string? LoadError => s_loadError.Value;

    /// <summary>True when <see cref="RequireEnvVar"/> is <c>1</c>.</summary>
    public static bool IsRequired => Environment.GetEnvironmentVariable(RequireEnvVar) == "1";

    /// <summary>Throws with an actionable message when the library is not loadable.</summary>
    public static void EnsureAvailable()
    {
        if (LoadError is { } error)
            throw new InvalidOperationException(
                $"libghostty-vt is not loadable: {error}. Build it with tools/ghostty/install-zig.sh " +
                $"and tools/ghostty/fetch.sh.{(IsRequired ? $" ({RequireEnvVar}=1 makes this a failure.)" : "")}");
    }

    /// <summary>Throws <see cref="GhosttyException"/> for a negative result.</summary>
    public static void Check(GhosttyResult result, string function)
    {
        if (result < 0) throw new GhosttyException(function, result);
    }

    private static string? Probe()
    {
        try
        {
            // NativeLibrary.Load never consults the registered resolver, so probe with it
            // directly, then fall back to the default search the runtime would also try.
            var handle = Resolve(Lib, typeof(GhosttyNative).Assembly, null);
            if (handle == IntPtr.Zero)
                handle = NativeLibrary.Load(Lib, typeof(GhosttyNative).Assembly, null);
            return NativeLibrary.TryGetExport(handle, "ghostty_terminal_new", out _)
                ? null
                : "library loaded but does not export ghostty_terminal_new";
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException)
        {
            return ex.Message;
        }
    }

    private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != Lib) return IntPtr.Zero;
        foreach (var candidate in CandidatePaths())
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
                return handle;
        }
        // Zero falls back to the runtime's default probing (system library paths).
        return IntPtr.Zero;
    }

    /// <summary>
    /// The test output directory first (the csproj copies the library there when
    /// artifacts/native/&lt;rid&gt; exists at build time), then artifacts/native/&lt;rid&gt; found
    /// by walking up from the output directory, for a library built after the last build.
    /// </summary>
    private static IEnumerable<string> CandidatePaths()
    {
        string fileName, subDir, os;
        if (OperatingSystem.IsWindows()) { fileName = "ghostty-vt.dll"; subDir = "bin"; os = "win"; }
        else if (OperatingSystem.IsMacOS()) { fileName = "libghostty-vt.1.dylib"; subDir = "lib"; os = "osx"; }
        else { fileName = "libghostty-vt.so.1"; subDir = "lib"; os = "linux"; }

        var rid = $"{os}-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";
        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, fileName);

        for (var dir = new DirectoryInfo(baseDir); dir is not null; dir = dir.Parent)
            yield return Path.Combine(dir.FullName, "artifacts", "native", rid, subDir, fileName);
    }

    // ── Terminal ──────────────────────────────────────────────────────

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_terminal_new(nint allocator, out GhosttyTerminalHandle terminal, ushort cols, ushort rows);

    [LibraryImport(Lib)]
    internal static partial void ghostty_terminal_free(nint terminal);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_terminal_resize(GhosttyTerminalHandle terminal, ushort cols, ushort rows, uint cellWidthPx, uint cellHeightPx);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_terminal_set(GhosttyTerminalHandle terminal, GhosttyTerminalOption option, void* value);

    [LibraryImport(Lib)]
    internal static partial void ghostty_terminal_vt_write(GhosttyTerminalHandle terminal, byte* data, nuint len);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_terminal_get(GhosttyTerminalHandle terminal, GhosttyTerminalData data, void* @out);

    // ── Formatter ─────────────────────────────────────────────────────

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_formatter_terminal_new(nint allocator, out GhosttyFormatterHandle formatter, GhosttyTerminalHandle terminal);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_formatter_set(GhosttyFormatterHandle formatter, GhosttyFormatterOption option, void* value);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_formatter_format_alloc(GhosttyFormatterHandle formatter, nint allocator, out byte* outPtr, out nuint outLen);

    [LibraryImport(Lib)]
    internal static partial void ghostty_formatter_free(nint formatter);

    // ── Render state ──────────────────────────────────────────────────
    // Iterator and cells handles are pre-allocated and then filled by a get call that
    // takes a pointer to the handle variable, so those calls take raw handle values.

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_render_state_new(nint allocator, out GhosttyRenderStateHandle state);

    [LibraryImport(Lib)]
    internal static partial void ghostty_render_state_free(nint state);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_render_state_update(GhosttyRenderStateHandle state, GhosttyTerminalHandle terminal);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_render_state_get(GhosttyRenderStateHandle state, GhosttyRenderStateData data, void* @out);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_render_state_row_iterator_new(nint allocator, out GhosttyRowIteratorHandle iterator);

    [LibraryImport(Lib)]
    internal static partial void ghostty_render_state_row_iterator_free(nint iterator);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool ghostty_render_state_row_iterator_next(GhosttyRowIteratorHandle iterator);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_render_state_row_get(GhosttyRowIteratorHandle iterator, GhosttyRenderStateRowData data, void* @out);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_render_state_row_cells_new(nint allocator, out GhosttyRowCellsHandle cells);

    [LibraryImport(Lib)]
    internal static partial void ghostty_render_state_row_cells_free(nint cells);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool ghostty_render_state_row_cells_next(GhosttyRowCellsHandle cells);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_render_state_row_cells_get(GhosttyRowCellsHandle cells, GhosttyRenderStateRowCellsData data, void* @out);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_cell_get(ulong cell, GhosttyCellData data, void* @out);

    // ── Kitty graphics ────────────────────────────────────────────────
    // The storage handle (GhosttyKittyGraphics) and image handles are borrowed pointers,
    // valid until the next vt_write, so they stay raw nints read under the screen's lock.

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_kitty_graphics_get(nint graphics, GhosttyKittyGraphicsData data, void* @out);

    [LibraryImport(Lib)]
    internal static partial nint ghostty_kitty_graphics_image(nint graphics, uint imageId);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_kitty_graphics_image_get(nint image, GhosttyKittyImageData data, void* @out);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_kitty_graphics_placement_iterator_new(nint allocator, out GhosttyKittyPlacementIteratorHandle iterator);

    [LibraryImport(Lib)]
    internal static partial void ghostty_kitty_graphics_placement_iterator_free(nint iterator);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool ghostty_kitty_graphics_placement_next(GhosttyKittyPlacementIteratorHandle iterator);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_kitty_graphics_placement_get(GhosttyKittyPlacementIteratorHandle iterator, GhosttyKittyPlacementData data, void* @out);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_kitty_graphics_placement_viewport_pos(GhosttyKittyPlacementIteratorHandle iterator, nint image, GhosttyTerminalHandle terminal, int* col, int* row);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_kitty_graphics_placement_grid_size(GhosttyKittyPlacementIteratorHandle iterator, nint image, GhosttyTerminalHandle terminal, uint* cols, uint* rows);

    // ── Memory ────────────────────────────────────────────────────────

    [LibraryImport(Lib)]
    internal static partial void ghostty_free(nint allocator, byte* ptr, nuint len);
}
