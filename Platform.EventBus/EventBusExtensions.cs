using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Platform.EventBus;

public static class EventBusExtensions
{
    /// <summary>
    /// Aspire.RabbitMQ.Client: один IConnection на застосунок (singleton), health check і телеметрія. Рядок підключення
    /// ConnectionStrings:messaging передає AppHost (WithReference(rabbit)). Також реєструє IEventPublisher і метрики шини.
    /// </summary>
    public static TBuilder AddEventBus<TBuilder>(this TBuilder builder, string connectionName = "messaging")
        where TBuilder : IHostApplicationBuilder
    {
        builder.AddRabbitMQClient(connectionName);
        builder.Services.AddSingleton<EventBusMetrics>();
        builder.Services.AddSingleton<IEventPublisher, RabbitMqEventPublisher>();
        return builder;
    }

    /// <summary>Реєструє споживача (hosted service) і його обробники (Scoped: окремий scope на кожне повідомлення).</summary>
    public static IServiceCollection AddEventConsumer(this IServiceCollection services,
        ConsumerDefinition definition, Action<EventHandlerRegistry> configure)
    {
        var registry = new EventHandlerRegistry();
        configure(registry);
        foreach (var handlerType in registry.HandlerTypes)
            services.AddScoped(handlerType);

        services.AddSingleton<IHostedService>(sp =>
            ActivatorUtilities.CreateInstance<EventConsumerService>(sp, definition, registry));
        return services;
    }
}
