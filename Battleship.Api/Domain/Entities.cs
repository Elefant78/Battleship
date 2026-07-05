using System.Numerics;

namespace Battleship.Api.Domain;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsBot { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum GameMode { Bot, PvP }

public enum GameStatus { WaitingForOpponent, Placement, InProgress, Finished }

public enum ShotResult { Miss, Hit, Sunk }

public class Game
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public GameMode Mode { get; set; }
    public GameStatus Status { get; set; }
    public int Player1Id { get; set; }
    public int? Player2Id { get; set; }
    public int? CurrentPlayerId { get; set; }
    public int? WinnerId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User Player1 { get; set; } = null!;
    public User? Player2 { get; set; }
    public List<Ship> Ships { get; set; } = new();
    public List<Move> Moves { get; set; } = new();
}

public class Ship
{
    public int Id { get; set; }
    public Guid GameId { get; set; }
    public int OwnerId { get; set; }
    public int Size { get; set; }
    public int Row { get; set; }
    public int Col { get; set; }
    public bool Horizontal { get; set; }

    /// <summary>Bitmask of hit segments (bit i = i-th cell from bow).</summary>
    public int HitMask { get; set; }

    public bool IsSunk => HitMask == (1 << Size) - 1;
    public int Hits => BitOperations.PopCount((uint)HitMask);

    public IEnumerable<(int Row, int Col)> Cells()
    {
        for (var i = 0; i < Size; i++)
            yield return Horizontal ? (Row, Col + i) : (Row + i, Col);
    }

    public IEnumerable<(int Row, int Col)> HitCells()
    {
        var i = 0;
        foreach (var cell in Cells())
        {
            if ((HitMask & (1 << i)) != 0) yield return cell;
            i++;
        }
    }

    public bool TryGetCellIndex(int row, int col, out int index)
    {
        index = -1;
        var i = 0;
        foreach (var (r, c) in Cells())
        {
            if (r == row && c == col) { index = i; return true; }
            i++;
        }
        return false;
    }
}

public class Move
{
    public int Id { get; set; }
    public Guid GameId { get; set; }
    public int ShooterId { get; set; }
    public int Number { get; set; }
    public int Row { get; set; }
    public int Col { get; set; }
    public ShotResult Result { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
