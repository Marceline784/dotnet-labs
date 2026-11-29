using System.Text.Json;
using System.Text.Json.Serialization;

namespace Platform.EventBus;

/// <summary>
/// Базова незмінна подія (Лаб. 08). EventId потрібен для ідемпотентності споживачів, CorrelationId для трасування (Лаб. 05),
/// SchemaVersion для зворотної сумісності: нові поля додаються, наявні не перейменовуються і не видаляються.
/// </summary>
public abstract record IntegrationEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
    public string? CorrelationId { get; init; }
    public int SchemaVersion { get; init; } = 1;
}

/// <summary>Єдиний формат JSON для publisher і consumer: camelCase, enum рядком.</summary>
public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}

/// <summary>Обробник події конкретного типу. Має бути ідемпотентним: брокер доставляє «щонайменше один раз».</summary>
public interface IIntegrationEventHandler<in TEvent> where TEvent : IntegrationEvent
{
    Task HandleAsync(TEvent @event, CancellationToken ct);
}

/// <summary>Постійний збій: повтор не допоможе (некоректні дані, відсутня сутність). Повідомлення одразу йде в DLQ.</summary>
public sealed class PermanentFailureException(string message, Exception? inner = null) : Exception(message, inner);
