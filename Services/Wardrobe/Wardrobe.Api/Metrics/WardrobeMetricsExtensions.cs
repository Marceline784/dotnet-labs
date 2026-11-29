using Microsoft.Extensions.Hosting;

namespace Wardrobe.Api.Metrics;

public static class WardrobeMetricsExtensions
{
    /// <summary>Клас метрик: Singleton на весь час роботи застосунку.</summary>
    public static TBuilder AddWardrobeMetrics<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddSingleton<WardrobeMetrics>();
        return builder;
    }
}
