using System.Security.Claims;
using Auth.Api.Contracts;
using Auth.Api.Models;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Auth.Api.Controllers;

[ApiController]
[Route("auth")]
[Produces("application/json")]
public sealed class AuthController(
    UserManager<ApplicationUser> users,
    IJwtTokenService jwt,
    RefreshTokenService refreshTokens,
    IEmailService email,
    DevMailbox mailbox,
    IWebHostEnvironment env,
    ILogger<AuthController> logger) : ControllerBase
{
    private const string RefreshCookie = "refreshToken";

    // ---------- реєстрація та підтвердження email ----------

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var user = new ApplicationUser { UserName = request.Username, Email = request.Email };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded) return ValidationProblem(Errors(result));

        await users.AddToRoleAsync(user, Roles.User);   // роль User автоматично
        await SendVerificationAsync(user, ct);
        logger.LogInformation("User {UserId} registered ({UserName})", user.Id, user.UserName);
        return Created($"/users/{user.Id}", new { user.Id, user.UserName, user.Email, message = "Confirm your email (see mock mailbox in Development)" });
    }

    [AllowAnonymous]
    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request)
    {
        var user = await users.FindByIdAsync(request.UserId);
        if (user is null) return Problem(statusCode: 400, title: "Invalid confirmation request");
        var result = await users.ConfirmEmailAsync(user, request.Token);   // токен одноразовий і має термін дії
        return result.Succeeded ? Ok(new { message = "Email confirmed" }) : ValidationProblem(Errors(result));
    }

    [AllowAnonymous]
    [HttpPost("resend-verification")]
    public async Task<IActionResult> ResendVerification(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is not null && !user.EmailConfirmed) await SendVerificationAsync(user, ct);
        return Ok(new { message = "If the account exists and is not confirmed, a new email was sent" });
    }

    // ---------- вхід, refresh, вихід ----------

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var user = await users.FindByNameAsync(request.UsernameOrEmail) ?? await users.FindByEmailAsync(request.UsernameOrEmail);
        if (user is null) return Problem(statusCode: 401, title: "Invalid credentials");
        if (await users.IsLockedOutAsync(user)) return Problem(statusCode: 423, title: "Account is locked, try again later");

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);   // lockout після 5 невдалих спроб
            return Problem(statusCode: 401, title: "Invalid credentials");
        }
        if (!user.EmailConfirmed) return Problem(statusCode: 403, title: "Email is not confirmed");

        await users.ResetAccessFailedCountAsync(user);
        return Ok(await CreateSessionAsync(user, ct));
    }

    [AllowAnonymous]
    [HttpPost("refresh-token")]
    public async Task<IActionResult> Refresh(TokenRequest? request, CancellationToken ct)
    {
        var raw = request?.RefreshToken ?? Request.Cookies[RefreshCookie];
        if (string.IsNullOrEmpty(raw)) return Problem(statusCode: 401, title: "Refresh token is missing");

        var rotated = await refreshTokens.RotateAsync(raw, Ip(), ct);   // rotation: старий відкликано, новий створено
        if (rotated is null) return Problem(statusCode: 401, title: "Refresh token is invalid, expired or revoked");

        var (user, token, expires) = rotated.Value;
        SetRefreshCookie(token, expires);
        var roles = await users.GetRolesAsync(user);
        return Ok(new AuthResponse(jwt.GenerateAccessToken(user, roles), jwt.AccessTokenSeconds, ToDto(user, roles)));
    }

    [Authorize]
    [HttpPost("revoke-token")]
    public async Task<IActionResult> Revoke(TokenRequest? request, CancellationToken ct)
    {
        var raw = request?.RefreshToken ?? Request.Cookies[RefreshCookie];
        if (string.IsNullOrEmpty(raw)) return Problem(statusCode: 400, title: "Refresh token is required");
        var revoked = await refreshTokens.RevokeAsync(raw, CurrentUserId(), User.IsInRole(Roles.Admin), ct);
        return revoked ? NoContent() : Problem(statusCode: 404, title: "Active refresh token not found");
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var raw = Request.Cookies[RefreshCookie];
        if (!string.IsNullOrEmpty(raw)) await refreshTokens.RevokeAsync(raw, CurrentUserId(), User.IsInRole(Roles.Admin), ct);
        Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = "/auth" });
        return NoContent();
    }

    // ---------- пароль ----------

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is not null)
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            await email.SendAsync(user.Email!, "Reset your Wearcast password",
                $"Reset password for {user.Email}. Token: {token}", ct);
        }
        return Ok(new { message = "If the account exists, a reset email was sent" });   // однакова відповідь: не розкриваємо наявність акаунта
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null) return Problem(statusCode: 400, title: "Invalid reset request");
        var result = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded) return ValidationProblem(Errors(result));
        await refreshTokens.RevokeAllAsync(user.Id, ct);   // після скидання пароля всі refresh tokens відкликаються
        return Ok(new { message = "Password was reset" });
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var user = await users.FindByIdAsync(CurrentUserId() ?? "");
        if (user is null) return Unauthorized();
        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);   // перевіряє поточний пароль
        return result.Succeeded ? Ok(new { message = "Password changed" }) : ValidationProblem(Errors(result));
    }

    // ---------- лише Development: поштова скринька ----------

    [AllowAnonymous]
    [HttpGet("dev/mailbox")]
    public IActionResult Mailbox() => env.IsDevelopment() ? Ok(mailbox.Latest) : NotFound();

    // ---------- допоміжні ----------

    private async Task<AuthResponse> CreateSessionAsync(ApplicationUser user, CancellationToken ct)
    {
        var roles = await users.GetRolesAsync(user);
        var (token, expires) = await refreshTokens.IssueAsync(user, Ip(), ct);
        SetRefreshCookie(token, expires);   // refresh token: HttpOnly cookie, access token: у тілі відповіді
        return new AuthResponse(jwt.GenerateAccessToken(user, roles), jwt.AccessTokenSeconds, ToDto(user, roles));
    }

    private void SetRefreshCookie(string token, DateTime expires) =>
        Response.Cookies.Append(RefreshCookie, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Expires = expires,
            Path = "/auth"
        });

    private async Task SendVerificationAsync(ApplicationUser user, CancellationToken ct)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await email.SendAsync(user.Email!, "Confirm your Wearcast email",
            $"Confirm email: POST /auth/verify-email with userId={user.Id} and token={token}", ct);
    }

    private string? CurrentUserId() => User.FindFirstValue("userId") ?? User.FindFirstValue("sub");
    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();
    private static UserDto ToDto(ApplicationUser u, IEnumerable<string> roles) =>
        new(u.Id, u.UserName!, u.Email, u.EmailConfirmed, u.FullName, roles.ToList());
    private static ModelStateDictionary Errors(IdentityResult result)
    {
        var state = new ModelStateDictionary();
        foreach (var e in result.Errors) state.AddModelError(e.Code, e.Description);
        return state;
    }
}
