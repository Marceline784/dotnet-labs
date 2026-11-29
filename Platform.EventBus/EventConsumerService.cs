using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Platform.EventBus;

/// <summary>
/// Споживач черги як BackgroundService (Лаб. 08, Частина 3 і 5): ручне підтвердження (autoAck: false), BasicQos,
/// ack після успіху, повтори з лічильником x-retry-count, nack без requeue (dead letter exchange) для постійних збоїв.
/// </summary>
public sealed class EventConsumerService(
    ConsumerDefinition definition,
    EventHandlerRegistry registry,
    IConnection connection,
    IServiceScopeFactory scopes,
    EventBusMetrics metrics,
    ILogger<EventConsumerService> logger) : BackgroundService
{
    private const string RetryHeader = "x-retry-count";
    private IChannel? _channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // старт із повторами: брокер може бути ще не готовий
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await StartConsumingAsync(stoppingToken);
                break;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Cannot start consumer for queue {Queue}, retry in 5 s", definition.Queue);
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
                catch (OperationCanceledException) { return; }
            }
        }

        // моніторинг глибини DLQ (gauge eventbus.dlq.depth)
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            do { await PollDeadLetterDepthAsync(stoppingToken); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { /* зупинка застосунку */ }
    }

    private async Task StartConsumingAsync(CancellationToken ct)
    {
        _channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await EventBusTopology.DeclareConsumerTopologyAsync(_channel, definition, ct);
        await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: definition.Prefetch, global: false, ct);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += (_, ea) => OnMessageAsync(ea, ct);
        await _channel.BasicConsumeAsync(definition.Queue, autoAck: false, consumer, ct);

        logger.LogInformation("Consumer started: queue {Queue}, bindings {Bindings} on {Exchange}, prefetch {Prefetch}",
            definition.Queue, string.Join(", ", definition.RoutingKeys), definition.Exchange, definition.Prefetch);
    }

    private async Task OnMessageAsync(BasicDeliverEventArgs ea, CancellationToken stopping)
    {
        var props = ea.BasicProperties;
        var correlationId = TracePropagation.ReadHeader(props.Headers, "x-correlation-id");

        // властивості потрапляють у кожен лог обробки (Serilog через провайдер логування)
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlationId,
            ["MessageId"] = props.MessageId,
            ["EventType"] = props.Type,
            ["Queue"] = definition.Queue
        });
        using var activity = TracePropagation.StartConsumerActivity(ea, definition.Queue);
        var sw = Stopwatch.StartNew();
        var result = "ack";

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await registry.DispatchAsync(props.Type, ea.Body, scope.ServiceProvider, stopping);

            await _channel!.BasicAckAsync(ea.DeliveryTag, multiple: false, CancellationToken.None);
            logger.LogInformation("Message {MessageId} ({EventType}) processed, ack, redelivered {Redelivered}",
                props.MessageId, props.Type, ea.Redelivered);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // застосунок зупиняється: без ack/nack, брокер доставить повідомлення повторно після закриття каналу
            result = "cancelled";
        }
        catch (Exception ex) when (ex is JsonException or PermanentFailureException)
        {
            // постійний збій: повтор не допоможе (пошкоджені дані, невідомий тип, відсутня сутність)
            result = "dead_letter";
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogError(ex, "Permanent failure for message {MessageId} ({EventType}), sending to DLQ {Dlq}",
                props.MessageId, props.Type, definition.DeadLetterQueue);
            await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            result = await RetryOrDeadLetterAsync(ea, ex, stopping);
        }
        finally
        {
            metrics.Processed(definition.Queue, result, sw.Elapsed.TotalMilliseconds);
        }
    }

    /// <summary>
    /// Тимчасовий збій. Повідомлення, повернене через Nack(requeue: true), приходить без змін, тому лічильник спроб
    /// записується в заголовок x-retry-count під час ПОВТОРНОЇ ПУБЛІКАЦІЇ (оригінал підтверджується).
    /// Публікація йде напряму в чергу (default exchange), щоб повтор не розсилався в інші черги exchange.
    /// </summary>
    private async Task<string> RetryOrDeadLetterAsync(BasicDeliverEventArgs ea, Exception ex, CancellationToken stopping)
    {
        var props = ea.BasicProperties;
        var attempt = 0;
        if (props.Headers is not null && props.Headers.TryGetValue(RetryHeader, out var value) && value is not null)
            attempt = Convert.ToInt32(value);

        if (attempt >= definition.MaxRetries)
        {
            logger.LogError(ex, "Message {MessageId} ({EventType}) failed after {Attempts} retries, sending to DLQ {Dlq}",
                props.MessageId, props.Type, attempt, definition.DeadLetterQueue);
            await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
            return "dead_letter";
        }

        logger.LogWarning(ex, "Message {MessageId} ({EventType}) failed, retry {Attempt}/{Max}",
            props.MessageId, props.Type, attempt + 1, definition.MaxRetries);

        try { await Task.Delay(TimeSpan.FromMilliseconds(500 * (attempt + 1)), stopping); }   // зростаюча пауза між спробами
        catch (OperationCanceledException) { return "cancelled"; }

        var retryProps = new BasicProperties(props)
        {
            Headers = new Dictionary<string, object?>(props.Headers ?? new Dictionary<string, object?>())
            {
                [RetryHeader] = attempt + 1
            }
        };
        await _channel!.BasicPublishAsync("", definition.Queue, mandatory: false, retryProps, ea.Body, CancellationToken.None);
        await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, CancellationToken.None);
        return "retry";
    }

    private async Task PollDeadLetterDepthAsync(CancellationToken ct)
    {
        try
        {
            if (_channel is null) return;
            var ok = await _channel.QueueDeclarePassiveAsync(definition.DeadLetterQueue, ct);
            metrics.SetDlqDepth(definition.DeadLetterQueue, (int)ok.MessageCount);
            if (ok.MessageCount > 0)
                logger.LogWarning("Dead letter queue {Dlq} contains {Count} message(s): manual investigation required",
                    definition.DeadLetterQueue, ok.MessageCount);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Cannot read depth of {Dlq}", definition.DeadLetterQueue);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_channel is not null) await _channel.DisposeAsync();
    }
}
