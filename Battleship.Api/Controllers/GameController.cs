using System.Security.Claims;
using Battleship.Api.Dtos;
using Battleship.Api.Services;
using Battleship.Api.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Battleship.Api.Controllers;

[ApiController]
[Authorize]
[Route("game")]
public class GameController : ControllerBase
{
    private readonly GameService _games;

    public GameController(GameService games) => _games = games;

    private int UserId
    {
        get
        {
            var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            return int.TryParse(id, out var userId)
                ? userId
                : throw new UnauthorizedException("Invalid token.");
        }
    }

    /// <summary>Starts a new game against the bot ("bot") or an open PvP game ("pvp").</summary>
    [HttpPost("create")]
    public async Task<ActionResult<GameSummaryDto>> Create(CreateGameRequest request)
    {
        var game = await _games.CreateGameAsync(UserId, request.Mode);
        return StatusCode(StatusCodes.Status201Created, new GameSummaryDto
        {
            Id = game.Id,
            Mode = game.Mode,
            Status = game.Status,
            Opponent = game.Player2?.Username,
            YourTurn = false,
            CreatedAt = game.CreatedAt,
        });
    }

    /// <summary>Joins an open PvP game.</summary>
    [HttpPost("{id:guid}/join")]
    public async Task<ActionResult<GameSummaryDto>> Join(Guid id)
    {
        var game = await _games.JoinGameAsync(id, UserId);
        return new GameSummaryDto { Id = game.Id, Mode = game.Mode, Status = game.Status };
    }

    /// <summary>Lists your games plus open PvP games.</summary>
    [HttpGet]
    public Task<List<GameSummaryDto>> List() => _games.ListGamesAsync(UserId);

    /// <summary>Places your complete fleet (only once, fully validated).</summary>
    [HttpPost("{id:guid}/place-ships")]
    public async Task<ActionResult<BoardResponse>> PlaceShips(Guid id, PlaceShipsRequest request)
    {
        await _games.PlaceShipsAsync(id, UserId, request);
        return await _games.GetBoardAsync(id, UserId);
    }

    /// <summary>Fires at a coordinate like "B4" and returns Miss, Hit or Sunk.</summary>
    [HttpPost("{id:guid}/shoot")]
    public Task<ShootResponse> Shoot(Guid id, ShootRequest request) =>
        _games.ShootAsync(id, UserId, request.Coordinate);

    /// <summary>Returns your own board and your shots - never the opponent's ships.</summary>
    [HttpGet("{id:guid}/board")]
    public Task<BoardResponse> Board(Guid id) => _games.GetBoardAsync(id, UserId);
}
