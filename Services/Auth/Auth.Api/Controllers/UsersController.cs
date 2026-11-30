using System.Security.Claims;
using Auth.Api.Contracts;
using Auth.Api.Data;
using Auth.Api.Models;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers;

[ApiController]
[Route("users")]
[Authorize]
[Produces("application/json")]
public sealed class UsersController(
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    ApplicationDbContext db,
    RefreshTokenService refreshTokens) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<IEnumerable<UserDto>>> List(CancellationToken ct)
    {
        var list = await users.Users.OrderBy(u => u.UserName).ToListAsync(ct);
        var result = new List<UserDto>();
        foreach (var u in list) result.Add(ToDto(u, await users.GetRolesAsync(u)));
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<UserDto>> Get(string id)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFound() : Ok(ToDto(user, await users.GetRolesAsync(user)));
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<UserDto>> Update(string id, UpdateUserRequest request)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        user.FullName = request.FullName ?? user.FullName;
        user.PhoneNumber = request.PhoneNumber ?? user.PhoneNumber;
        await users.UpdateAsync(user);
        return Ok(ToDto(user, await users.GetRolesAsync(user)));
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        await users.DeleteAsync(user);
        return NoContent();
    }

    [HttpGet("{id}/refresh-tokens")]
    public async Task<ActionResult<IEnumerable<RefreshTokenDto>>> RefreshTokens(string id, CancellationToken ct)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var tokens = await db.RefreshTokens.Where(t => t.UserId == id).OrderByDescending(t => t.CreatedAt).ToListAsync(ct);
        return Ok(tokens.Select(t => new RefreshTokenDto(t.Id, t.CreatedAt, t.ExpiresAt, t.RevokedAt, t.IsActive, t.CreatedByIp)));
    }

    [HttpGet("{id}/roles")]
    public async Task<ActionResult<IEnumerable<string>>> GetRoles(string id)
    {
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFound() : Ok(await users.GetRolesAsync(user));
    }

    [HttpPost("{id}/roles")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AddRole(string id, RoleRequest request)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (!await roles.RoleExistsAsync(request.Role)) return Problem(statusCode: 400, title: $"Role '{request.Role}' does not exist");
        var result = await users.AddToRoleAsync(user, request.Role);
        return result.Succeeded ? NoContent() : Problem(statusCode: 400, title: string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    [HttpDelete("{id}/roles/{role}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RemoveRole(string id, string role)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        var result = await users.RemoveFromRoleAsync(user, role);
        return result.Succeeded ? NoContent() : Problem(statusCode: 400, title: string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    /// <summary>Owner-endpoints: userId з токена збігається з {id}, або користувач має роль Admin.</summary>
    private bool IsOwnerOrAdmin(string id) =>
        User.IsInRole(Roles.Admin) || (User.FindFirstValue("userId") ?? User.FindFirstValue("sub")) == id;

    private static UserDto ToDto(ApplicationUser u, IEnumerable<string> userRoles) =>
        new(u.Id, u.UserName!, u.Email, u.EmailConfirmed, u.FullName, userRoles.ToList());
}
