using System.ComponentModel.DataAnnotations;

namespace Recommendations.Api.Auth;

public sealed class RegisterRequest
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; init; } = "";
    [Required, StringLength(100, MinimumLength = 1)] public string DisplayName { get; init; } = "";
    [Required, StringLength(64, MinimumLength = 8)] public string Password { get; init; } = "";
}

public sealed class LoginRequest
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; init; } = "";
    [Required] public string Password { get; init; } = "";
}

public sealed class RefreshRequest
{
    [Required] public string RefreshToken { get; init; } = "";
}

public sealed record AuthUser(long Id, string Email, string DisplayName);
public sealed record AuthTokens(string AccessToken, string RefreshToken, int ExpiresIn, AuthUser User);

public sealed class JwtOptions
{
    public string Issuer { get; init; } = "Hanger";
    public string Audience { get; init; } = "Wearcast";
    public string SigningKey { get; init; } = "";
    public int AccessTokenMinutes { get; init; } = 15;
    public int RefreshTokenDays { get; init; } = 30;
}

public sealed class AuthException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
