using Platform.EventBus;

namespace Recommendations.Api.IntegrationEvents;

public static class RecommendationsIntegrationEventsExtensions
{
    /// <summary>
    /// RabbitMQ-клієнт, publisher (UserDisplayNameChanged) і споживач черги recommendations.wardrobe-sync
    /// (WardrobeItemChanged від Гардероба). Топологію споживач оголошує сам під час старту.
    /// </summary>
    public static TBuilder AddRecommendationsIntegrationEvents<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.AddEventBus();
        builder.Services.AddScoped<UserEventsPublisher>();
        builder.Services.AddEventConsumer(
            new ConsumerDefinition(EventNames.WardrobeExchange, EventNames.WardrobeSyncQueue, [EventNames.WardrobeItemBinding]),
            registry => registry.Handle<WardrobeItemChangedEvent, WardrobeItemChangedHandler>());
        return builder;
    }
}
