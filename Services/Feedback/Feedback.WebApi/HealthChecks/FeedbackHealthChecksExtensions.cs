using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Platform.ServiceDefaults.Health;

namespace Feedback.WebApi.HealthChecks;

public static class FeedbackHealthChecksExtensions
{
    /// <summary>
    /// MongoDB: Unhealthy (критична залежність). Redis: Degraded (кеш необов'язковий). Обидві перевірки мають тег ready.
    /// </summary>
    public static TBuilder AddFeedbackHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            .AddCheck<MongoHealthCheck>("feedback-db",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["database", "mongodb", "ready", "critical"],
                timeout: TimeSpan.FromSeconds(5))
            .AddCheck<RedisCacheHealthCheck>("redis-cache",
                failureStatus: HealthStatus.Degraded,
                tags: ["cache", "redis", "ready"],
                timeout: TimeSpan.FromSeconds(3));

        builder.Services.AddGrpcHealthChecks(o => o.Services.Map("", r => r.Tags.Contains("critical")));
        return builder;
    }
}
