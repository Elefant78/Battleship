using Battleship.Api.Domain;

namespace Battleship.Api.Services;

/// <summary>
/// Computer opponent: random (legal) fleet placement and a hunt &amp; target
/// shooting strategy. Hunt mode fires in a checkerboard pattern; after a hit
/// the bot switches to target mode and works along the wounded ship until it sinks.
/// </summary>
public class BotService
{
    private readonly Random _rng;
    private readonly object _lock = new();

    public BotService() : this(Environment.TickCount) { }
    public BotService(int seed) => _rng = new Random(seed);

    /// <summary>Randomly places a full legal fleet for the given owner.</summary>
    public List<Ship> PlaceFleet(Guid gameId, int ownerId)
    {
        lock (_lock)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                var placements = TryRandomFleet();
                if (placements == null) continue;

                return placements.Select(p => new Ship
                {
                    GameId = gameId,
                    OwnerId = ownerId,
                    Row = p.Row,
                    Col = p.Col,
                    Size = p.Size,
                    Horizontal = p.Horizontal,
                }).ToList();
            }
            throw new InvalidOperationException("Bot failed to place a legal fleet.");
        }
    }

    private List<ShipPlacement>? TryRandomFleet()
    {
        var placed = new List<ShipPlacement>();
        foreach (var size in FleetValidator.AllSizes)
        {
            var success = false;
            for (var i = 0; i < 200; i++)
            {
                var horizontal = _rng.Next(2) == 0;
                var row = _rng.Next(horizontal ? Coordinates.BoardSize : Coordinates.BoardSize - size + 1);
                var col = _rng.Next(horizontal ? Coordinates.BoardSize - size + 1 : Coordinates.BoardSize);
                var candidate = new ShipPlacement(row, col, size, horizontal);

                if (FleetValidator.FitsWithoutConflict(placed, candidate))
                {
                    placed.Add(candidate);
                    success = true;
                    break;
                }
            }
            if (!success) return null;
        }
        return placed;
    }

    /// <summary>
    /// Picks the bot's next shot. <paramref name="alreadyShot"/> are the cells the
    /// bot has fired at before; <paramref name="opponentShips"/> is the opponent's
    /// fleet (used to find wounded-but-not-sunk ships to finish off).
    /// </summary>
    public (int Row, int Col) ChooseShot(IReadOnlySet<(int Row, int Col)> alreadyShot, IReadOnlyList<Ship> opponentShips)
    {
        lock (_lock)
        {
            var candidates = TargetCandidates(alreadyShot, opponentShips);
            if (candidates.Count > 0)
                return candidates[_rng.Next(candidates.Count)];

            // Hunt mode: checkerboard pattern first (every ship >= size 2 crosses it).
            var unshot = AllCells().Where(c => !alreadyShot.Contains(c)).ToList();
            var parity = unshot.Where(c => (c.Row + c.Col) % 2 == 0).ToList();
            var pool = parity.Count > 0 ? parity : unshot;
            if (pool.Count == 0)
                throw new InvalidOperationException("No cells left to shoot at.");
            return pool[_rng.Next(pool.Count)];
        }
    }

    private static List<(int Row, int Col)> TargetCandidates(
        IReadOnlySet<(int Row, int Col)> alreadyShot, IReadOnlyList<Ship> opponentShips)
    {
        var candidates = new List<(int, int)>();

        foreach (var ship in opponentShips.Where(s => !s.IsSunk && s.HitMask != 0))
        {
            var hits = ship.HitCells().ToList();

            if (hits.Count >= 2)
            {
                // The ship's orientation is known: extend the line at both ends.
                if (hits[0].Row == hits[1].Row)
                {
                    var row = hits[0].Row;
                    var minCol = hits.Min(h => h.Col);
                    var maxCol = hits.Max(h => h.Col);
                    AddIfFree(candidates, alreadyShot, row, minCol - 1);
                    AddIfFree(candidates, alreadyShot, row, maxCol + 1);
                }
                else
                {
                    var col = hits[0].Col;
                    var minRow = hits.Min(h => h.Row);
                    var maxRow = hits.Max(h => h.Row);
                    AddIfFree(candidates, alreadyShot, minRow - 1, col);
                    AddIfFree(candidates, alreadyShot, maxRow + 1, col);
                }
            }

            if (candidates.Count == 0)
            {
                // Single hit (or line ends blocked): try the four orthogonal neighbours.
                foreach (var (row, col) in hits)
                {
                    AddIfFree(candidates, alreadyShot, row - 1, col);
                    AddIfFree(candidates, alreadyShot, row + 1, col);
                    AddIfFree(candidates, alreadyShot, row, col - 1);
                    AddIfFree(candidates, alreadyShot, row, col + 1);
                }
            }
        }
        return candidates;
    }

    private static void AddIfFree(List<(int, int)> list, IReadOnlySet<(int Row, int Col)> alreadyShot, int row, int col)
    {
        if (Coordinates.InBounds(row, col) && !alreadyShot.Contains((row, col)))
            list.Add((row, col));
    }

    private static IEnumerable<(int Row, int Col)> AllCells()
    {
        for (var r = 0; r < Coordinates.BoardSize; r++)
        for (var c = 0; c < Coordinates.BoardSize; c++)
            yield return (r, c);
    }
}
