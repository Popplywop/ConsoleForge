namespace ConsoleForge.Layout;

/// <summary>An absolute terminal region (col, row, width, height).</summary>
public readonly record struct Region(int Col, int Row, int Width, int Height)
{
    /// <summary>The part of this region inside <paramref name="other"/>; zero-sized when there is none.</summary>
    internal Region Intersect(Region other)
    {
        int col = Math.Max(Col, other.Col), row = Math.Max(Row, other.Row);
        return new Region(col, row,
            Math.Max(0, Math.Min(Col + Width,  other.Col + other.Width)  - col),
            Math.Max(0, Math.Min(Row + Height, other.Row + other.Height) - row));
    }

    /// <summary>Whether the cell at (<paramref name="col"/>, <paramref name="row"/>) is in this region.</summary>
    internal bool Contains(int col, int row) =>
        col >= Col && col < Col + Width && row >= Row && row < Row + Height;
}
