using Battleship.Api.Web;

namespace Battleship.Api.Domain;

/// <summary>Converts between "B4"-style coordinates and zero-based (row, col) pairs.</summary>
public static class Coordinates
{
    public const int BoardSize = 10;

    /// <summary>Parses e.g. "B4" (letter = row A-J, number = column 1-10).</summary>
    public static (int Row, int Col) Parse(string? coordinate)
    {
        var value = coordinate?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(value) || value.Length < 2 || value.Length > 3)
            throw new BadRequestException($"Invalid coordinate '{coordinate}'. Expected format like 'B4'.");

        var row = value[0] - 'A';
        if (row is < 0 or >= BoardSize || !int.TryParse(value[1..], out var number) || number is < 1 or > BoardSize)
            throw new BadRequestException($"Invalid coordinate '{coordinate}'. Rows are A-J, columns 1-10.");

        return (row, number - 1);
    }

    public static string Format(int row, int col) => $"{(char)('A' + row)}{col + 1}";

    public static bool InBounds(int row, int col) =>
        row >= 0 && row < BoardSize && col >= 0 && col < BoardSize;
}
