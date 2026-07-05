using Battleship.Api.Data;
using Battleship.Api.Domain;
using Battleship.Api.Dtos;
using Battleship.Api.Web;
using Microsoft.EntityFrameworkCore;

namespace Battleship.Api.Services;

/// <summary>
/// Rules engine: creates games, validates every move and updates persistent state.
/// The opponent's ship positions never leave this layer.
/// </summary>
public class GameService
{
    private readonly AppDbContext _db;
    private readonly BotService _bot;

    public GameService(AppDbContext db, BotService bot)
    {
        _db = db;
        _bot = bot;
    }

    // ---------------------------------------------------------------- create/join

    public async Task<Game> CreateGameAsync(int userId, string? mode)
    {
        var gameMode = (mode ?? "bot").Trim().ToLowerInvariant() switch
        {
            "bot" => GameMode.Bot,
            "pvp" => GameMode.PvP,
            _ => throw new BadRequestException("Mode must be 'bot' or 'pvp'."),
        };

        var game = new Game
        {
            Mode = gameMode,
            Player1Id = userId,
            Status = gameMode == GameMode.Bot ? GameStatus.Placement : GameStatus.WaitingForOpponent,
        };

        if (gameMode == GameMode.Bot)
        {
            var bot = await _db.Users.SingleAsync(u => u.IsBot);
            game.Player2Id = bot.Id;
            game.Ships.AddRange(_bot.PlaceFleet(game.Id, bot.Id));
        }

        _db.Games.Add(game);
        await _db.SaveChangesAsync();
        return game;
    }

    public async Task<Game> JoinGameAsync(Guid gameId, int userId)
    {
        var game = await LoadGameAsync(gameId);
        if (game.Status != GameStatus.WaitingForOpponent)
            throw new ConflictException("This game can no longer be joined.");
        if (game.Player1Id == userId)
            throw new ConflictException("You cannot join your own game.");

        game.Player2Id = userId;
        game.Status = GameStatus.Placement;
        await _db.SaveChangesAsync();
        return game;
    }

    public async Task<List<GameSummaryDto>> ListGamesAsync(int userId)
    {
        var games = await _db.Games
            .Include(g => g.Player1).Include(g => g.Player2)
            .Where(g => g.Player1Id == userId || g.Player2Id == userId
                        || (g.Mode == GameMode.PvP && g.Status == GameStatus.WaitingForOpponent))
            .OrderByDescending(g => g.CreatedAt)
            .Take(50)
            .ToListAsync();

        return games.Select(g => new GameSummaryDto
        {
            Id = g.Id,
            Mode = g.Mode,
            Status = g.Status,
            Opponent = OpponentName(g, userId),
            YourTurn = g.CurrentPlayerId == userId,
            CreatedAt = g.CreatedAt,
        }).ToList();
    }

    // ---------------------------------------------------------------- placement

    public async Task<Game> PlaceShipsAsync(Guid gameId, int userId, PlaceShipsRequest request)
    {
        var game = await LoadGameAsync(gameId);
        EnsureParticipant(game, userId);

        if (game.Status == GameStatus.WaitingForOpponent)
            throw new ConflictException("Waiting for an opponent to join before placing ships.");
        if (game.Status != GameStatus.Placement)
            throw new ConflictException("Ships can no longer be placed in this game.");
        if (game.Ships.Any(s => s.OwnerId == userId))
            throw new ConflictException("You have already placed your ships.");

        var placements = (request.Ships ?? new List<ShipDto>()).Select(dto =>
        {
            var (row, col) = Coordinates.Parse(dto.Coordinate);
            return new ShipPlacement(row, col, dto.Size, dto.Horizontal);
        }).ToList();

        FleetValidator.Validate(placements);

        foreach (var p in placements)
        {
            game.Ships.Add(new Ship
            {
                GameId = game.Id,
                OwnerId = userId,
                Row = p.Row,
                Col = p.Col,
                Size = p.Size,
                Horizontal = p.Horizontal,
            });
        }

        var p1Placed = game.Ships.Any(s => s.OwnerId == game.Player1Id);
        var p2Placed = game.Player2Id.HasValue && game.Ships.Any(s => s.OwnerId == game.Player2Id.Value);
        if (p1Placed && p2Placed)
        {
            game.Status = GameStatus.InProgress;
            game.CurrentPlayerId = game.Player1Id;
        }

        await _db.SaveChangesAsync();
        return game;
    }

