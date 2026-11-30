using Platform.ServiceDefaults.Security;
using Microsoft.AspNetCore.Mvc;
using Recommendations.Api.IntegrationEvents;
using Recommendations.Bll.Dtos;
using Recommendations.Bll.Services;

namespace Recommendations.Api.Controllers;

/// <summary>Користувачі та їхні профілі (місто й координати для автоматичної погоди).</summary>
[ApiController]
[Route("api/users")]
[Produces("application/json")]
public class UsersController(IUserService users, UserEventsPublisher userEvents) : ControllerBase
{
    [HttpGet]
    [RequirePermission("recommendations:read")]
    [ProducesResponseType<IReadOnlyList<UserDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> GetAll(CancellationToken ct)
        => Ok(await users.GetAllAsync(ct));

    [HttpGet("{id:long}")]
    [RequirePermission("recommendations:read")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserDto>> GetById(long id, CancellationToken ct)
        => Ok(await users.GetAsync(id, ct));

    [HttpPost]
    [RequirePermission("recommendations:create")]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserDto>> Create(CreateUserDto input, CancellationToken ct)
    {
        var created = await users.CreateAsync(input, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpDelete("{id:long}")]
    [RequirePermission("recommendations:delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        await users.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Змінює ім'я й публікує UserDisplayNameChanged: Відгуки оновлюють свої копії (Лаб. 08).</summary>
    [HttpPut("{id:long}/display-name")]
    [RequirePermission("recommendations:update")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserDto>> Rename(long id, RenameUserDto input, CancellationToken ct)
    {
        var before = await users.GetAsync(id, ct);
        var after = await users.RenameAsync(id, input, ct);                       // 1) зміну збережено
        if (before.DisplayName != after.DisplayName)
            await userEvents.DisplayNameChangedAsync(id, before.DisplayName, after.DisplayName, ct);   // 2) лише тоді подія
        return Ok(after);
    }

    [HttpGet("{id:long}/profile")]
    [RequirePermission("recommendations:read")]
    [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileDto>> GetProfile(long id, CancellationToken ct)
        => Ok(await users.GetProfileAsync(id, ct));

    [HttpPut("{id:long}/profile")]
    [RequirePermission("recommendations:update")]
    [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileDto>> SaveProfile(long id, SaveUserProfileDto input, CancellationToken ct)
        => Ok(await users.SaveProfileAsync(id, input, ct));
}
