using Battleship.Api.Domain;

namespace Battleship.Api.Dtos;

// ---- Auth ----
public record RegisterRequest(string Username, string Password);
public record LoginRequest(string Username, string Password);
public record AuthResponse(int UserId, string Username, string Token);

// ---- Game setup ----
public record CreateGameRequest(string Mode); // "bot" | "pvp"
public record ShipDto(string Coordinate, int Size, bool Horizontal);
public record PlaceShipsRequest(List<ShipDto> Ships);

// ---- Playing ----
public record ShootRequest(string Coordinate);

public class BotMoveDto
{
    public string Coordinate { get; set; } = "";
    public ShotResult Result { get; set; }
    public int? SunkShipSize { get; set; }
}

public class ShootResponse
{
    public string Coordinate { get; set; } = "";
    public ShotResult Result { get; set; }
    public int? SunkShipSize { get; set; }
    public bool GameOver { get; set; }
    public string? Winner { get; set; }
    public BotMoveDto? BotMove { get; set; }
}

// ---- Board / status ----
public class GameSummaryDto
{
    public Guid Id { get; set; }
    public GameMode Mode { get; set; }
    public GameStatus Status { get; set; }
    public string? Opponent { get; set; }
    public bool YourTurn { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class BoardResponse
{
    public Guid GameId { get; set; }
    public GameMode Mode { get; set; }
    public GameStatus Status { get; set; }
    public string? Opponent { get; set; }
    public bool YourTurn { get; set; }
    public bool YouPlaced { get; set; }
    public bool OpponentPlaced { get; set; }
    public string? Winner { get; set; }

    /// <summary>Your own 10x10 grid: "" water, "S" ship, "H" hit ship, "X" sunk ship, "M" opponent miss.</summary>
    public string[][] OwnGrid { get; set; } = Array.Empty<string[]>();

    /// <summary>Shots you fired at the opponent: "" unknown, "M" miss, "H" hit, "X" sunk.</summary>
    public string[][] TrackingGrid { get; set; } = Array.Empty<string[]>();

    public int YourShipsRemaining { get; set; }
    public int OpponentShipsRemaining { get; set; }
    public List<int> OpponentSunkSizes { get; set; } = new();
    public List<int> YourSunkSizes { get; set; } = new();
}
