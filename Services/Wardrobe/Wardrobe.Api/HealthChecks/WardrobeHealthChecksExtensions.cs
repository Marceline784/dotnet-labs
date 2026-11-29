using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Platform.ServiceDefaults.Health;

namespace Wardrobe.Api.HealthChecks;

public static class WardrobeHealthChecksExtensions
{
    /// <summary>
    /// SQL Server: Unhealthy (критична залежність). Redis: Degraded, бо кеш необов'язковий: сервіс читає з бази (TwoLevelCache).
    /// Обидві перевірки мають тег ready; liveness (self) зовнішніх залежностей не перевіряє.
    /// </summary>
    public static TBuilder AddWardrobeHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var connectionString = builder.Configuration.GetConnectionString("WardrobeDb")
            ?? throw new InvalidOperationException("Connection string 'WardrobeDb' is missing");

        builder.Services.AddHealthChecks()
            .AddCheck("wardrobe-db", new SqlServerHealthCheck(connectionString),
                failureStatus: HealthStatus.Unhealthy,
                tags: ["database", "sql", "ready", "critical"],
                timeout: TimeSpan.FromSeconds(5))
            .AddCheck<RedisCacheHealthCheck>("redis-cache",
                failureStatus: HealthStatus.Degraded,
                tags: ["cache", "redis", "ready"],
                timeout: TimeSpan.FromSeconds(3));

        builder.Services.AddGrpcHealthChecks(o => o.Services.Map("", r => r.Tags.Contains("critical")));
        return builder;
    }
}