    // ---------------------------------------------------------------- shooting

    public async Task<ShootResponse> ShootAsync(Guid gameId, int userId, string coordinate)
    {
        var game = await LoadGameAsync(gameId);
        EnsureParticipant(game, userId);

        if (game.Status == GameStatus.Finished)
            throw new ConflictException("The game is already finished.");
        if (game.Status != GameStatus.InProgress)
            throw new ConflictException("The game has not started yet.");
        if (game.CurrentPlayerId != userId)
            throw new ConflictException("It is not your turn.");

        var (row, col) = Coordinates.Parse(coordinate);
        var (result, sunkSize) = ApplyShot(game, userId, row, col);

        var response = new ShootResponse
        {
            Coordinate = Coordinates.Format(row, col),
            Result = result,
            SunkShipSize = sunkSize,
            GameOver = game.Status == GameStatus.Finished,
            Winner = WinnerName(game),
        };

        // In bot games the computer answers immediately within the same request.
        if (game.Mode == GameMode.Bot
            && game.Status == GameStatus.InProgress
            && game.CurrentPlayerId == game.Player2Id)
        {
            var botId = game.Player2Id!.Value;
            var alreadyShot = game.Moves
                .Where(m => m.ShooterId == botId)
                .Select(m => (m.Row, m.Col))
                .ToHashSet();
            var playerShips = game.Ships.Where(s => s.OwnerId == game.Player1Id).ToList();

            var (botRow, botCol) = _bot.ChooseShot(alreadyShot, playerShips);
            var (botResult, botSunkSize) = ApplyShot(game, botId, botRow, botCol);

            response.BotMove = new BotMoveDto
            {
                Coordinate = Coordinates.Format(botRow, botCol),
                Result = botResult,
                SunkShipSize = botSunkSize,
            };
            response.GameOver = game.Status == GameStatus.Finished;
            response.Winner = WinnerName(game);
        }

        await _db.SaveChangesAsync();
        return response;
    }

    /// <summary>Applies a single validated shot and updates turn/win state.</summary>
    private (ShotResult Result, int? SunkSize) ApplyShot(Game game, int shooterId, int row, int col)
    {
        if (!Coordinates.InBounds(row, col))
            throw new BadRequestException("The coordinate is outside the board.");
        if (game.Moves.Any(m => m.ShooterId == shooterId && m.Row == row && m.Col == col))
            throw new BadRequestException($"{Coordinates.Format(row, col)} has already been targeted.");

        var opponentId = OpponentIdOf(game, shooterId);
        var result = ShotResult.Miss;
        int? sunkSize = null;

        foreach (var ship in game.Ships.Where(s => s.OwnerId == opponentId))
        {
            if (ship.TryGetCellIndex(row, col, out var index))
            {
                ship.HitMask |= 1 << index;
                result = ship.IsSunk ? ShotResult.Sunk : ShotResult.Hit;
                if (ship.IsSunk) sunkSize = ship.Size;
                break;
            }
        }

        game.Moves.Add(new Move
        {
            GameId = game.Id,
            ShooterId = shooterId,
            Row = row,
            Col = col,
            Result = result,
            Number = game.Moves.Count + 1,
        });

        if (game.Ships.Where(s => s.OwnerId == opponentId).All(s => s.IsSunk))
        {
            game.Status = GameStatus.Finished;
            game.WinnerId = shooterId;
            game.CurrentPlayerId = null;
        }
        else
        {
            game.CurrentPlayerId = opponentId;
        }

        return (result, sunkSize);
    }

    // ---------------------------------------------------------------- board view

