using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Platform.EventBus;

/// <summary>Метрики шини подій (Meter «Wearcast.EventBus», підписаний через AddMeter("Wearcast.*") у ServiceDefaults).</summary>
public sealed class EventBusMetrics
{
    public const string MeterName = "Wearcast.EventBus";
    private readonly Counter<long> _published, _processed;
    private readonly Histogram<double> _duration;
    private readonly ConcurrentDictionary<string, int> _dlqDepth = new();

    public EventBusMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _published = meter.CreateCounter<long>("eventbus.messages.published", unit: "{message}", description: "Published events");
        _processed = meter.CreateCounter<long>("eventbus.messages.processed", unit: "{message}",
            description: "Processed messages by result: ack | retry | dead_letter");
        _duration = meter.CreateHistogram<double>("eventbus.process.duration", unit: "ms",
            description: "Message processing time, including failed attempts");
        // gauge: глибина DLQ; значення оновлює споживач раз на 15 с
        meter.CreateObservableGauge<int>("eventbus.dlq.depth",
            () => _dlqDepth.Select(kv => new Measurement<int>(kv.Value, new KeyValuePair<string, object?>("queue", kv.Key))),
            unit: "{message}", description: "Messages waiting in the dead letter queue");
    }

    public void Published(string exchange) =>
        _published.Add(1, new KeyValuePair<string, object?>("exchange", exchange));

    public void Processed(string queue, string result, double ms)
    {
        var tags = new[]
        {
            new KeyValuePair<string, object?>("queue", queue),
            new KeyValuePair<string, object?>("result", result)
        };
        _processed.Add(1, tags);
        _duration.Record(ms, tags);
    }

    public void SetDlqDepth(string queue, int depth) => _dlqDepth[queue] = depth;
}
