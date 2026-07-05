using Battleship.Api.Data;
using Battleship.Api.Dtos;
using Battleship.Api.Services;
using Battleship.Api.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Battleship.Api.Controllers;

[ApiController]
[Route("auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TokenService _tokens;

    public AuthController(AppDbContext db, TokenService tokens)
    {
        _db = db;
        _tokens = tokens;
    }

    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request)
    {
        var username = (request.Username ?? "").Trim();
        if (username.Length is < 3 or > 20 || !username.All(char.IsLetterOrDigit))
            throw new BadRequestException("Username must be 3-20 letters or digits.");
        if (string.Equals(username, "BOT", StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("This username is reserved.");
        if ((request.Password ?? "").Length < 6)
            throw new BadRequestException("Password must be at least 6 characters long.");
        if (await _db.Users.AnyAsync(u => u.Username == username))
            throw new ConflictException("This username is already taken.");

        var user = new Domain.User
        {
            Username = username,
            PasswordHash = PasswordHasher.Hash(request.Password!),
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created,
            new AuthResponse(user.Id, user.Username, _tokens.CreateToken(user)));
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var username = (request.Username ?? "").Trim();
        var user = await _db.Users.SingleOrDefaultAsync(u => u.Username == username && !u.IsBot);
        if (user == null || !PasswordHasher.Verify(request.Password ?? "", user.PasswordHash))
            throw new UnauthorizedException("Invalid username or password.");

        return new AuthResponse(user.Id, user.Username, _tokens.CreateToken(user));
    }
}
