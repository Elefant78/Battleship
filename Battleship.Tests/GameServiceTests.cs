using Battleship.Api.Domain;
using Battleship.Api.Services;
using Battleship.Api.Web;

namespace Battleship.Tests;

public class GameServiceTests
{
    private static (GameService Service, Api.Data.AppDbContext Db, User P1, User P2) CreatePvpGameSetup()
    {
        var db = TestHelpers.CreateDb();
        var p1 = TestHelpers.AddUser(db, "alice");
        var p2 = TestHelpers.AddUser(db, "bob");
        var service = new GameService(db, new BotService(seed: 42));
        return (service, db, p1, p2);
    }

    private static async Task<Game> StartedPvpGame(GameService service, User p1, User p2)
    {
        var game = await service.CreateGameAsync(p1.Id, "pvp");
        await service.JoinGameAsync(game.Id, p2.Id);
        await service.PlaceShipsAsync(game.Id, p1.Id, TestHelpers.ValidRequest());
        return await service.PlaceShipsAsync(game.Id, p2.Id, TestHelpers.ValidRequest());
    }

    [Fact]
    public async Task BotGame_IsReadyForPlacement_WithBotFleetAlreadyPlaced()
    {
        var db = TestHelpers.CreateDb();
        var player = TestHelpers.AddUser(db, "alice");
        var bot = TestHelpers.AddUser(db, "BOT", isBot: true);
        var service = new GameService(db, new BotService(seed: 1));

        var game = await service.CreateGameAsync(player.Id, "bot");

        Assert.Equal(GameStatus.Placement, game.Status);
        Assert.Equal(bot.Id, game.Player2Id);
        Assert.Equal(10, game.Ships.Count(s => s.OwnerId == bot.Id));
    }

