using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Recommendations.Api.Auth;

public sealed class AuthService
{
    private readonly string _connectionString;
    private readonly JwtOptions _jwt;
    private readonly PasswordHasher<AuthUser> _passwordHasher = new();

    public AuthService(IConfiguration configuration, IOptions<JwtOptions> jwt)
    {
        _connectionString = configuration.GetConnectionString("RecommendationsDb")
            ?? throw new InvalidOperationException("ConnectionStrings:RecommendationsDb is missing.");
        _jwt = jwt.Value;
        if (Encoding.UTF8.GetByteCount(_jwt.SigningKey) < 32)
            throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 UTF-8 bytes. Set it with user-secrets or environment variables.");
    }

    public async Task<AuthUser> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var name = request.DisplayName.Trim();
        if (name.Length == 0) throw new AuthException("Display name is required.", 400);
        if (request.Password.Length < 8 || request.Password.Length > 64 ||
            !request.Password.Any(char.IsLetter) || !request.Password.Any(char.IsDigit))
            throw new AuthException("Password must be 8-64 characters and contain at least one letter and one digit.", 400);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        var user = new AuthUser(0, email, name);
        var hash = _passwordHasher.HashPassword(user, request.Password);
        const string sql = "INSERT INTO dbo.Users (Email, DisplayName, PasswordHash) OUTPUT INSERTED.Id VALUES (@Email, @Name, @Hash);";
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Email", SqlDbType.NVarChar, 256).Value = email;
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = name;
        command.Parameters.Add("@Hash", SqlDbType.NVarChar, 512).Value = hash;
        try
        {
            var id = Convert.ToInt64(await command.ExecuteScalarAsync(ct));
            return user with { Id = id };
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            throw new AuthException("An account with this email already exists.", 409);
        }
    }

    public async Task<AuthTokens> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        const string sql = "SELECT Id, Email, DisplayName, PasswordHash FROM dbo.Users WHERE Email = @Email AND IsDeleted = 0;";
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Email", SqlDbType.NVarChar, 256).Value = email;
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || reader.IsDBNull(3))
            throw new AuthException("Invalid email or password. Existing accounts must set a password before first login.", 401);
        var user = new AuthUser(reader.GetInt64(0), reader.GetString(1), reader.GetString(2));
        var verification = _passwordHasher.VerifyHashedPassword(user, reader.GetString(3), request.Password);
        await reader.DisposeAsync();
        if (verification == PasswordVerificationResult.Failed)
            throw new AuthException("Invalid email or password.", 401);
        return await CreateSessionAsync(user, connection, ct);
    }

    public async Task<AuthTokens> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var tokenHash = HashToken(refreshToken);
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        const string selectSql = @"
SELECT u.Id, u.Email, u.DisplayName
FROM dbo.RefreshTokens rt WITH (UPDLOCK, ROWLOCK)
JOIN dbo.Users u ON u.Id = rt.UserId
WHERE rt.TokenHash = @Hash AND rt.RevokedAt IS NULL AND rt.ExpiresAt > SYSUTCDATETIME() AND u.IsDeleted = 0;";
        AuthUser? user = null;
        await using (var select = new SqlCommand(selectSql, connection, transaction))
        {
            select.Parameters.Add("@Hash", SqlDbType.Char, 64).Value = tokenHash;
            await using var reader = await select.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct)) user = new AuthUser(reader.GetInt64(0), reader.GetString(1), reader.GetString(2));
        }
        if (user is null) throw new AuthException("Refresh token is invalid or expired. Please sign in again.", 401);

        await using (var revoke = new SqlCommand("UPDATE dbo.RefreshTokens SET RevokedAt = SYSUTCDATETIME() WHERE TokenHash = @Hash AND RevokedAt IS NULL;", connection, transaction))
        {
            revoke.Parameters.Add("@Hash", SqlDbType.Char, 64).Value = tokenHash;
            if (await revoke.ExecuteNonQueryAsync(ct) != 1) throw new AuthException("Refresh token was already used.", 401);
        }
        var tokens = await CreateSessionAsync(user, connection, ct, transaction);
        await transaction.CommitAsync(ct);
        return tokens;
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken ct)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("UPDATE dbo.RefreshTokens SET RevokedAt = SYSUTCDATETIME() WHERE TokenHash = @Hash AND RevokedAt IS NULL;", connection);
        command.Parameters.Add("@Hash", SqlDbType.Char, 64).Value = HashToken(refreshToken);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<AuthTokens> CreateSessionAsync(AuthUser user, SqlConnection connection, CancellationToken ct, SqlTransaction? transaction = null)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_jwt.AccessTokenMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(_jwt.Issuer, _jwt.Audience,
            new[] { new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new Claim(JwtRegisteredClaimNames.Email, user.Email), new Claim(JwtRegisteredClaimNames.Name, user.DisplayName) },
            now, expires, credentials);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwt);
        var refreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        const string insert = "INSERT INTO dbo.RefreshTokens (UserId, TokenHash, ExpiresAt) VALUES (@UserId, @Hash, @ExpiresAt);";
        await using var command = new SqlCommand(insert, connection, transaction);
        command.Parameters.Add("@UserId", SqlDbType.BigInt).Value = user.Id;
        command.Parameters.Add("@Hash", SqlDbType.Char, 64).Value = HashToken(refreshToken);
        command.Parameters.Add("@ExpiresAt", SqlDbType.DateTime2).Value = now.AddDays(_jwt.RefreshTokenDays);
        await command.ExecuteNonQueryAsync(ct);
        return new AuthTokens(accessToken, refreshToken, (int)TimeSpan.FromMinutes(_jwt.AccessTokenMinutes).TotalSeconds, user);
    }

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
