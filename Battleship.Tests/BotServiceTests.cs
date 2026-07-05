using Battleship.Api.Domain;
using Battleship.Api.Services;

namespace Battleship.Tests;

public class BotServiceTests
{
    [Fact]
    public void PlaceFleet_AlwaysProducesLegalFleet()
    {
        for (var seed = 0; seed < 25; seed++)
        {
            var bot = new BotService(seed);
            var ships = bot.PlaceFleet(Guid.NewGuid(), ownerId: 1);

            var placements = ships
                .Select(s => new ShipPlacement(s.Row, s.Col, s.Size, s.Horizontal))
                .ToList();

            var ex = Record.Exception(() => FleetValidator.Validate(placements));
            Assert.Null(ex);
        }
    }

    [Fact]
    public void ChooseShot_TargetsNeighbour_AfterSingleHit()
    {
        var bot = new BotService(seed: 3);
        var ship = new Ship { Row = 5, Col = 5, Size = 3, Horizontal = true, HitMask = 0b001 }; // hit at F6
        var shot = new HashSet<(int, int)> { (5, 5) };

        var expected = new[] { (4, 5), (6, 5), (5, 4), (5, 6) };
        for (var i = 0; i < 20; i++)
            Assert.Contains(bot.ChooseShot(shot, new[] { ship }), expected);
    }

    [Fact]
    public void ChooseShot_ExtendsLine_AfterTwoAlignedHits()
    {
        var bot = new BotService(seed: 3);
        var ship = new Ship { Row = 5, Col = 4, Size = 4, Horizontal = true, HitMask = 0b0110 }; // hits at F6, F7
        var shot = new HashSet<(int, int)> { (5, 5), (5, 6) };

        var expected = new[] { (5, 4), (5, 7) };
        for (var i = 0; i < 20; i++)
            Assert.Contains(bot.ChooseShot(shot, new[] { ship }), expected);
    }

    [Fact]
    public void ChooseShot_NeverRepeats_AndSinksEverything()
    {
        var totalShots = 0;
        var seeds = 10;

        for (var seed = 0; seed < seeds; seed++)
        {
            var bot = new BotService(seed);
            var fleet = bot.PlaceFleet(Guid.NewGuid(), ownerId: 1);

            var alreadyShot = new HashSet<(int, int)>();
            var shots = 0;
            while (fleet.Any(s => !s.IsSunk))
            {
                var (row, col) = bot.ChooseShot(alreadyShot, fleet);
                Assert.True(alreadyShot.Add((row, col)), $"Bot repeated shot at ({row},{col}).");
                shots++;
                Assert.True(shots <= 100, "Bot needed more than 100 shots.");

                foreach (var ship in fleet)
                {
                    if (ship.TryGetCellIndex(row, col, out var index))
                    {
                        ship.HitMask |= 1 << index;
                        break;
                    }
                }
            }
            totalShots += shots;
        }

        // Hunt & target must clearly beat blind random fire (~99 shots on average).
        Assert.True(totalShots / (double)seeds < 90, $"Average shots too high: {totalShots / (double)seeds}");
    }
}
