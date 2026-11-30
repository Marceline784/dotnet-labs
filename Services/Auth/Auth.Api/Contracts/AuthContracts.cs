using System.ComponentModel.DataAnnotations;

namespace Auth.Api.Contracts;

public sealed record RegisterRequest(
    [property: Required, StringLength(50, MinimumLength = 3)] string Username,
    [property: Required, EmailAddress] string Email,
    [property: Required, StringLength(100, MinimumLength = 8)] string Password);

public sealed record LoginRequest([property: Required] string UsernameOrEmail, [property: Required] string Password);
public sealed record TokenRequest(string? RefreshToken);
public sealed record VerifyEmailRequest([property: Required] string UserId, [property: Required] string Token);
public sealed record EmailRequest([property: Required, EmailAddress] string Email);
public sealed record ResetPasswordRequest([property: Required, EmailAddress] string Email, [property: Required] string Token,
    [property: Required, StringLength(100, MinimumLength = 8)] string NewPassword);
public sealed record ChangePasswordRequest([property: Required] string CurrentPassword,
    [property: Required, StringLength(100, MinimumLength = 8)] string NewPassword);
public sealed record UpdateUserRequest(string? FullName, string? PhoneNumber);
public sealed record RoleRequest([property: Required] string Role);

public sealed record UserDto(string Id, string UserName, string? Email, bool EmailConfirmed, string? FullName, IReadOnlyList<string> Roles);
public sealed record AuthResponse(string AccessToken, int ExpiresIn, UserDto User);
public sealed record RefreshTokenDto(long Id, DateTime CreatedAt, DateTime ExpiresAt, DateTime? RevokedAt, bool IsActive, string? CreatedByIp);