    [Fact]
    public async Task PlacingBothFleets_StartsGame_WithPlayer1ToMove()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        Assert.Equal(GameStatus.InProgress, game.Status);
        Assert.Equal(p1.Id, game.CurrentPlayerId);
    }

    [Fact]
    public async Task PlacingTwice_IsRejected()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        await Assert.ThrowsAsync<ConflictException>(
            () => service.PlaceShipsAsync(game.Id, p1.Id, TestHelpers.ValidRequest()));
    }

    [Fact]
    public async Task Shoot_OutOfTurn_IsRejected()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        await Assert.ThrowsAsync<ConflictException>(
            () => service.ShootAsync(game.Id, p2.Id, "A1")); // player 1 starts
    }

    [Fact]
    public async Task Shoot_ByNonParticipant_IsRejected()
    {
        var (service, db, p1, p2) = CreatePvpGameSetup();
        var stranger = TestHelpers.AddUser(db, "mallory");
        var game = await StartedPvpGame(service, p1, p2);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => service.ShootAsync(game.Id, stranger.Id, "A1"));
    }

    [Fact]
    public async Task Shoot_SameCoordinateTwice_IsRejected()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        await service.ShootAsync(game.Id, p1.Id, "J10"); // miss
        await service.ShootAsync(game.Id, p2.Id, "J10"); // bob's turn
        await Assert.ThrowsAsync<BadRequestException>(
            () => service.ShootAsync(game.Id, p1.Id, "J10")); // alice again on same cell
    }

    [Fact]
    public async Task Shoot_ReportsMissHitAndSunk()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        // Battleship lies at A1-A4; row J is empty for bob's throw-away shots.
        var r1 = await service.ShootAsync(game.Id, p1.Id, "J1");
        Assert.Equal(ShotResult.Miss, r1.Result);
        await service.ShootAsync(game.Id, p2.Id, "J1");

        var hits = new[] { "A1", "A2", "A3" };
        var misses = new[] { "J2", "J3", "J4" };
        for (var i = 0; i < hits.Length; i++)
        {
            var hit = await service.ShootAsync(game.Id, p1.Id, hits[i]);
            Assert.Equal(ShotResult.Hit, hit.Result);
            await service.ShootAsync(game.Id, p2.Id, misses[i]);
        }

        var sunk = await service.ShootAsync(game.Id, p1.Id, "A4");
        Assert.Equal(ShotResult.Sunk, sunk.Result);
        Assert.Equal(4, sunk.SunkShipSize);
        Assert.False(sunk.GameOver);
    }

    [Fact]
    public async Task SinkingWholeFleet_EndsGame_AndBlocksFurtherShots()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        // All 20 fleet cells (alice fires at bob's identical layout).
        var targets = TestHelpers.ValidPlacements()
            .SelectMany(p => p.Cells())
            .Select(c => Coordinates.Format(c.Row, c.Col))
            .ToList();
        Assert.Equal(20, targets.Count);

        // Bob wastes his turns on the empty rows H-J.
        var wasted = new List<string>();
        foreach (var row in new[] { 'H', 'I', 'J' })
            for (var col = 1; col <= 10; col++)
                wasted.Add($"{row}{col}");

        string? winner = null;
        var wastedIdx = 0;
        foreach (var target in targets)
        {
            var res = await service.ShootAsync(game.Id, p1.Id, target);
            if (res.GameOver) { winner = res.Winner; break; }
            await service.ShootAsync(game.Id, p2.Id, wasted[wastedIdx++]);
        }

        Assert.Equal("alice", winner);
        await Assert.ThrowsAsync<ConflictException>(
            () => service.ShootAsync(game.Id, p2.Id, "A1"));

        var board = await service.GetBoardAsync(game.Id, p1.Id);
        Assert.Equal(GameStatus.Finished, board.Status);
        Assert.Equal(0, board.OpponentShipsRemaining);
    }

    [Fact]
    public async Task BotGame_BotAnswersImmediately_AndTurnReturnsToPlayer()
    {
        var db = TestHelpers.CreateDb();
        var player = TestHelpers.AddUser(db, "alice");
        TestHelpers.AddUser(db, "BOT", isBot: true);
        var service = new GameService(db, new BotService(seed: 7));

        var game = await service.CreateGameAsync(player.Id, "bot");
        await service.PlaceShipsAsync(game.Id, player.Id, TestHelpers.ValidRequest());

        var res = await service.ShootAsync(game.Id, player.Id, "J10");
        Assert.NotNull(res.BotMove);

        var board = await service.GetBoardAsync(game.Id, player.Id);
        Assert.True(board.YourTurn || board.Status == GameStatus.Finished);
    }

    [Fact]
    public async Task Board_NeverExposesOpponentShipPositions()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        var board = await service.GetBoardAsync(game.Id, p1.Id);

        // No un-sunk opponent ship may appear on the tracking grid.
        var allCells = board.TrackingGrid.SelectMany(row => row);
        Assert.DoesNotContain("S", allCells);
        Assert.DoesNotContain("X", allCells); // nothing sunk yet
    }

    [Fact]
    public async Task Board_RevealsOpponentFleet_OnlyWhenFinished()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        var before = await service.GetBoardAsync(game.Id, p2.Id);
        Assert.DoesNotContain("S", before.TrackingGrid.SelectMany(r => r));

        // Alice sinks bob's whole fleet; bob wastes shots on empty rows H-J.
        var targets = TestHelpers.ValidPlacements()
            .SelectMany(p => p.Cells())
            .Select(c => Coordinates.Format(c.Row, c.Col))
            .ToList();
        var wasted = new List<string>();
        foreach (var row in new[] { 'H', 'I', 'J' })
            for (var col = 1; col <= 10; col++)
                wasted.Add($"{row}{col}");

        var wastedIdx = 0;
        foreach (var target in targets)
        {
            var res = await service.ShootAsync(game.Id, p1.Id, target);
            if (res.GameOver) break;
            await service.ShootAsync(game.Id, p2.Id, wasted[wastedIdx++]);
        }

        // Loser bob now sees alice's surviving ships revealed as "S".
        var after = await service.GetBoardAsync(game.Id, p2.Id);
        Assert.Equal(GameStatus.Finished, after.Status);
        Assert.Contains("S", after.TrackingGrid.SelectMany(r => r));

        // Winner alice sees bob's fleet fully sunk ("X"), nothing hidden left.
        var winnerView = await service.GetBoardAsync(game.Id, p1.Id);
        Assert.Equal(20, winnerView.TrackingGrid.SelectMany(r => r).Count(c => c == "X"));
    }

    [Fact]
    public async Task Shoot_InvalidCoordinate_IsRejected()
    {
        var (service, _, p1, p2) = CreatePvpGameSetup();
        var game = await StartedPvpGame(service, p1, p2);

        await Assert.ThrowsAsync<BadRequestException>(() => service.ShootAsync(game.Id, p1.Id, "K5"));
        await Assert.ThrowsAsync<BadRequestException>(() => service.ShootAsync(game.Id, p1.Id, "A11"));
        await Assert.ThrowsAsync<BadRequestException>(() => service.ShootAsync(game.Id, p1.Id, ""));
    }
}
