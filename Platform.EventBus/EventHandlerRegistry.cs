using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.EventBus;

/// <summary>Маршрутизація за типом події (BasicProperties.Type): десеріалізація в строго типізований об'єкт і виклик обробника.</summary>
public sealed class EventHandlerRegistry
{
    private readonly Dictionary<string, Func<IServiceProvider, ReadOnlyMemory<byte>, CancellationToken, Task>> _handlers = new();
    private readonly List<Type> _handlerTypes = [];

    public IReadOnlyList<Type> HandlerTypes => _handlerTypes;

    public EventHandlerRegistry Handle<TEvent, THandler>()
        where TEvent : IntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        _handlerTypes.Add(typeof(THandler));
        _handlers[typeof(TEvent).Name] = async (sp, body, ct) =>
        {
            // JsonException тут означає пошкоджене повідомлення: consumer відправить його в DLQ без повторів
            var @event = JsonSerializer.Deserialize<TEvent>(body.Span, JsonDefaults.Options)
                ?? throw new JsonException("Empty message");
            await sp.GetRequiredService<THandler>().HandleAsync(@event, ct);
        };
        return this;
    }

    public Task DispatchAsync(string? eventType, ReadOnlyMemory<byte> body, IServiceProvider services, CancellationToken ct)
    {
        if (eventType is null || !_handlers.TryGetValue(eventType, out var handler))
            throw new PermanentFailureException($"No handler registered for event type '{eventType}'");
        return handler(services, body, ct);
    }
}
