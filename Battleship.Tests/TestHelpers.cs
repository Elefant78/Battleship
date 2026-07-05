using Battleship.Api.Data;
using Battleship.Api.Domain;
using Battleship.Api.Dtos;
using Battleship.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Battleship.Tests;

/// <summary>Shared helpers: in-memory SQLite context, users and a known-valid fleet.</summary>
public static class TestHelpers
{
    /// <summary>A valid fleet layout (no overlaps, nothing touches).</summary>
    public static readonly (string Coord, int Size, bool Horizontal)[] ValidFleet =
    {
        ("A1", 4, true),
        ("A6", 3, true),
        ("C1", 3, true),
        ("C5", 2, true),
        ("C8", 2, true),
        ("E1", 2, true),
        ("E4", 1, true),
        ("E6", 1, true),
        ("E8", 1, true),
        ("G1", 1, true),
    };

    public static List<ShipPlacement> ValidPlacements() =>
        ValidFleet.Select(s =>
        {
            var (row, col) = Coordinates.Parse(s.Coord);
            return new ShipPlacement(row, col, s.Size, s.Horizontal);
        }).ToList();

    public static PlaceShipsRequest ValidRequest() =>
        new(ValidFleet.Select(s => new ShipDto(s.Coord, s.Size, s.Horizontal)).ToList());

    /// <summary>Creates an isolated in-memory SQLite database (connection kept open by EF).</summary>
    public static AppDbContext CreateDb()
    {
        var connection = new SqliteConnection("Filename=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    public static User AddUser(AppDbContext db, string name, bool isBot = false)
    {
        var user = new User { Username = name, PasswordHash = "x", IsBot = isBot };
        db.Users.Add(user);
        db.SaveChanges();
        return user;
    }
}
