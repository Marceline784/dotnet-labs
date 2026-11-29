using RabbitMQ.Client;

namespace Platform.EventBus;

/// <summary>
/// Опис черги споживача. Для кожної черги автоматично будуються dead letter exchange (Fanout) і DLQ.
/// Приклад: exchange «wardrobe-events», черга «recommendations.wardrobe-sync», DLX «wardrobe-events.dlx»,
/// DLQ «recommendations.wardrobe-sync.dlq».
/// </summary>
public sealed record ConsumerDefinition(
    string Exchange,
    string Queue,
    IReadOnlyList<string> RoutingKeys,
    ushort Prefetch = 10,
    int MaxRetries = 3)
{
    public string DeadLetterExchange => $"{Exchange}.dlx";
    public string DeadLetterQueue => $"{Queue}.dlq";
}

/// <summary>
/// Декларативна топологія: оголошується в коді під час старту. Повторне оголошення тієї самої сутності з тими самими
/// параметрами безпечне. Параметри наявних черг вручну в Management UI змінювати не можна (конфлікт при старті).
/// </summary>
public static class EventBusTopology
{
    public static Task DeclareExchangeAsync(IChannel channel, string exchange, CancellationToken ct) =>
        channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

    public static async Task DeclareConsumerTopologyAsync(IChannel channel, ConsumerDefinition d, CancellationToken ct)
    {
        await DeclareExchangeAsync(channel, d.Exchange, ct);
        await channel.ExchangeDeclareAsync(d.DeadLetterExchange, ExchangeType.Fanout, durable: true, cancellationToken: ct);

        // DLQ: сюди RabbitMQ переносить відхилені повідомлення (x-death зберігає причину й історію)
        await channel.QueueDeclareAsync(d.DeadLetterQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: null, cancellationToken: ct);
        await channel.QueueBindAsync(d.DeadLetterQueue, d.DeadLetterExchange, routingKey: "", cancellationToken: ct);

        // основна черга: durable, з dead letter exchange
        await channel.QueueDeclareAsync(d.Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = d.DeadLetterExchange },
            cancellationToken: ct);
        foreach (var key in d.RoutingKeys)
            await channel.QueueBindAsync(d.Queue, d.Exchange, routingKey: key, cancellationToken: ct);
    }
}
