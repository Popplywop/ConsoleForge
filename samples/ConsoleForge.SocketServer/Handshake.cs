using System.Text;

namespace ConsoleForge.SocketServer;

/// <summary>
/// The first line a client sends: <c>TERM COLORTERM COLS ROWS</c>, separated by spaces,
/// with <c>-</c> for a variable the client does not have. Everything after the line is
/// the terminal's input.
/// </summary>
public sealed record Handshake(string? Term, string? ColorTerm, int Columns, int Rows)
{
    /// <summary>Longest line accepted, so a client cannot make the server buffer forever.</summary>
    public const int MaxLength = 256;

    /// <summary>Parses one handshake line, without its line break.</summary>
    public static bool TryParse(string line, out Handshake handshake)
    {
        handshake = null!;
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 4) return false;
        if (!int.TryParse(fields[2], out int columns) || columns is < 1 or > 1000) return false;
        if (!int.TryParse(fields[3], out int rows) || rows is < 1 or > 1000) return false;

        handshake = new Handshake(Unset(fields[0]), Unset(fields[1]), columns, rows);
        return true;

        static string? Unset(string field) => field == "-" ? null : field;
    }

    /// <summary>
    /// Reads the handshake line a byte at a time. A buffered reader would swallow the keys
    /// typed right after it, which belong to the terminal's input.
    /// </summary>
    /// <returns>The line, or null if the stream ended or the line was too long.</returns>
    public static async Task<string?> ReadLineAsync(Stream stream, CancellationToken cancellationToken)
    {
        var line = new List<byte>();
        var one = new byte[1];
        while (line.Count <= MaxLength)
        {
            if (await stream.ReadAsync(one, cancellationToken) == 0) return null;
            if (one[0] == (byte)'\n') return Encoding.UTF8.GetString([.. line]).TrimEnd('\r');
            line.Add(one[0]);
        }
        return null;
    }
}