    public async Task<BoardResponse> GetBoardAsync(Guid gameId, int userId)
    {
        var game = await LoadGameAsync(gameId);
        EnsureParticipant(game, userId);

        var opponentId = game.Player1Id == userId ? game.Player2Id : game.Player1Id;

        var ownGrid = EmptyGrid();
        var trackingGrid = EmptyGrid();

        var ownShips = game.Ships.Where(s => s.OwnerId == userId).ToList();
        foreach (var ship in ownShips)
        {
            var i = 0;
            foreach (var (r, c) in ship.Cells())
            {
                var hit = (ship.HitMask & (1 << i)) != 0;
                ownGrid[r][c] = ship.IsSunk ? "X" : hit ? "H" : "S";
                i++;
            }
        }
        foreach (var move in game.Moves.Where(m => m.ShooterId == opponentId && m.Result == ShotResult.Miss))
            ownGrid[move.Row][move.Col] = "M";

        foreach (var move in game.Moves.Where(m => m.ShooterId == userId))
            trackingGrid[move.Row][move.Col] = move.Result == ShotResult.Miss ? "M" : "H";

        var opponentShips = opponentId.HasValue
            ? game.Ships.Where(s => s.OwnerId == opponentId.Value).ToList()
            : new List<Ship>();
        foreach (var ship in opponentShips.Where(s => s.IsSunk))
        {
            foreach (var (r, c) in ship.Cells())
                trackingGrid[r][c] = "X"; // sunk ships are public information
        }

        // When the game is over, reveal the opponent's surviving ships.
        if (game.Status == GameStatus.Finished)
        {
            foreach (var ship in opponentShips.Where(s => !s.IsSunk))
            {
                var i = 0;
                foreach (var (r, c) in ship.Cells())
                {
                    if ((ship.HitMask & (1 << i)) == 0)
                        trackingGrid[r][c] = "S";
                    i++;
                }
            }
        }

        return new BoardResponse
        {
            GameId = game.Id,
            Mode = game.Mode,
            Status = game.Status,
            Opponent = OpponentName(game, userId),
            YourTurn = game.CurrentPlayerId == userId,
            YouPlaced = ownShips.Count > 0,
            OpponentPlaced = opponentShips.Count > 0,
            Winner = WinnerName(game),
            OwnGrid = ownGrid,
            TrackingGrid = trackingGrid,
            YourShipsRemaining = ownShips.Count(s => !s.IsSunk),
            OpponentShipsRemaining = opponentShips.Count(s => !s.IsSunk),
            OpponentSunkSizes = opponentShips.Where(s => s.IsSunk).Select(s => s.Size).OrderByDescending(s => s).ToList(),
            YourSunkSizes = ownShips.Where(s => s.IsSunk).Select(s => s.Size).OrderByDescending(s => s).ToList(),
        };
    }

    // ---------------------------------------------------------------- helpers

    private async Task<Game> LoadGameAsync(Guid gameId)
    {
        var game = await _db.Games
            .Include(g => g.Player1)
            .Include(g => g.Player2)
            .Include(g => g.Ships)
            .Include(g => g.Moves)
            .SingleOrDefaultAsync(g => g.Id == gameId);
        return game ?? throw new NotFoundException("Game not found.");
    }

    private static void EnsureParticipant(Game game, int userId)
    {
        if (game.Player1Id != userId && game.Player2Id != userId)
            throw new ForbiddenException("You are not a participant of this game.");
    }

    private static int OpponentIdOf(Game game, int userId)
    {
        if (game.Player1Id == userId) return game.Player2Id
            ?? throw new ConflictException("No opponent has joined yet.");
        return game.Player1Id;
    }

    private static string? OpponentName(Game game, int userId) =>
        game.Player1Id == userId ? game.Player2?.Username : game.Player1.Username;

    private static string? WinnerName(Game game)
    {
        if (game.WinnerId == null) return null;
        if (game.WinnerId == game.Player1Id) return game.Player1.Username;
        return game.Player2?.Username;
    }

    private static string[][] EmptyGrid()
    {
        var grid = new string[Coordinates.BoardSize][];
        for (var r = 0; r < Coordinates.BoardSize; r++)
            grid[r] = Enumerable.Repeat("", Coordinates.BoardSize).ToArray();
        return grid;
    }
}
