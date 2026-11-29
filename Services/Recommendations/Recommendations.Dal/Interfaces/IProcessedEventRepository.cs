namespace Recommendations.Dal.Interfaces;

/// <summary>Оброблені події (ідемпотентність consumer-ів, Лаб. 08).</summary>
public interface IProcessedEventRepository
{
    /// <summary>true: подію записано вперше (її треба обробити); false: уже оброблена (дублікат).</summary>
    Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default);
}
