using System.Diagnostics.Metrics;

namespace Recommendations.Api.Metrics;

/// <summary>
/// Бізнес-метрики сервісу (Лаб. 07). Meter «Wearcast.Recommendations» підписаний у ServiceDefaults (AddMeter("Wearcast.*")).
/// Теги мають низьку кардинальність: operation (фіксований набір дій контролерів), result (success|failure) та статуси/слоти.
/// Ідентифікатори користувачів, речей чи запитів у тегах НЕ використовуються: кожна комбінація значень це окремий часовий ряд.
/// </summary>
public sealed class RecommendationMetrics
{
    public const string MeterName = "Wearcast.Recommendations";
    private readonly Counter<long> _created, _outfitsGenerated, _statusChanged;
    private readonly Histogram<double> _duration;
    private int _inFlight;

    public RecommendationMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _created = meter.CreateCounter<long>("recommendations.created", unit: "{recommendation}",
            description: "Number of created recommendations");
        _outfitsGenerated = meter.CreateCounter<long>("recommendations.outfits.generated", unit: "{outfit}",
            description: "Number of outfits generated for the carousel");
        _statusChanged = meter.CreateCounter<long>("outfits.status_changed", unit: "{outfit}",
            description: "Outfit status transitions");
        _duration = meter.CreateHistogram<double>("recommendations.operation.duration", unit: "ms",
            description: "Duration of API operations, including failed ones");
        // gauge: знімок поточного стану, значення читається callback-ом у момент збирання метрик
        meter.CreateObservableGauge("recommendations.requests.in_flight", () => Volatile.Read(ref _inFlight),
            unit: "{request}", description: "API requests being processed right now");
    }

    /// <summary>Викликається одразу після успішного створення рекомендації.</summary>
    public void RecommendationCreated(int outfitsCount)
    {
        _created.Add(1);
        _outfitsGenerated.Add(outfitsCount);
    }

    /// <summary>status: Generated | Chosen | Worn | Reviewed | Cancelled (фіксований набір).</summary>
    public void OutfitStatusChanged(string status) =>
        _statusChanged.Add(1, new KeyValuePair<string, object?>("outfit.status", status));

    public void RequestStarted() => Interlocked.Increment(ref _inFlight);

    public void RequestFinished(string operation, bool success, double ms)
    {
        Interlocked.Decrement(ref _inFlight);
        _duration.Record(ms,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("result", success ? "success" : "failure"));
    }
}
