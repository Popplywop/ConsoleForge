namespace ConsoleForge.Comparison;

/// <summary>
/// The data every framework renders, so the comparison draws the same text. Row
/// <see cref="Changed"/> is the one that changes between frames in the "changed" runs;
/// <c>flip</c> alternates between the original and the changed text so each frame differs
/// from the one before.
/// </summary>
internal static class Workloads
{
    public const int Rows = 20, Width = 80, Height = 24, Changed = 10;

    public static string Name(int i) => $"report_{i:D2}.txt";
    public static string Size(int i) => $"{(i * 37 % 900) + 100} KB";
    public static string Modified(int i) => $"2026-12-{(i % 28) + 1:D2} 1{i % 10}:{(i * 7) % 60:D2}";
    public static string ChangedName(int flip) => flip == 0 ? Name(Changed) : $"CHANGE_{Changed:D2}.bak";

    public static string Line(int i) => $"Line {i:D2} the quick brown fox jumps over the lazy dog again and again ".Substring(0, 60);
    public static string ChangedLine(int flip) =>
        flip == 0 ? Line(Changed) : "Line 10 CHANGED text with different content over here and there now ".Substring(0, 60);

    /// <summary>Foreground of text line <paramref name="i"/>: alternating orange and cyan.</summary>
    public static (byte R, byte G, byte B) Foreground(int i) =>
        i % 2 == 0 ? ((byte)255, (byte)120, (byte)80) : ((byte)80, (byte)200, (byte)255);

    /// <summary>Colour of the table's Size column.</summary>
    public static readonly (byte R, byte G, byte B) SizeColor = (80, 200, 255);

    public const int NameColumnWidth = 30, SizeColumnWidth = 12;
}

internal enum Workload { Table, Text }

/// <summary>
/// One framework drawing one workload. <see cref="Cold"/> is a full redraw of the screen;
/// <see cref="Changed"/> flips one row and draws the next frame. Both return the output the
/// framework would send to a terminal (or, for Spectre.Console, the full re-print).
/// </summary>
internal interface IFrameSource
{
    string Cold();
    string Changed();
}
