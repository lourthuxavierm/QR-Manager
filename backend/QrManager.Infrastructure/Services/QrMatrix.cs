namespace QrManager.Infrastructure.Services;

public static class QrMatrix
{
    /// <summary>
    /// Removes the light border an encoder adds, whatever its width. The corner patterns touch three corners of a symbol, so
    /// its dark modules reach all four sides and their bounding box is exactly the symbol.
    /// </summary>
    public static bool[,] Trim(int size, Func<int, int, bool> isDark)
    {
        int top = size, left = size, bottom = -1, right = -1;
        for (var row = 0; row < size; row++)
            for (var column = 0; column < size; column++)
            {
                if (!isDark(row, column)) continue;
                (top, bottom) = (Math.Min(top, row), Math.Max(bottom, row));
                (left, right) = (Math.Min(left, column), Math.Max(right, column));
            }
        var side = bottom - top + 1;
        if (side < 21 || side != right - left + 1) throw new InvalidOperationException("The encoder returned an unexpected matrix.");
        var result = new bool[side, side];
        for (var row = 0; row < side; row++)
            for (var column = 0; column < side; column++) result[row, column] = isDark(row + top, column + left);
        return result;
    }
}
