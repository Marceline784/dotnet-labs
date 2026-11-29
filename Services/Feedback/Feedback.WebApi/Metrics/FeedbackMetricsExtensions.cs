using Microsoft.Extensions.Hosting;

namespace Feedback.WebApi.Metrics;

public static class FeedbackMetricsExtensions
{
    /// <summary>Клас метрик: Singleton на весь час роботи застосунку.</summary>
    public static TBuilder AddFeedbackMetrics<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddSingleton<FeedbackMetrics>();
        return builder;
    }
}
