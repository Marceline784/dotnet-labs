using Duende.IdentityServer.EntityFramework.DbContexts;
using Duende.IdentityServer.EntityFramework.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Platform.IdentityServer.Data;

public class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }
}

/// <summary>Користувачі IdentityServer (ASP.NET Identity): AspNetUsers, AspNetRoles, AspNetUserRoles, AspNetUserClaims.</summary>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options);

// Design-time factories: «dotnet ef migrations add» створює міграції для кожного з трьох контекстів, не запускаючи застосунок.
internal static class DesignTime
{
    public const string ConnectionString = "Server=localhost;Database=IdentityServerDb;Trusted_Connection=True;TrustServerCertificate=True";
    public const string MigrationsAssembly = "Platform.IdentityServer";
}

public class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(DesignTime.ConnectionString, b => b.MigrationsAssembly(DesignTime.MigrationsAssembly)).Options);
}

public class ConfigurationDbContextFactory : IDesignTimeDbContextFactory<ConfigurationDbContext>
{
    public ConfigurationDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<ConfigurationDbContext>()
            .UseSqlServer(DesignTime.ConnectionString, b => b.MigrationsAssembly(DesignTime.MigrationsAssembly)).Options);
}

public class PersistedGrantDbContextFactory : IDesignTimeDbContextFactory<PersistedGrantDbContext>
{
    public PersistedGrantDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<PersistedGrantDbContext>()
            .UseSqlServer(DesignTime.ConnectionString, b => b.MigrationsAssembly(DesignTime.MigrationsAssembly)).Options);
}
