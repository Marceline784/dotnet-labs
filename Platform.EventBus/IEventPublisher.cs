using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Platform.EventBus;

public interface IEventPublisher
{
    /// <summary>Публікує подію в exchange. Викликається ЛИШЕ після успішного збереження змін у БД.</summary>
    Task PublishAsync<T>(T @event, string exchange, string routingKey, CancellationToken ct = default)
        where T : IntegrationEvent;
}

/// <summary>
/// Publisher: подія серіалізується в JSON і публікується persistent-повідомленням із підтвердженням брокера (publisher confirms).
/// MessageId = EventId, заголовки: x-correlation-id, x-schema-version, контекст трасування (traceparent).
/// </summary>
public sealed class RabbitMqEventPublisher(
    IConnection connection,
    IHttpContextAccessor accessor,
    EventBusMetrics metrics,
    ILogger<RabbitMqEventPublisher> logger) : IEventPublisher
{
    private readonly ConcurrentDictionary<string, bool> _declared = new();

    public async Task PublishAsync<T>(T @event, string exchange, string routingKey, CancellationToken ct = default)
        where T : IntegrationEvent
    {
        var eventType = typeof(T).Name;
        var correlationId = @event.CorrelationId
            ?? accessor.HttpContext?.Request.Headers["X-Correlation-Id"].FirstOrDefault();

        using var activity = TracePropagation.Source.StartActivity($"{exchange} publish", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.operation", "publish");
        activity?.SetTag("messaging.destination.name", exchange);
        activity?.SetTag("messaging.rabbitmq.destination.routing_key", routingKey);
        activity?.SetTag("messaging.message.id", @event.EventId.ToString());
        activity?.SetTag("messaging.event.type", eventType);

        try
        {
            await using var channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
                ct);

            if (_declared.TryAdd(exchange, true))
                await EventBusTopology.DeclareExchangeAsync(channel, exchange, ct);

            var props = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = @event.EventId.ToString(),
                Type = eventType,
                Headers = new Dictionary<string, object?> { ["x-schema-version"] = @event.SchemaVersion }
            };
            if (correlationId is not null) props.Headers["x-correlation-id"] = correlationId;
            TracePropagation.Inject(props);   // traceparent: після старту publish-span, щоб consumer став його нащадком

            var body = JsonSerializer.SerializeToUtf8Bytes(@event, JsonDefaults.Options);
            await channel.BasicPublishAsync(exchange, routingKey, mandatory: false, props, body, ct);

            metrics.Published(exchange);
            logger.LogInformation(
                "Published {EventType} {EventId} to {Exchange}/{RoutingKey}, CorrelationId {EventCorrelationId}",
                eventType, @event.EventId, exchange, routingKey, correlationId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogError(ex, "Failed to publish {EventType} {EventId} to {Exchange}/{RoutingKey}",
                eventType, @event.EventId, exchange, routingKey);
            throw;
        }
    }
}
