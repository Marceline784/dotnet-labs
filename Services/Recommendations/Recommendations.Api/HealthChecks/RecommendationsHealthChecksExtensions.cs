using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace Recommendations.Api.HealthChecks;

public static class RecommendationsHealthChecksExtensions
{
    /// <summary>
    /// База даних (Unhealthy при збої, тег ready). Те саме джерело стану віддається стандартним gRPC Health Checking Protocol:
    /// Aggregator перевіряє recommendations-api через Health.Check.
    /// </summary>
    public static TBuilder AddRecommendationsHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var connectionString = builder.Configuration.GetConnectionString("RecommendationsDb")
            ?? throw new InvalidOperationException("Connection string 'RecommendationsDb' is missing");

        builder.Services.AddHealthChecks()
            .AddCheck("recommendations-db", new SqlServerHealthCheck(connectionString),
                failureStatus: HealthStatus.Unhealthy,
                tags: ["database", "sql", "ready", "critical"],
                timeout: TimeSpan.FromSeconds(5));

        // gRPC Health Checking Protocol: статус сервісу залежить лише від критичних залежностей
        builder.Services.AddGrpcHealthChecks(o => o.Services.Map("", r => r.Tags.Contains("critical")));
        return builder;
    }
}
