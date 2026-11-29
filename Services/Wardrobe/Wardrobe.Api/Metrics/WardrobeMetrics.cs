using System.Diagnostics.Metrics;

namespace Wardrobe.Api.Metrics;

/// <summary>
/// Бізнес-метрики сервісу (Лаб. 07). Meter «Wearcast.Wardrobe» підписаний у ServiceDefaults (AddMeter("Wearcast.*")).
/// Теги мають низьку кардинальність: operation (фіксований набір дій контролерів), result (success|failure) та статуси/слоти.
/// Ідентифікатори користувачів, речей чи запитів у тегах НЕ використовуються: кожна комбінація значень це окремий часовий ряд.
/// </summary>
public sealed class WardrobeMetrics
{
    public const string MeterName = "Wearcast.Wardrobe";
    private readonly Counter<long> _created, _updated, _laundry;
    private readonly Histogram<double> _duration;
    private int _inFlight;

    public WardrobeMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _created = meter.CreateCounter<long>("wardrobe.items.created", unit: "{item}", description: "Number of created wardrobe items");
        _updated = meter.CreateCounter<long>("wardrobe.items.updated", unit: "{item}", description: "Number of updated wardrobe items");
        _laundry = meter.CreateCounter<long>("wardrobe.items.laundry", unit: "{item}", description: "Laundry transitions");
        _duration = meter.CreateHistogram<double>("wardrobe.operation.duration", unit: "ms",
            description: "Duration of API operations, including failed ones");
        // gauge: знімок поточного стану, значення читається callback-ом у момент збирання метрик
        meter.CreateObservableGauge("wardrobe.requests.in_flight", () => Volatile.Read(ref _inFlight),
            unit: "{request}", description: "API requests being processed right now");
    }

    /// <summary>slot: фіксований набір слотів одягу (Head, Top, ...).</summary>
    public void ItemCreated(string slot) =>
        _created.Add(1, new KeyValuePair<string, object?>("item.slot", slot));

    public void ItemUpdated() => _updated.Add(1);

    /// <summary>direction: in (у прання) | out (повернуто з прання).</summary>
    public void LaundryChanged(string direction) =>
        _laundry.Add(1, new KeyValuePair<string, object?>("direction", direction));

    public void RequestStarted() => Interlocked.Increment(ref _inFlight);

    public void RequestFinished(string operation, bool success, double ms)
    {
        Interlocked.Decrement(ref _inFlight);
        _duration.Record(ms,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("result", success ? "success" : "failure"));
    }
}
