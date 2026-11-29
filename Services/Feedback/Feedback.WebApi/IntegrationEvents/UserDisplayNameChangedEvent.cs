using Platform.EventBus;

namespace Feedback.WebApi.IntegrationEvents;

/// <summary>Назви exchange і черги споживача Відгуків.</summary>
public static class EventNames
{
    public const string Exchange = "recommendations-events";
    public const string UserBinding = "user.*";
    public const string UserSyncQueue = "feedback.user-sync";
}

/// <summary>Контракт події Рекомендацій (власна копія споживача). Назва типу збігається з publisher-ом.</summary>
public sealed record UserDisplayNameChangedEvent(long UserId, string OldDisplayName, string NewDisplayName)
    : IntegrationEvent;
