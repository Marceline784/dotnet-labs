using Grpc.Health.V1;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Platform.ServiceDefaults.Health;

namespace Platform.Aggregator.HealthChecks;

public static class AggregatorHealthChecksExtensions
{
    /// <summary>
    /// Readiness Aggregator = його залежності: recommendations-api та wardrobe-api (Unhealthy), feedback-api (Degraded:
    /// необов'язковий, відповідь буде часткова) і Redis (Degraded: кеш необов'язковий).
    /// Клієнти Health не мають resilience-обробників і мають дедлайн 2 с: стан показується чесно, без повторів.
    /// </summary>
    public static TBuilder AddAggregatorHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        foreach (var name in new[] { "recommendations-api", "wardrobe-api", "feedback-api" })
        {
            builder.Services
                .AddGrpcClient<Health.HealthClient>(name, o => o.Address = new Uri($"https://{name}"))
                .RemoveAllResilienceHandlers();
        }

        builder.Services.AddHealthChecks()
            .AddTypeActivatedCheck<DownstreamGrpcHealthCheck>("recommendations-api", HealthStatus.Unhealthy,
                ["grpc", "downstream", "ready"], "recommendations-api")
            .AddTypeActivatedCheck<DownstreamGrpcHealthCheck>("wardrobe-api", HealthStatus.Unhealthy,
                ["grpc", "downstream", "ready"], "wardrobe-api")
            .AddTypeActivatedCheck<DownstreamGrpcHealthCheck>("feedback-api", HealthStatus.Degraded,
                ["grpc", "downstream", "ready"], "feedback-api")
            .AddCheck<RedisCacheHealthCheck>("redis-cache",
                failureStatus: HealthStatus.Degraded,
                tags: ["cache", "redis", "ready"],
                timeout: TimeSpan.FromSeconds(3));
        return builder;
    }
}
