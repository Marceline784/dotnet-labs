using System.Diagnostics;
using System.Text;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Platform.EventBus;

/// <summary>
/// Передача контексту трасування через брокер (Лаб. 08, Частина 4): W3C traceparent у заголовках повідомлення.
/// Publisher записує контекст, consumer відновлює його, тому HTTP-запит, публікація, обробка й запити до БД
/// утворюють один trace у Aspire Dashboard.
/// </summary>
public static class TracePropagation
{
    public const string SourceName = "Platform.Messaging";
    public static readonly ActivitySource Source = new(SourceName);
    private static readonly TextMapPropagator Propagator = Propagators.DefaultTextMapPropagator;

    public static void Inject(BasicProperties props)
    {
        if (Activity.Current is not { } activity) return;
        props.Headers ??= new Dictionary<string, object?>();
        Propagator.Inject(new PropagationContext(activity.Context, Baggage.Current), props.Headers,
            (headers, key, value) => headers[key] = value);
    }

    public static Activity? StartConsumerActivity(BasicDeliverEventArgs ea, string queue)
    {
        var parent = Propagator.Extract(default, ea.BasicProperties.Headers, GetHeader);
        var activity = Source.StartActivity($"{queue} process", ActivityKind.Consumer, parent.ActivityContext);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.operation", "process");
        activity?.SetTag("messaging.destination.name", queue);
        activity?.SetTag("messaging.message.id", ea.BasicProperties.MessageId);
        activity?.SetTag("messaging.event.type", ea.BasicProperties.Type);
        return activity;
    }

    /// <summary>Значення заголовків приходять як byte[] (рядки AMQP), після повторної публікації можуть бути рядками.</summary>
    public static string? ReadHeader(IDictionary<string, object?>? headers, string key)
    {
        if (headers is null || !headers.TryGetValue(key, out var value)) return null;
        return value switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            string s => s,
            null => null,
            _ => value.ToString()
        };
    }

    private static IEnumerable<string> GetHeader(IDictionary<string, object?>? headers, string key)
    {
        var value = ReadHeader(headers, key);
        return value is null ? [] : [value];
    }
}
