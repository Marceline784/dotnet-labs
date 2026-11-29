using Microsoft.Extensions.Hosting;

namespace Recommendations.Api.Metrics;

public static class RecommendationsMetricsExtensions
{
    /// <summary>Клас метрик: Singleton на весь час роботи застосунку.</summary>
    public static TBuilder AddRecommendationsMetrics<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddSingleton<RecommendationMetrics>();
        return builder;
    }
}
