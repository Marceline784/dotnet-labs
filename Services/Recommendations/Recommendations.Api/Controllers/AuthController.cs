using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recommendations.Api.Auth;

namespace Recommendations.Api.Controllers;

[ApiController]
[Route("auth")]
[Produces("application/json")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    [HttpPost("register")]
    [ProducesResponseType<AuthUser>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthUser>> Register(RegisterRequest request, CancellationToken ct)
    {
        try
        {
            var user = await auth.RegisterAsync(request, ct);
            return Created($"/api/users/{user.Id}", user);
        }
        catch (AuthException ex) { return AuthProblem(ex); }
    }

    [HttpPost("login")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthTokens>> Login(LoginRequest request, CancellationToken ct)
    {
        try { return Ok(await auth.LoginAsync(request, ct)); }
        catch (AuthException ex) { return AuthProblem(ex); }
    }

    [HttpPost("refresh")]
    [ProducesResponseType<AuthTokens>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthTokens>> Refresh(RefreshRequest request, CancellationToken ct)
    {
        try { return Ok(await auth.RefreshAsync(request.RefreshToken, ct)); }
        catch (AuthException ex) { return AuthProblem(ex); }
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        await auth.RevokeAsync(request.RefreshToken, ct);
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public ActionResult<AuthUser> Me()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email");
        var name = User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("name");
        if (!long.TryParse(id, out var userId)) return Unauthorized();
        return Ok(new AuthUser(userId, email ?? "", name ?? ""));
    }

    private ObjectResult AuthProblem(AuthException ex) => Problem(statusCode: ex.StatusCode, title: ex.Message);
}
