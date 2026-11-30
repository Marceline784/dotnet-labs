using Duende.IdentityServer.EntityFramework.DbContexts;
using Duende.IdentityServer.EntityFramework.Mappers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Platform.IdentityServer.Data;

namespace Platform.IdentityServer;

/// <summary>Схема трьох контекстів, початкова конфігурація (clients, scopes) і тестові користувачі.</summary>
public static class DatabaseBootstrap
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger, CancellationToken ct = default)
    {
        await EnsureSchemaAsync(services.GetRequiredService<PersistedGrantDbContext>(), logger, ct);
        var configuration = services.GetRequiredService<ConfigurationDbContext>();
        await EnsureSchemaAsync(configuration, logger, ct);
        await EnsureSchemaAsync(services.GetRequiredService<ApplicationDbContext>(), logger, ct);

        await SeedConfigurationAsync(configuration, logger, ct);
        await SeedUsersAsync(services.GetRequiredService<UserManager<ApplicationUser>>(), logger);
    }

    /// <summary>Міграції, якщо створені командою dotnet ef; інакше таблиці контексту створюються напряму (fallback для швидкого старту).</summary>
    private static async Task EnsureSchemaAsync(DbContext db, ILogger logger, CancellationToken ct)
    {
        var creator = db.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(ct)) await creator.CreateAsync(ct);   // база може ще не існувати
        if (db.Database.GetMigrations().Any())
        {
            await db.Database.MigrateAsync(ct);
            return;
        }

        logger.LogWarning("No migrations found for {Context}: creating tables directly. Generate migrations with 'dotnet ef migrations add' (see docs/lab09-auth.md)",
            db.GetType().Name);
        try
        {
            await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(ct);
        }
        catch (SqlException ex) when (ex.Number == 2714)
        {
            // таблиці вже існують (повторний запуск)
        }
    }

    private static async Task SeedConfigurationAsync(ConfigurationDbContext db, ILogger logger, CancellationToken ct)
    {
        if (!await db.IdentityResources.AnyAsync(ct))
            foreach (var r in Config.IdentityResources) db.IdentityResources.Add(r.ToEntity());
        if (!await db.ApiScopes.AnyAsync(ct))
            foreach (var s in Config.ApiScopes) db.ApiScopes.Add(s.ToEntity());
        if (!await db.ApiResources.AnyAsync(ct))
            foreach (var r in Config.ApiResources) db.ApiResources.Add(r.ToEntity());
        if (!await db.Clients.AnyAsync(ct))
            foreach (var c in Config.Clients) db.Clients.Add(c.ToEntity());
        await db.SaveChangesAsync(ct);
        logger.LogInformation("IdentityServer configuration is ready: {Clients} clients, {Scopes} scopes",
            await db.Clients.CountAsync(ct), await db.ApiScopes.CountAsync(ct));
    }

    private static async Task SeedUsersAsync(UserManager<ApplicationUser> users, ILogger logger)
    {
        foreach (var (name, password) in new[] { ("alice", "Alice123!"), ("bob", "Bob123!") })
        {
            if (await users.FindByNameAsync(name) is not null) continue;
            var result = await users.CreateAsync(new ApplicationUser
            {
                UserName = name,
                Email = $"{name}@wearcast.local",
                EmailConfirmed = true,
                DisplayName = char.ToUpper(name[0]) + name[1..]
            }, password);
            if (!result.Succeeded) logger.LogError("Cannot create user {User}: {Errors}", name, string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}
