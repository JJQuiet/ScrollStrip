namespace ScrollStrip;

internal static class PadZones
{
    internal const int Columns = 40, Rows = 24, CellCount = Columns * Rows;
    internal const char Pointer = 'P', Vertical = 'V', Horizontal = 'H', AcrossVertical = 'A';

    internal static bool Valid(string? map) => map is { Length: CellCount }
        && map.All(c => c is Pointer or Vertical or Horizontal or AcrossVertical);

    internal static int Cell(double position, int count) =>
        Math.Min(count - 1, (int)(Math.Clamp(position, 0, 1) * count));

    internal static char At(string? map, double x, double y)
    {
        if (map?.Length != Columns * Rows || !double.IsFinite(x) || !double.IsFinite(y)) return Pointer;
        return map[Cell(y, Rows) * Columns + Cell(x, Columns)];
    }

    internal static string FromPrevious(AppSettings settings)
    {
        var cells = new char[Columns * Rows];
        for (int row = 0; row < Rows; row++)
        for (int column = 0; column < Columns; column++)
        {
            double x = (column + 0.5) / Columns, y = (row + 0.5) / Rows;
            char kind = Pointer;
            if (settings.WholePad) kind = Vertical;
            else if (settings.TopEdgeEnabled && y <= settings.TopEdgeHeightPct / 100.0) kind = AcrossVertical;
            else if ((settings.LeftEdgeEnabled && x <= settings.RightEdgeWidthPct / 100.0) ||
                     (settings.RightEdgeEnabled && x >= 1 - settings.RightEdgeWidthPct / 100.0)) kind = Vertical;
            else if (settings.BottomEdgeEnabled && y >= 1 - settings.BottomEdgeHeightPct / 100.0) kind = Horizontal;
            cells[row * Columns + column] = kind;
        }
        return new string(cells);
    }

    internal static string Fill(string map, int x1, int y1, int x2, int y2, char kind)
    {
        var cells = map.ToCharArray();
        for (int y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++)
            Array.Fill(cells, kind, y * Columns + Math.Min(x1, x2), Math.Abs(x1 - x2) + 1);
        return new string(cells);
    }
}
