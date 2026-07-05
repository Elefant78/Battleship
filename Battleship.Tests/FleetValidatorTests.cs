using Battleship.Api.Services;
using Battleship.Api.Web;

namespace Battleship.Tests;

public class FleetValidatorTests
{
    [Fact]
    public void Validate_AcceptsValidFleet()
    {
        var ex = Record.Exception(() => FleetValidator.Validate(TestHelpers.ValidPlacements()));
        Assert.Null(ex);
    }

    [Fact]
    public void Validate_RejectsEmptyFleet()
    {
        Assert.Throws<BadRequestException>(() => FleetValidator.Validate(new List<ShipPlacement>()));
    }

    [Fact]
    public void Validate_RejectsWrongComposition()
    {
        var ships = TestHelpers.ValidPlacements();
        ships.RemoveAt(0); // battleship missing
        Assert.Throws<BadRequestException>(() => FleetValidator.Validate(ships));
    }

    [Fact]
    public void Validate_RejectsInvalidShipSize()
    {
        var ships = TestHelpers.ValidPlacements();
        ships[0] = ships[0] with { Size = 5 };
        Assert.Throws<BadRequestException>(() => FleetValidator.Validate(ships));
    }

    [Fact]
    public void Validate_RejectsShipOutsideBoard()
    {
        var ships = TestHelpers.ValidPlacements();
        ships[0] = ships[0] with { Col = 8 }; // size 4 at column 9/10 -> overflows
        Assert.Throws<BadRequestException>(() => FleetValidator.Validate(ships));
    }

    [Fact]
    public void Validate_RejectsOverlappingShips()
    {
        var ships = TestHelpers.ValidPlacements();
        ships[1] = ships[1] with { Row = 0, Col = 2 }; // crosses the battleship at A1-A4
        Assert.Throws<BadRequestException>(() => FleetValidator.Validate(ships));
    }

    [Fact]
    public void Validate_RejectsTouchingShips()
    {
        var ships = TestHelpers.ValidPlacements();
        ships[1] = ships[1] with { Row = 1, Col = 0 }; // directly below the battleship
        Assert.Throws<BadRequestException>(() => FleetValidator.Validate(ships));
    }

    [Fact]
    public void FitsWithoutConflict_RejectsDiagonalTouch()
    {
        var placed = new List<ShipPlacement> { new(0, 0, 1, true) };
        Assert.False(FleetValidator.FitsWithoutConflict(placed, new ShipPlacement(1, 1, 1, true)));
        Assert.True(FleetValidator.FitsWithoutConflict(placed, new ShipPlacement(2, 2, 1, true)));
    }
}
