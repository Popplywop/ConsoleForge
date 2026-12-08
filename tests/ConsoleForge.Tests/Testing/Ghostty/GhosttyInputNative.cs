using System.Runtime.InteropServices;

namespace ConsoleForge.Testing.Ghostty;

// Bindings for ghostty's key and mouse encoders (ghostty/vt/key/*.h, ghostty/vt/mouse/*.h):
// they turn a key press or a mouse event into the bytes a real terminal would send, given
// the modes the application has set on it.

/// <summary><c>GhosttyKey</c>: a physical key (W3C UI Events code). Only those the tests use.</summary>
internal enum GhosttyKey
{
    Digit1 = 7,
    A = 20, C = 22, Q = 36, X = 43,
    Backspace = 53,
    Enter = 58,
    Space = 63,
    Tab = 64,
    Delete = 68, End = 69, Home = 71, Insert = 72, PageDown = 73, PageUp = 74,
    ArrowDown = 75, ArrowLeft = 76, ArrowRight = 77, ArrowUp = 78,
    Escape = 120,
    F1 = 121, F5 = 125, F12 = 132,
}

/// <summary><c>GhosttyKeyAction</c>.</summary>
internal enum GhosttyKeyAction { Release = 0, Press = 1, Repeat = 2 }

/// <summary><c>GhosttyMods</c> bits.</summary>
[Flags]
internal enum GhosttyMods : ushort { None = 0, Shift = 1 << 0, Ctrl = 1 << 1, Alt = 1 << 2, Super = 1 << 3 }

/// <summary><c>GhosttyMouseAction</c>.</summary>
internal enum GhosttyMouseAction { Press = 0, Release = 1, Motion = 2 }

/// <summary><c>GhosttyMouseButton</c>. Four and five are the wheel.</summary>
internal enum GhosttyMouseButton { Unknown = 0, Left = 1, Right = 2, Middle = 3, Four = 4, Five = 5 }

/// <summary><c>GhosttyMouseEncoderOption</c>.</summary>
internal enum GhosttyMouseEncoderOption { Event = 1, Format = 2, Size = 3, AnyButtonPressed = 4, TrackLastCell = 5 }

/// <summary><c>GhosttyMousePosition</c>: surface-space pixels.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GhosttyMousePosition
{
    public float X;
    public float Y;
}

/// <summary><c>GhosttyMouseEncoderSize</c>, a sized struct: <see cref="Size"/> must be its own size.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GhosttyMouseEncoderSize
{
    public nuint Size;
    public uint ScreenWidth, ScreenHeight, CellWidth, CellHeight;
    public uint PaddingTop, PaddingBottom, PaddingRight, PaddingLeft;
}

/// <summary>Owns a <c>GhosttyKeyEvent</c>.</summary>
internal sealed class GhosttyKeyEventHandle() : SafeHandle(IntPtr.Zero, ownsHandle: true)
{
    public override bool IsInvalid => handle == IntPtr.Zero;
    protected override bool ReleaseHandle() { GhosttyNative.ghostty_key_event_free(handle); return true; }
}

/// <summary>Owns a <c>GhosttyKeyEncoder</c>.</summary>
internal sealed class GhosttyKeyEncoderHandle() : SafeHandle(IntPtr.Zero, ownsHandle: true)
{
    public override bool IsInvalid => handle == IntPtr.Zero;
    protected override bool ReleaseHandle() { GhosttyNative.ghostty_key_encoder_free(handle); return true; }
}

/// <summary>Owns a <c>GhosttyMouseEvent</c>.</summary>
internal sealed class GhosttyMouseEventHandle() : SafeHandle(IntPtr.Zero, ownsHandle: true)
{
    public override bool IsInvalid => handle == IntPtr.Zero;
    protected override bool ReleaseHandle() { GhosttyNative.ghostty_mouse_event_free(handle); return true; }
}

/// <summary>Owns a <c>GhosttyMouseEncoder</c>.</summary>
internal sealed class GhosttyMouseEncoderHandle() : SafeHandle(IntPtr.Zero, ownsHandle: true)
{
    public override bool IsInvalid => handle == IntPtr.Zero;
    protected override bool ReleaseHandle() { GhosttyNative.ghostty_mouse_encoder_free(handle); return true; }
}

internal static unsafe partial class GhosttyNative
{
    // ── Key events and encoder ────────────────────────────────────────

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_event_new(nint allocator, out GhosttyKeyEventHandle @event);

    [LibraryImport(Lib)]
    internal static partial void ghostty_key_event_free(nint @event);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_event_set_action(GhosttyKeyEventHandle @event, GhosttyKeyAction action);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_event_set_key(GhosttyKeyEventHandle @event, GhosttyKey key);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_event_set_mods(GhosttyKeyEventHandle @event, GhosttyMods mods);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_event_set_utf8(GhosttyKeyEventHandle @event, GhosttyString utf8);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_event_set_unshifted_codepoint(GhosttyKeyEventHandle @event, uint codepoint);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_encoder_new(nint allocator, out GhosttyKeyEncoderHandle encoder);

    [LibraryImport(Lib)]
    internal static partial void ghostty_key_encoder_free(nint encoder);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_encoder_set_from_terminal(GhosttyKeyEncoderHandle encoder, GhosttyTerminalHandle terminal);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_key_encoder_encode(GhosttyKeyEncoderHandle encoder, GhosttyKeyEventHandle @event, byte* buf, nuint bufLen, out nuint written);

    // ── Mouse events and encoder ──────────────────────────────────────

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_event_new(nint allocator, out GhosttyMouseEventHandle @event);

    [LibraryImport(Lib)]
    internal static partial void ghostty_mouse_event_free(nint @event);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_event_set_action(GhosttyMouseEventHandle @event, GhosttyMouseAction action);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_event_set_button(GhosttyMouseEventHandle @event, GhosttyMouseButton button);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_event_clear_button(GhosttyMouseEventHandle @event);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_event_set_mods(GhosttyMouseEventHandle @event, GhosttyMods mods);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_event_set_position(GhosttyMouseEventHandle @event, GhosttyMousePosition position);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_encoder_new(nint allocator, out GhosttyMouseEncoderHandle encoder);

    [LibraryImport(Lib)]
    internal static partial void ghostty_mouse_encoder_free(nint encoder);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_encoder_set(GhosttyMouseEncoderHandle encoder, GhosttyMouseEncoderOption option, void* value);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_encoder_set_from_terminal(GhosttyMouseEncoderHandle encoder, GhosttyTerminalHandle terminal);

    [LibraryImport(Lib)]
    internal static partial GhosttyResult ghostty_mouse_encoder_encode(GhosttyMouseEncoderHandle encoder, GhosttyMouseEventHandle @event, byte* buf, nuint bufLen, out nuint written);
}
