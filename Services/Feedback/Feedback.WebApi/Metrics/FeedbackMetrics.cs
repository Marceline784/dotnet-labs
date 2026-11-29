using System.Diagnostics.Metrics;

namespace Feedback.WebApi.Metrics;

/// <summary>
/// Бізнес-метрики сервісу (Лаб. 07). Meter «Wearcast.Feedback» підписаний у ServiceDefaults (AddMeter("Wearcast.*")).
/// Теги мають низьку кардинальність: operation (фіксований набір дій контролерів), result (success|failure) та статуси/слоти.
/// Ідентифікатори користувачів, речей чи запитів у тегах НЕ використовуються: кожна комбінація значень це окремий часовий ряд.
/// </summary>
public sealed class FeedbackMetrics
{
    public const string MeterName = "Wearcast.Feedback";
    private readonly Counter<long> _created, _comments;
    private readonly Histogram<double> _duration;
    private int _inFlight;

    public FeedbackMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _created = meter.CreateCounter<long>("feedback.created", unit: "{feedback}", description: "Number of created feedback documents");
        _comments = meter.CreateCounter<long>("feedback.comments.added", unit: "{comment}", description: "Number of added comments");
        _duration = meter.CreateHistogram<double>("feedback.operation.duration", unit: "ms",
            description: "Duration of API operations, including failed ones");
        // gauge: знімок поточного стану, значення читається callback-ом у момент збирання метрик
        meter.CreateObservableGauge("feedback.requests.in_flight", () => Volatile.Read(ref _inFlight),
            unit: "{request}", description: "API requests being processed right now");
    }

    /// <summary>feeling: Cold | Comfortable | Hot (значення перевіряє валідатор ДО обробника).</summary>
    public void FeedbackCreated(string feeling) =>
        _created.Add(1, new KeyValuePair<string, object?>("feeling", feeling));

    public void CommentAdded() => _comments.Add(1);

    public void RequestStarted() => Interlocked.Increment(ref _inFlight);

    public void RequestFinished(string operation, bool success, double ms)
    {
        Interlocked.Decrement(ref _inFlight);
        _duration.Record(ms,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("result", success ? "success" : "failure"));
    }
}
