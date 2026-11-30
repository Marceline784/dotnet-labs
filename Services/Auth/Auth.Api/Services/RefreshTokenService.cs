using System.Security.Cryptography;
using System.Text;
using Auth.Api.Data;
using Auth.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Services;

/// <summary>Зберігає refresh tokens у БД (RefreshTokens) із ротацією: при оновленні старий токен відкликається, створюється новий.</summary>
public sealed class RefreshTokenService(ApplicationDbContext db, IJwtTokenService jwt, ILogger<RefreshTokenService> logger)
{
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public async Task<(string Token, DateTime ExpiresAt)> IssueAsync(ApplicationUser user, string? ip, CancellationToken ct)
    {
        var raw = jwt.GenerateRefreshToken();
        var expires = jwt.RefreshTokenExpiresAt();
        db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = Hash(raw), ExpiresAt = expires, CreatedByIp = ip });
        await db.SaveChangesAsync(ct);
        return (raw, expires);
    }

    /// <summary>Ротація: старий токен відкликається (ReplacedByTokenHash), повертається користувач і новий токен.
    /// Повторне використання вже відкликаного токена означає можливу крадіжку: відкликаються всі токени користувача.</summary>
    public async Task<(ApplicationUser User, string Token, DateTime ExpiresAt)?> RotateAsync(string rawToken, string? ip, CancellationToken ct)
    {
        var hash = Hash(rawToken);
        var stored = await db.RefreshTokens.Include(t => t.User).FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored?.User is null) return null;

        if (stored.RevokedAt is not null)
        {
            logger.LogWarning("Revoked refresh token reused for user {UserId}: all tokens revoked", stored.UserId);
            await RevokeAllAsync(stored.UserId, ct);
            return null;
        }
        if (!stored.IsActive) return null;

        var raw = jwt.GenerateRefreshToken();
        var expires = jwt.RefreshTokenExpiresAt();
        stored.RevokedAt = DateTime.UtcNow;
        stored.ReplacedByTokenHash = Hash(raw);
        db.RefreshTokens.Add(new RefreshToken { UserId = stored.UserId, TokenHash = Hash(raw), ExpiresAt = expires, CreatedByIp = ip });
        await db.SaveChangesAsync(ct);
        return (stored.User, raw, expires);
    }

    public async Task<bool> RevokeAsync(string rawToken, string? requesterUserId, bool isAdmin, CancellationToken ct)
    {
        var hash = Hash(rawToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null || !stored.IsActive) return false;
        if (!isAdmin && stored.UserId != requesterUserId) return false;
        stored.RevokedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task RevokeAllAsync(string userId, CancellationToken ct)
    {
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
