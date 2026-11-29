using Platform.EventBus;

namespace Feedback.WebApi.IntegrationEvents;

public static class FeedbackIntegrationEventsExtensions
{
    /// <summary>RabbitMQ-клієнт і споживач черги feedback.user-sync (UserDisplayNameChanged від Рекомендацій).</summary>
    public static TBuilder AddFeedbackIntegrationEvents<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.AddEventBus();
        builder.Services.AddEventConsumer(
            new ConsumerDefinition(EventNames.Exchange, EventNames.UserSyncQueue, [EventNames.UserBinding]),
            registry => registry.Handle<UserDisplayNameChangedEvent, UserDisplayNameChangedHandler>());
        return builder;
    }
}
