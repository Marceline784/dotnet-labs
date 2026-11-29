using Wardrobe.Bll.Caching;
using Wardrobe.Bll.Services;
using Platform.EventBus;

namespace Wardrobe.Api.IntegrationEvents;

public static class WardrobeIntegrationEventsExtensions
{
    /// <summary>
    /// RabbitMQ-клієнт (Aspire), publisher і декоратор, який публікує події після збереження змін.
    /// Викликати ПІСЛЯ AddWardrobeCaching: остання реєстрація IWardrobeItemService перемагає.
    /// </summary>
    public static TBuilder AddWardrobeIntegrationEvents<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.AddEventBus();
        builder.Services.AddScoped<CachedWardrobeItemService>();
        builder.Services.AddScoped<IWardrobeItemService, EventPublishingWardrobeItemService>();
        return builder;
    }
}
