using Battleship.Api.Domain;
using Battleship.Api.Web;

namespace Battleship.Api.Services;

/// <summary>A single requested ship position (zero-based bow cell).</summary>
public record ShipPlacement(int Row, int Col, int Size, bool Horizontal)
{
    public IEnumerable<(int Row, int Col)> Cells()
    {
        for (var i = 0; i < Size; i++)
            yield return Horizontal ? (Row, Col + i) : (Row + i, Col);
    }
}

/// <summary>
/// Validates a complete fleet: correct composition, inside the 10x10 board,
/// no overlaps and no touching ships (not even diagonally).
/// </summary>
public static class FleetValidator
{
    /// <summary>Required fleet: size -> count (1x4, 2x3, 3x2, 4x1).</summary>
    public static readonly IReadOnlyDictionary<int, int> RequiredFleet = new Dictionary<int, int>
    {
        [4] = 1,
        [3] = 2,
        [2] = 3,
        [1] = 4,
    };

    /// <summary>All ship sizes to place, largest first.</summary>
    public static IReadOnlyList<int> AllSizes { get; } =
        RequiredFleet.OrderByDescending(kv => kv.Key)
                     .SelectMany(kv => Enumerable.Repeat(kv.Key, kv.Value))
                     .ToList();

    public static void Validate(IReadOnlyList<ShipPlacement> ships)
    {
        if (ships == null || ships.Count == 0)
            throw new BadRequestException("No ships were provided.");

        var actual = ships.GroupBy(s => s.Size).ToDictionary(g => g.Key, g => g.Count());
        foreach (var (size, count) in RequiredFleet)
        {
            actual.TryGetValue(size, out var have);
            if (have != count)
                throw new BadRequestException(
                    $"Fleet composition is invalid: expected {count} ship(s) of size {size}, got {have}.");
        }
        if (actual.Keys.Any(size => !RequiredFleet.ContainsKey(size)))
            throw new BadRequestException("Fleet contains a ship of an invalid size.");

        var placed = new List<ShipPlacement>();
        foreach (var ship in ships)
        {
            if (ship.Cells().Any(c => !Coordinates.InBounds(c.Row, c.Col)))
                throw new BadRequestException(
                    $"Ship of size {ship.Size} at {Coordinates.Format(ship.Row, ship.Col)} does not fit on the board.");

            if (!FitsWithoutConflict(placed, ship))
                throw new BadRequestException(
                    $"Ship of size {ship.Size} at {Coordinates.Format(ship.Row, ship.Col)} overlaps or touches another ship.");

            placed.Add(ship);
        }
    }

    /// <summary>True if <paramref name="candidate"/> neither overlaps nor touches any already placed ship.</summary>
    public static bool FitsWithoutConflict(IReadOnlyList<ShipPlacement> placed, ShipPlacement candidate)
    {
        var occupied = new HashSet<(int, int)>(placed.SelectMany(p => p.Cells()));
        foreach (var (row, col) in candidate.Cells())
        {
            for (var dr = -1; dr <= 1; dr++)
            for (var dc = -1; dc <= 1; dc++)
            {
                if (occupied.Contains((row + dr, col + dc)))
                    return false;
            }
        }
        return true;
    }
}
